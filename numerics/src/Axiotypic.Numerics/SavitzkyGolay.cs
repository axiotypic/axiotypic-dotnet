// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Axiotypic.Numerics;

/// <summary>How a Savitzky–Golay filter handles the ends of a signal.</summary>
public enum SavitzkyGolayMode
{
    /// <summary>Fit a polynomial to each end window and evaluate it at the end samples.</summary>
    Interpolate,

    /// <summary>Reflect about the end samples without repeating them.</summary>
    Mirror,

    /// <summary>Repeat the nearest end sample.</summary>
    Nearest,

    /// <summary>Continue periodically from the opposite end.</summary>
    Wrap,

    /// <summary>Pad with the supplied constant, zero by default.</summary>
    Constant,
}

/// <summary>A reusable local polynomial smoother or differentiator for equally spaced samples.</summary>
/// <remarks>
/// One pivoted Householder QR factorization supplies the coefficients and both end fits.
/// Odd windows center on the current sample. Even windows center half a step to its right.
/// </remarks>
public sealed class SavitzkyGolay
{
    private readonly QrFactorization _qr;
    private readonly double[] _weights;
    private readonly double[] _coefficients;
    private readonly double _radius;
    private readonly Scaled _derivativeScale;
    // For samples between these limits, no product or sum in PairedDot overflows. Each one is also a multiple
    // of a normal number, so none loses bits below the normal range.
    private readonly double _pairedMinimum;
    private readonly double _pairedMaximum;
    // Samples below this magnitude are scaled up first, because their products with the weights can underflow.
    private readonly double _unscaledMinimum;

    private SavitzkyGolay(int windowLength, int polynomialOrder, int derivative, double delta)
    {
        WindowLength = windowLength;
        PolynomialOrder = polynomialOrder;
        Derivative = derivative;
        Delta = delta;
        _radius = Math.Max(1, Center);

        // The coordinates lie in [-1, 1] regardless of sampling interval.
        var columns = polynomialOrder + 1;
        var design = new double[checked(windowLength * columns)];
        for (var i = 0; i < windowLength; i++)
        {
            Basis(i, 0, design.AsSpan(i * columns, columns));
        }

        _qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(design, [windowLength, columns]),
            pivotColumns: true);
        _qr.EnsureSolvable();

        // Separate delta^(-derivative) from the weights so very large or
        // small sampling intervals never enter the polynomial design.
        var spacing = new Scaled(delta, 0).Normalize();
        var scale = new Scaled(1, 0);
        for (var i = 0; i < derivative && derivative <= polynomialOrder; i++)
        {
            scale = new Scaled(scale.Value / spacing.Value, scale.Exponent - spacing.Exponent).Normalize();
        }

        _derivativeScale = scale;
        _weights = Weights(Center);
        // Reflection fixes the parity exactly, including a zero center for odd derivatives.
        for (var i = 0; i < windowLength / 2; i++)
        {
            var j = windowLength - 1 - i;
            var sign = (derivative & 1) == 0 ? 1 : -1;
            _weights[i] = (_weights[i] + sign * _weights[j]) * 0.5;
            _weights[j] = sign * _weights[i];
        }

        if (int.IsOddInteger(windowLength) && int.IsOddInteger(derivative))
        {
            _weights[windowLength / 2] = 0;
        }

        var (smallest, largest) = MagnitudeRange(_weights);
        _pairedMinimum = 1e-270 / smallest;
        _pairedMaximum = Math.Min(1e300, 1e290 / (largest * windowLength));
        _unscaledMinimum = Math.Max(1e-250, _pairedMinimum);
        _coefficients = derivative == 0 || delta == 1 ? _weights : ScaleCoefficients((double[])_weights.Clone());
    }

    /// <summary>Number of samples in each fit.</summary>
    public int WindowLength { get; }

    /// <summary>Degree of the fitted polynomial.</summary>
    public int PolynomialOrder { get; }

    /// <summary>Order of the derivative, zero for smoothing.</summary>
    public int Derivative { get; }

    /// <summary>Spacing between successive samples.</summary>
    public double Delta { get; }

    /// <summary>Centered coefficients in dot-product order, from the oldest to the newest sample.</summary>
    public ReadOnlySpan<double> Coefficients => _coefficients;

    private double Center => (WindowLength - 1) * 0.5;

    /// <summary>Fits a filter with a positive window length and a nonnegative degree smaller than the window.</summary>
    /// <remarks>Spacing must be finite and positive. A derivative above the degree gives zero.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The polynomial design is numerically rank deficient.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the finite range, or the design is too large.</exception>
    public static SavitzkyGolay Create(int windowLength, int polynomialOrder, int derivative = 0, double delta = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(windowLength);
        ArgumentOutOfRangeException.ThrowIfNegative(polynomialOrder);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(polynomialOrder, windowLength);
        ArgumentOutOfRangeException.ThrowIfNegative(derivative);
        if (!double.IsFinite(delta) || delta <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delta));
        }

        return new SavitzkyGolay(windowLength, polynomialOrder, derivative, delta);
    }

    /// <summary>Returns dot-product coefficients at a zero-based, possibly fractional position in the window.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the window.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the finite range.</exception>
    public double[] GetCoefficients(double position)
    {
        if (!double.IsFinite(position) || position < 0 || position > WindowLength - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        return position == Center || Derivative >= PolynomialOrder
            ? Coefficients.ToArray() : ScaleCoefficients(Weights(position));
    }

    private double[] Weights(double position)
    {
        var weights = new double[WindowLength];
        if (Derivative > PolynomialOrder)
        {
            return weights;
        }

        if (PolynomialOrder == 0)
        {
            Array.Fill(weights, 1.0 / WindowLength);
            return weights;
        }

        if (Derivative == 0 && PolynomialOrder == WindowLength - 1 && double.IsInteger(position))
        {
            weights[(int)position] = 1;
            return weights;
        }

        // For A P = Q R and derivative functional f, the dot weights are
        // Q R⁻ᵀ Pᵀ f. Apply the stored reflectors to the zero-padded solution.
        var functional = new double[PolynomialOrder + 1];
        Basis(position, Derivative, functional);
        for (var j = 0; j < functional.Length; j++)
        {
            weights[j] = functional[_qr.ColumnPermutation[j]];
        }

        _qr.SolveR(weights.AsSpan(0, functional.Length), transpose: true);
        _qr.ApplyQ(weights, weights);
        return weights;
    }

    // Writes a derivative, per sample, of each Chebyshev polynomial T_0, T_1, ... at a position in the window.
    // Unlike the columns of powers, these stay far from parallel, so a fit of high degree keeps its accuracy.
    private void Basis(double position, int derivative, Span<double> values)
    {
        var t = (position - Center) / _radius;
        values[0] = 1;
        for (var j = 1; j < values.Length; j++)
        {
            values[j] = j == 1 ? t : 2 * t * values[j - 1] - values[j - 2];
        }

        // Each pass differentiates the recurrence T_j = 2 t T_(j-1) - T_(j-2) once more.
        for (var k = 1; k <= derivative; k++)
        {
            var step = k / _radius;
            var lower = values[0];
            values[0] = 0;
            for (var j = 1; j < values.Length; j++)
            {
                var next = values[j];
                values[j] = j == 1 ? step * lower : 2 * (t * values[j - 1] + step * lower) - values[j - 2];
                lower = next;
            }
        }
    }

    private double[] ScaleCoefficients(double[] weights)
    {
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] = DenseMatrix.CheckResult(ScaleDerivative(weights[i], 0));
        }

        return weights;
    }

    private double ScaleDerivative(double value, int exponent) =>
        Math.ScaleB(value * _derivativeScale.Value, exponent + _derivativeScale.Exponent);

    /// <summary>Fits and applies a filter once. Use <see cref="Create"/> to reuse it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is outside its range, the mode is not a named one, or
    /// the constant value is not finite in <see cref="SavitzkyGolayMode.Constant"/> mode.</exception>
    /// <exception cref="NumericsArgumentException">
    /// A sample is not finite, or a signal with interpolated ends is shorter than the window.
    /// </exception>
    /// <exception cref="InvalidOperationException">The polynomial design is numerically rank deficient.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the finite range, or the design is too
    /// large.</exception>
    public static double[] Filter(ReadOnlySpan<double> values, int windowLength, int polynomialOrder,
        int derivative = 0, double delta = 1, SavitzkyGolayMode mode = SavitzkyGolayMode.Interpolate,
        double constantValue = 0) =>
        Create(windowLength, polynomialOrder, derivative, delta).Filter(values, mode, constantValue);

    /// <summary>Returns one result per finite input sample.</summary>
    /// <exception cref="NumericsArgumentException">
    /// A sample is not finite, or a signal with interpolated ends is shorter than the window.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not a named one, or the constant value is not finite
    /// in <see cref="SavitzkyGolayMode.Constant"/> mode.</exception>
    public double[] Filter(ReadOnlySpan<double> values, SavitzkyGolayMode mode = SavitzkyGolayMode.Interpolate,
        double constantValue = 0)
    {
        var result = new double[values.Length];
        Filter(values, result, mode, constantValue);
        return result;
    }

    /// <summary>Writes one result per finite sample. The destination may start at the same address as the input.</summary>
    /// <remarks>Interpolated ends require at least one complete window. Other modes may extend shorter signals.</remarks>
    /// <exception cref="NumericsArgumentException">
    /// A sample is not finite, a signal with interpolated ends is shorter than the window, or the destination is too
    /// short or overlaps at an offset.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not a named one, or the constant value is not finite
    /// in <see cref="SavitzkyGolayMode.Constant"/> mode.</exception>
    public void Filter(ReadOnlySpan<double> values, Span<double> destination,
        SavitzkyGolayMode mode = SavitzkyGolayMode.Interpolate, double constantValue = 0)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)SavitzkyGolayMode.Constant, nameof(mode));
        if (mode == SavitzkyGolayMode.Interpolate && values.Length < WindowLength)
        {
            throw new NumericsArgumentException("Interpolated ends require a complete window.", nameof(values));
        }

        if (mode == SavitzkyGolayMode.Constant && !double.IsFinite(constantValue))
        {
            throw new ArgumentOutOfRangeException(nameof(constantValue));
        }

        if (destination.Length < values.Length)
        {
            throw new NumericsArgumentException("Supply space for every sample.", nameof(destination));
        }

        destination = destination[..values.Length];
        var inPlace = values.Overlaps(destination, out var offset);
        if (inPlace && offset != 0)
        {
            throw new NumericsArgumentException("Supply separate storage or filter in place.", nameof(destination));
        }

        var (minimum, maximum) = MagnitudeRange(values);
        if (!double.IsFinite(maximum))
        {
            throw new NumericsArgumentException("All samples must be finite.", nameof(values));
        }

        var checkScale = MayRescale(minimum, maximum);
        if (Derivative > PolynomialOrder || values.IsEmpty)
        {
            destination.Clear();
            return;
        }

        if (Derivative == 0 && PolynomialOrder == WindowLength - 1 && (WindowLength & 1) == 1)
        {
            values.CopyTo(destination);
            return;
        }

        if (!inPlace)
        {
            Apply(values, destination, mode, constantValue, checkScale);
            return;
        }

        using var copy = new PooledBuffer<double>(values.Length);
        values.CopyTo(copy.Values);
        Apply(copy.Values, destination, mode, constantValue, checkScale);
    }

    private void Apply(ReadOnlySpan<double> values, Span<double> destination, SavitzkyGolayMode mode,
        double constantValue, bool checkScale)
    {
        var right = WindowLength / 2;
        var left = WindowLength - right - 1;
        // The highest derivative is constant across each fitted window.
        // For even windows include the first complete window in that case.
        var first = mode == SavitzkyGolayMode.Interpolate && Derivative < PolynomialOrder ? right : left;
        var end = values.Length - right;
        if (first < end)
        {
            CenterValues(values.Slice(first - left, end - first + WindowLength - 1), destination[first..end],
                checkScale);
        }

        if (mode == SavitzkyGolayMode.Interpolate)
        {
            if (Derivative == PolynomialOrder)
            {
                destination[..first].Fill(destination[first]);
                destination[end..].Fill(destination[end - 1]);
                return;
            }

            // Even windows also use the original sample positions at both
            // ends. Only the interior is evaluated at half-sample positions.
            FitEdge(values[..WindowLength], destination[..right], 0);
            FitEdge(values[^WindowLength..], destination[end..], WindowLength - right);
            return;
        }

        // A short signal may have no complete windows at all.
        var head = Math.Min(first, values.Length);
        var tail = Math.Max(head, end);
        PadAndCenter(values, destination[..head], -left, mode, constantValue);
        PadAndCenter(values, destination[tail..], tail - left, mode, constantValue);
    }

    // Filters the windows that reach past an end. The first one starts at the given index, which can be negative.
    private void PadAndCenter(ReadOnlySpan<double> values, Span<double> destination, int start,
        SavitzkyGolayMode mode, double constantValue)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        using var buffer = new PooledBuffer<double>(checked(destination.Length + WindowLength - 1));
        var samples = buffer.Values;
        for (var j = 0; j < samples.Length; j++)
        {
            var index = (long)start + j;
            samples[j] = index >= 0 && index < values.Length ? values[(int)index] : mode switch
            {
                SavitzkyGolayMode.Constant => constantValue,
                SavitzkyGolayMode.Nearest => index < 0 ? values[0] : values[^1],
                SavitzkyGolayMode.Wrap => values[(int)Modulo(index, values.Length)],
                _ => values[Mirror(index, values.Length)],
            };
        }

        // The constant can have a different magnitude from the samples, so always check the scale.
        CenterValues(samples, destination, checkScale: true);

        static long Modulo(long x, long period) => ((x % period) + period) % period;

        static int Mirror(long index, int length)
        {
            if (length == 1)
            {
                return 0;
            }

            var period = 2L * (length - 1);
            var i = Modulo(index, period);
            return (int)Math.Min(i, period - i);
        }
    }

    // Writes one result for each complete window of the samples.
    private void CenterValues(ReadOnlySpan<double> samples, Span<double> destination, bool checkScale)
    {
        if (PolynomialOrder == 0)
        {
            MovingAverage.Simple(samples, WindowLength, destination);
            return;
        }

        // Without fused multiply-add instructions, the vector forms would emulate each one in software.
        var i = 0;
        if (Vector256.IsHardwareAccelerated && Fma.IsSupported)
        {
            i = CenterValues256(samples, destination, checkScale);
        }
        else if (Vector128.IsHardwareAccelerated && (Fma.IsSupported || AdvSimd.Arm64.IsSupported))
        {
            i = CenterValues128(samples, destination, checkScale);
        }

        for (; i < destination.Length; i++)
        {
            destination[i] = CenterValue(samples.Slice(i, WindowLength), checkScale);
        }
    }

    // Subtract a local origin before applying the filter. A constant signal
    // then has exactly zero derivative, even at very large offsets.
    private double CenterValue(ReadOnlySpan<double> window, bool checkScale)
    {
        var exponent = 0;
        if (checkScale)
        {
            var (minimum, maximum) = MagnitudeRange(window);
            if (WideRange(minimum, maximum))
            {
                // Subtracting a small origin from two opposing large samples
                // can round it away twice. Use the unshifted symmetric or
                // antisymmetric weights and round only after cancellation.
                if (minimum >= _pairedMinimum && maximum <= _pairedMaximum)
                {
                    return ScaleDerivative(PairedDot(window), 0);
                }

                var dot = SpectralProduct.ExactDot(_weights, window);
                return ScaleDerivative(dot.Value, dot.Exponent);
            }

            exponent = NeedsScaling(maximum) ? Math.ILogB(maximum) : 0;
        }

        var half = window.Length / 2;
        var origin = window[half];
        var sum = 0.0;
        if (exponent != 0)
        {
            if (int.IsOddInteger(Derivative))
            {
                // Subtracting a very large center sample can erase both
                // neighbors. In an odd window its weight is exactly zero.
                var dot = SpectralProduct.Dot(_weights, window);
                return ScaleDerivative(dot.Value, dot.Exponent);
            }

            origin = Math.ScaleB(origin, -exponent);
            for (var i = 0; i < window.Length; i++)
            {
                var offset = Math.ScaleB(window[i], -exponent) - origin;
                sum = Math.FusedMultiplyAdd(_weights[i], offset, sum);
            }
        }
        else if (int.IsOddInteger(Derivative))
        {
            // Antisymmetric weights annihilate equal samples exactly.
            for (var i = 0; i < half; i++)
            {
                sum = Math.FusedMultiplyAdd(_weights[i], window[i] - window[window.Length - 1 - i], sum);
            }
        }
        else
        {
            // Symmetric weights use the sum of the offsets. For an odd
            // window the unpaired sample is the origin and contributes zero.
            for (var i = 0; i < half; i++)
            {
                var pair = (window[i] - origin) + (window[window.Length - 1 - i] - origin);
                sum = Math.FusedMultiplyAdd(_weights[i], pair, sum);
            }
        }

        if (Derivative == 0)
        {
            return exponent == 0 ? origin + sum : Math.ScaleB(origin + sum, exponent);
        }

        return ScaleDerivative(sum, exponent);
    }

    // The two samples at equal distances from the center cancel exactly here, whatever their size. Others cancel to
    // within the compensated sum, whose error is far below the effect of rounding the weights. The caller keeps the
    // samples between the two limits.
    private double PairedDot(ReadOnlySpan<double> window)
    {
        var sign = int.IsOddInteger(Derivative) ? -1.0 : 1.0;
        var half = window.Length / 2;
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < half; i++)
        {
            var x = window[i];
            var y = sign * window[window.Length - 1 - i];
            var pair = x + y;
            var error = Math.Abs(x) >= Math.Abs(y) ? (x - pair) + y : (y - pair) + x;
            var product = _weights[i] * pair;
            sum.Add(product);
            sum.Add(Math.FusedMultiplyAdd(_weights[i], pair, -product));
            sum.Add(_weights[i] * error);
        }

        if (sign > 0 && int.IsOddInteger(window.Length))
        {
            var product = _weights[half] * window[half];
            sum.Add(product);
            sum.Add(Math.FusedMultiplyAdd(_weights[half], window[half], -product));
        }

        return sum.GetSum();
    }

    // Evaluates successive complete windows in the lanes of two vectors and returns the first output not
    // written. Each lane repeats the unscaled sums of CenterValue, with the same fused multiply-adds in the
    // same order, so it gives the same bits. When CenterValue might rescale any of the windows or sum it
    // without an origin, Finish evaluates each of them again with CenterValue. Two independent sums keep
    // both multiply-add units busy.
    private int CenterValues256(ReadOnlySpan<double> samples, Span<double> destination, bool checkScale)
    {
        var count = Vector256<double>.Count;
        var half = WindowLength / 2;
        var weights = _weights.AsSpan(0, half);
        var last = WindowLength - 1;
        var odd = int.IsOddInteger(Derivative);
        var i = 0;
        for (; i <= destination.Length - 2 * count; i += 2 * count)
        {
            var window = samples.Slice(i, WindowLength + 2 * count - 1);
            var origin = Vector256.Create(window[half..]);
            var nextOrigin = Vector256.Create(window[(half + count)..]);
            var sum = Vector256<double>.Zero;
            var nextSum = Vector256<double>.Zero;
            for (var k = 0; k < weights.Length; k++)
            {
                var weight = Vector256.Create(weights[k]);
                var low = window[k..];
                var high = window[(last - k)..];
                var low0 = Vector256.Create(low);
                var low1 = Vector256.Create(low[count..]);
                var high0 = Vector256.Create(high);
                var high1 = Vector256.Create(high[count..]);
                if (odd)
                {
                    sum = Vector256.FusedMultiplyAdd(weight, low0 - high0, sum);
                    nextSum = Vector256.FusedMultiplyAdd(weight, low1 - high1, nextSum);
                }
                else
                {
                    sum = Vector256.FusedMultiplyAdd(weight, (low0 - origin) + (high0 - origin), sum);
                    nextSum = Vector256.FusedMultiplyAdd(weight, (low1 - nextOrigin) + (high1 - nextOrigin), nextSum);
                }
            }

            if (Derivative == 0)
            {
                sum = origin + sum;
                nextSum = nextOrigin + nextSum;
            }

            sum.CopyTo(destination[i..]);
            nextSum.CopyTo(destination[(i + count)..]);
            Finish(window, destination.Slice(i, 2 * count), checkScale);
        }

        return i;
    }

    // The 128-bit form of CenterValues256.
    private int CenterValues128(ReadOnlySpan<double> samples, Span<double> destination, bool checkScale)
    {
        var count = Vector128<double>.Count;
        var half = WindowLength / 2;
        var weights = _weights.AsSpan(0, half);
        var last = WindowLength - 1;
        var odd = int.IsOddInteger(Derivative);
        var i = 0;
        for (; i <= destination.Length - 2 * count; i += 2 * count)
        {
            var window = samples.Slice(i, WindowLength + 2 * count - 1);
            var origin = Vector128.Create(window[half..]);
            var nextOrigin = Vector128.Create(window[(half + count)..]);
            var sum = Vector128<double>.Zero;
            var nextSum = Vector128<double>.Zero;
            for (var k = 0; k < weights.Length; k++)
            {
                var weight = Vector128.Create(weights[k]);
                var low = window[k..];
                var high = window[(last - k)..];
                var low0 = Vector128.Create(low);
                var low1 = Vector128.Create(low[count..]);
                var high0 = Vector128.Create(high);
                var high1 = Vector128.Create(high[count..]);
                if (odd)
                {
                    sum = Vector128.FusedMultiplyAdd(weight, low0 - high0, sum);
                    nextSum = Vector128.FusedMultiplyAdd(weight, low1 - high1, nextSum);
                }
                else
                {
                    sum = Vector128.FusedMultiplyAdd(weight, (low0 - origin) + (high0 - origin), sum);
                    nextSum = Vector128.FusedMultiplyAdd(weight, (low1 - nextOrigin) + (high1 - nextOrigin), nextSum);
                }
            }

            if (Derivative == 0)
            {
                sum = origin + sum;
                nextSum = nextOrigin + nextSum;
            }

            sum.CopyTo(destination[i..]);
            nextSum.CopyTo(destination[(i + count)..]);
            Finish(window, destination.Slice(i, 2 * count), checkScale);
        }

        return i;
    }

    // Completes the outputs of the windows that start in the first results.Length samples. The samples
    // span every window, so their magnitude range bounds the range of each one. When that range needs
    // neither a scaled sum nor one without an origin, no window does, and only the derivative scale remains.
    // Otherwise CenterValue evaluates each window again.
    private void Finish(ReadOnlySpan<double> samples, Span<double> results, bool checkScale)
    {
        if (checkScale)
        {
            var (minimum, maximum) = MagnitudeRange(samples);
            if (MayRescale(minimum, maximum))
            {
                for (var j = 0; j < results.Length; j++)
                {
                    results[j] = CenterValue(samples.Slice(j, WindowLength), checkScale: true);
                }

                return;
            }
        }

        if (Derivative != 0)
        {
            foreach (ref var result in results)
            {
                result = ScaleDerivative(result, 0);
            }
        }
    }

    // Whether some window drawn from samples with this magnitude range might need a scaled sum, or one without
    // an origin. Otherwise every window has the unscaled sums, as does every window of a subset of the samples.
    private bool MayRescale(double minimum, double maximum) =>
        maximum > 1e250 || minimum < _unscaledMinimum || WideRange(minimum, maximum);

    // Allow at most half a significand of precision loss in the offsets.
    // Exact zeros never lose precision when subtracted from the origin.
    private static bool WideRange(double minimum, double maximum) => maximum > minimum * (1 << 26);

    // The vector loops find the same largest magnitude, and the same smallest nonzero one, as the scalar loop.
    // A NaN sample makes the largest magnitude NaN on every path.
    private static (double Minimum, double Maximum) MagnitudeRange(ReadOnlySpan<double> samples)
    {
        var minimum = double.PositiveInfinity;
        var maximum = 0.0;
        var i = 0;
        if (samples.Length >= VectorKernels.MinimumLength && Vector256.IsHardwareAccelerated)
        {
            var infinity = Vector256.Create(double.PositiveInfinity);
            var low = infinity;
            var high = Vector256<double>.Zero;
            for (; i <= samples.Length - Vector256<double>.Count; i += Vector256<double>.Count)
            {
                var magnitude = Vector256.Abs(Vector256.Create(samples[i..]));
                high = Vector256.Max(high, magnitude);
                var zero = Vector256.Equals(magnitude, Vector256<double>.Zero);
                low = Vector256.Min(low, Vector256.ConditionalSelect(zero, infinity, magnitude));
            }

            for (var lane = 0; lane < Vector256<double>.Count; lane++)
            {
                maximum = Math.Max(maximum, high[lane]);
                minimum = Math.Min(minimum, low[lane]);
            }
        }
        else if (samples.Length >= VectorKernels.MinimumLength && Vector128.IsHardwareAccelerated)
        {
            var infinity = Vector128.Create(double.PositiveInfinity);
            var low = infinity;
            var high = Vector128<double>.Zero;
            for (; i <= samples.Length - Vector128<double>.Count; i += Vector128<double>.Count)
            {
                var magnitude = Vector128.Abs(Vector128.Create(samples[i..]));
                high = Vector128.Max(high, magnitude);
                var zero = Vector128.Equals(magnitude, Vector128<double>.Zero);
                low = Vector128.Min(low, Vector128.ConditionalSelect(zero, infinity, magnitude));
            }

            for (var lane = 0; lane < Vector128<double>.Count; lane++)
            {
                maximum = Math.Max(maximum, high[lane]);
                minimum = Math.Min(minimum, low[lane]);
            }
        }

        foreach (var sample in samples[i..])
        {
            var magnitude = Math.Abs(sample);
            maximum = Math.Max(maximum, magnitude);
            if (magnitude != 0)
            {
                minimum = Math.Min(minimum, magnitude);
            }
        }

        return (minimum, maximum);
    }

    private bool NeedsScaling(double magnitude) =>
        magnitude > 1e250 || (magnitude > 0 && magnitude < _unscaledMinimum);

    private int WindowExponent(ReadOnlySpan<double> window)
    {
        var maximum = Math.Abs(TensorPrimitives.MaxMagnitude(window));
        return NeedsScaling(maximum) ? Math.ILogB(maximum) : 0;
    }

    private void FitEdge(ReadOnlySpan<double> samples, Span<double> destination, int start)
    {
        if (Derivative == 0 && PolynomialOrder == WindowLength - 1)
        {
            samples.Slice(start, destination.Length).CopyTo(destination);
            return;
        }

        using var buffer = new PooledBuffer<double>(checked(WindowLength + PolynomialOrder + 1));
        var window = buffer.Values[..WindowLength];
        var basis = buffer.Values[WindowLength..];
        var exponent = WindowExponent(samples);
        var origin = Math.ScaleB(samples[start], -exponent);
        for (var i = 0; i < samples.Length; i++)
        {
            window[i] = Math.ScaleB(samples[i], -exponent) - origin;
        }

        // Fit once per end. Evaluate the derivative of the fit at each sample
        // instead of storing a window of weights per sample.
        var polynomial = window[..(PolynomialOrder + 1)];
        _qr.Solve(window, polynomial);
        for (var i = 0; i < destination.Length; i++)
        {
            Basis(i + start, Derivative, basis);
            var y = 0.0;
            for (var j = Derivative; j < basis.Length; j++)
            {
                y = Math.FusedMultiplyAdd(basis[j], polynomial[j], y);
            }

            destination[i] = Derivative == 0 ? Math.ScaleB(origin + y, exponent) : ScaleDerivative(y, exponent);
        }
    }
}
