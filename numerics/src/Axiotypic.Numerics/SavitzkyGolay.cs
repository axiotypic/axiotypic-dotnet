// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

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
/// Odd windows centre on the current sample. Even windows centre half a step to its right.
/// </remarks>
public sealed class SavitzkyGolay
{
    private readonly QrFactorization _qr;
    private readonly double[] _multipliers;
    private readonly double[] _weights;
    private readonly double[] _coefficients;
    private readonly double _radius;
    private readonly LeastSquares.Scaled _derivativeScale;

    private SavitzkyGolay(int windowLength, int polynomialOrder, int derivative, double delta)
    {
        WindowLength = windowLength;
        PolynomialOrder = polynomialOrder;
        Derivative = derivative;
        Delta = delta;
        _radius = Math.Max(1, Centre);

        // The coordinates lie in [-1, 1] regardless of sampling interval.
        var columns = polynomialOrder + 1;
        var design = new double[checked(windowLength * columns)];
        for (var i = 0; i < windowLength; i++)
        {
            var t = (i - Centre) / _radius;
            var power = 1.0;
            for (var j = 0; j < columns; j++)
            {
                design[i * columns + j] = power;
                power *= t;
            }
        }

        _qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(design, [windowLength, columns]),
            pivotColumns: true);
        _qr.EnsureSolvable();
        _multipliers = new double[columns];
        for (var j = derivative; j < columns; j++)
        {
            var factor = 1.0;
            for (var k = 0; k < derivative; k++)
            {
                factor *= (j - k) / _radius;
            }

            _multipliers[j] = factor;
        }

        // Separate delta^(-derivative) from the weights so very large or
        // small sampling intervals never enter the polynomial design.
        var spacing = new LeastSquares.Scaled(delta, 0).Normalize();
        var scale = new LeastSquares.Scaled(1, 0);
        for (var i = 0; i < derivative && derivative <= polynomialOrder; i++)
        {
            scale = new LeastSquares.Scaled(scale.Value / spacing.Value, scale.Exponent - spacing.Exponent).Normalize();
        }

        _derivativeScale = scale;
        _weights = Weights(Centre);
        // Reflection fixes the parity exactly, including a zero centre for odd derivatives.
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

    /// <summary>Centred coefficients in dot-product order, from the oldest to the newest sample.</summary>
    public ReadOnlySpan<double> Coefficients => _coefficients;

    private double Centre => (WindowLength - 1) * 0.5;

    /// <summary>Fits a filter with a positive window length and a nonnegative degree smaller than the window.</summary>
    /// <remarks>Spacing must be finite and positive. A derivative above the degree gives zero.</remarks>
    /// <exception cref="InvalidOperationException">The polynomial design is numerically rank deficient.</exception>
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
    public double[] GetCoefficients(double position)
    {
        if (!double.IsFinite(position) || position < 0 || position > WindowLength - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        return position == Centre || Derivative >= PolynomialOrder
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
        var t = (position - Centre) / _radius;
        for (var j = 0; j <= PolynomialOrder; j++)
        {
            var degree = _qr.ColumnPermutation[j];
            if (degree >= Derivative)
            {
                weights[j] = _multipliers[degree] * Math.Pow(t, degree - Derivative);
            }
        }

        _qr.SolveR(weights.AsSpan(0, PolynomialOrder + 1), transpose: true);
        _qr.ApplyQ(weights, weights);
        return weights;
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
    public static double[] Filter(ReadOnlySpan<double> values, int windowLength, int polynomialOrder,
        int derivative = 0, double delta = 1, SavitzkyGolayMode mode = SavitzkyGolayMode.Interpolate,
        double constantValue = 0) =>
        Create(windowLength, polynomialOrder, derivative, delta).Filter(values, mode, constantValue);

    /// <summary>Returns one result per finite input sample.</summary>
    public double[] Filter(ReadOnlySpan<double> values, SavitzkyGolayMode mode = SavitzkyGolayMode.Interpolate,
        double constantValue = 0)
    {
        var result = new double[values.Length];
        Filter(values, result, mode, constantValue);
        return result;
    }

    /// <summary>Writes one result per finite sample. The destination may start at the same address as the input.</summary>
    /// <remarks>Interpolated ends require at least one complete window. Other modes may extend shorter signals.</remarks>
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

        var checkScale = maximum > 1e250 || minimum < 1e-250 || WideRange(minimum, maximum);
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

        double[]? copy = null;
        double[]? rented = null;
        try
        {
            if (inPlace)
            {
                copy = ArrayPool<double>.Shared.Rent(values.Length);
                values.CopyTo(copy);
                values = copy.AsSpan(0, values.Length);
            }

            Span<double> window = WindowLength <= 256 ? stackalloc double[WindowLength] :
                (rented = ArrayPool<double>.Shared.Rent(WindowLength)).AsSpan(0, WindowLength);
            Apply(values, destination, mode, constantValue, window, checkScale);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<double>.Shared.Return(rented);
            }

            if (copy is not null)
            {
                ArrayPool<double>.Shared.Return(copy);
            }
        }
    }

    private void Apply(ReadOnlySpan<double> values, Span<double> destination, SavitzkyGolayMode mode,
        double constantValue, Span<double> window, bool checkScale)
    {
        var right = WindowLength / 2;
        var left = WindowLength - right - 1;
        // The highest derivative is constant across each fitted window.
        // For even windows include the first complete window in that case.
        var first = mode == SavitzkyGolayMode.Interpolate && Derivative < PolynomialOrder ? right : left;
        var end = values.Length - right;
        if (PolynomialOrder == 0 && first < end)
        {
            MovingAverage.Simple(values, WindowLength, destination[first..end]);
        }
        else
        {
            for (var i = first; i < end; i++)
            {
                destination[i] = CentreValue(values.Slice(i - left, WindowLength), checkScale);
            }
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
            FitEdge(values[..WindowLength], destination[..right], 0, window);
            FitEdge(values[^WindowLength..], destination[end..], WindowLength - right, window);
            return;
        }

        // A short signal may have no complete windows at all.
        for (var i = 0; i < Math.Min(first, values.Length); i++)
        {
            destination[i] = PaddedValue(values, i - left, mode, constantValue, window);
        }

        for (var i = Math.Max(first, end); i < values.Length; i++)
        {
            destination[i] = PaddedValue(values, i - left, mode, constantValue, window);
        }
    }

    private double PaddedValue(ReadOnlySpan<double> values, int start, SavitzkyGolayMode mode,
        double constantValue, Span<double> window)
    {
        for (var j = 0; j < window.Length; j++)
        {
            var index = (long)start + j;
            window[j] = index >= 0 && index < values.Length ? values[(int)index] : mode switch
            {
                SavitzkyGolayMode.Constant => constantValue,
                SavitzkyGolayMode.Nearest => index < 0 ? values[0] : values[^1],
                SavitzkyGolayMode.Wrap => values[(int)Modulo(index, values.Length)],
                _ => values[Mirror(index, values.Length)],
            };
        }

        if (PolynomialOrder == 0)
        {
            MovingAverage.Simple(window, WindowLength, window);
            return window[0];
        }

        return CentreValue(window, checkScale: true);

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

    // Subtract a local origin before applying the filter. A constant signal
    // then has exactly zero derivative, even at very large offsets.
    private double CentreValue(ReadOnlySpan<double> window, bool checkScale)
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
                // Subtracting a very large centre sample can erase both
                // neighbours. In an odd window its weight is exactly zero.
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

    // Allow at most half a significand of precision loss in the offsets.
    // Exact zeros never lose precision when subtracted from the origin.
    private static bool WideRange(double minimum, double maximum) => maximum > minimum * (1 << 26);

    private static (double Minimum, double Maximum) MagnitudeRange(ReadOnlySpan<double> samples)
    {
        var minimum = double.PositiveInfinity;
        var maximum = 0.0;
        foreach (var sample in samples)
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

    private static bool NeedsScaling(double magnitude) => magnitude is > 1e250 or (> 0 and < 1e-250);

    private static int WindowExponent(ReadOnlySpan<double> window)
    {
        var maximum = Math.Abs(TensorPrimitives.MaxMagnitude(window));
        return NeedsScaling(maximum) ? Math.ILogB(maximum) : 0;
    }

    private void FitEdge(ReadOnlySpan<double> samples, Span<double> destination, int start, Span<double> window)
    {
        if (Derivative == 0 && PolynomialOrder == WindowLength - 1)
        {
            samples.Slice(start, destination.Length).CopyTo(destination);
            return;
        }

        var exponent = WindowExponent(samples);
        var origin = Math.ScaleB(samples[start], -exponent);
        for (var i = 0; i < samples.Length; i++)
        {
            window[i] = Math.ScaleB(samples[i], -exponent) - origin;
        }

        // Fit once per end. Evaluate the differentiated polynomial with
        // Horner's rule instead of storing a window of weights per sample.
        var polynomial = window[..(PolynomialOrder + 1)];
        _qr.Solve(window, polynomial);
        for (var i = 0; i < destination.Length; i++)
        {
            var t = (i + start - Centre) / _radius;
            var y = 0.0;
            for (var j = PolynomialOrder; j >= Derivative; j--)
            {
                y = Math.FusedMultiplyAdd(y, t, polynomial[j] * _multipliers[j]);
            }

            destination[i] = Derivative == 0 ? Math.ScaleB(origin + y, exponent) : ScaleDerivative(y, exponent);
        }
    }
}
