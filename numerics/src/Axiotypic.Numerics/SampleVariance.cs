// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// The variance of a sample divided by an even power of two. The variance of values near 1e200 does not fit in a
/// <see cref="double"/>, and their standard deviation does.
/// </summary>
internal readonly struct SampleVariance
{
    private readonly double _scaled;
    private readonly int _exponent;

    private SampleVariance(double scaled, int exponent)
    {
        _scaled = scaled;
        _exponent = exponent;
    }

    /// <summary>Divides the sum of the squared deviations of a non-empty sample by <paramref name="divisor"/>.</summary>
    public static SampleVariance Create<T>(ReadOnlySpan<T> span, double divisor, T? center = null)
        where T : struct, INumberBase<T>
    {
        return FloatingReduction.Apply<T, SampleVariance, Variance<T>>(span, new(divisor, center));
    }

    public static SampleVariance CreateWithDoubleMean<T>(ReadOnlySpan<T> span, double divisor, double? mean)
        where T : struct, INumberBase<T>
    {
        return FloatingReduction.Apply<T, SampleVariance, Variance<double>>(span, new(divisor, mean));
    }

    private readonly struct Variance<TSource>(double divisor, TSource? center) : FloatingReduction.IOperation<SampleVariance>
        where TSource : struct, INumberBase<TSource>
    {
        public SampleVariance Missing => new(double.NaN, 0);

        public SampleVariance Invoke<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T>
        {
            if (center is not { } value)
            {
                return CreateCore(values, divisor);
            }

            return TSource.IsNaN(value) ? Missing : CreateCore(values, divisor, value);
        }
    }

    private static SampleVariance CreateCore<T>(ReadOnlySpan<T> span, double divisor)
        where T : struct, INumberBase<T>
    {
        var mean = Reduction.Mean<T, double>(span);

        if (double.IsNaN(mean)
            || (double.IsInfinity(mean) && NumericsNumberHelper.ConvertsExactlyToDouble<T>()))
        {
            // The mean of finite doubles is finite, so a value is missing or infinite. In another type a value can also
            // be too large for a double. That gives an infinity, which SampleCenter examines, or NaN if there are such
            // values on both sides of zero. Then the variance is too large as well.
            return new(double.NaN, 0);
        }

        var squares = 0.0;
        var sum = 0.0;

        if (typeof(T) == typeof(double))
        {
            (sum, squares) = InterleavedSums.Deviations(SpanViews.As<T, double>(span), mean, 1.0);
        }
        else
        {
            foreach (var item in span)
            {
                var deviation = NumericsNumberHelper.ConvertInputChecked<T, double>(item) - mean;
                squares += deviation * deviation;
                sum += deviation;
            }
        }

        // The deviations add up to zero, except for the rounding of the mean.
        squares -= sum * sum / span.Length;

        if (IsAccurate<T>(squares, mean, span.Length))
        {
            return new(squares / divisor, 0);
        }

        // This takes several more passes, so it serves only the samples that need it.
        var center = new SampleCenter<T, double>(span);
        var total = new NeumaierSum<double>();

        foreach (var item in span)
        {
            // A few large squares at the start would otherwise round every small one after them in the same direction.
            var deviation = center.GetDeviation(item);
            total.Add(deviation * deviation);
        }

        return new(total.GetSum() / divisor, center.Exponent);
    }

    /// <summary>Uses the supplied center, so the deviations need not add up to zero.</summary>
    private static SampleVariance CreateCore<T, TMean>(ReadOnlySpan<T> span, double divisor, TMean center)
        where T : struct, INumberBase<T>
        where TMean : struct, INumberBase<TMean>
    {
        var squares = SumSquares(span, center, 1.0);

        // A factor of 2³² in the squares covers every possible span length. At the other end, 2⁶⁴
        // brings any square that can affect the result out of the subnormal range.
        if (double.IsPositiveInfinity(squares))
        {
            return new(SumSquares(span, center, 1.0 / (1 << 16)) / divisor, 16);
        }

        return squares < 1e-280
            ? new(SumSquares(span, center, 1L << 32) / divisor, -32)
            : new(squares / divisor, 0);
    }

    private static double SumSquares<T, TMean>(ReadOnlySpan<T> span, TMean center, double scale)
        where T : struct, INumberBase<T>
        where TMean : struct, INumberBase<TMean>
    {
        var mean = NumericsNumberHelper.ConvertInputChecked<TMean, double>(center);
        if (double.IsNaN(mean))
        {
            // Subtracting a non-real center before conversion could cancel its imaginary part.
            return double.NaN;
        }

        if (typeof(T) == typeof(double))
        {
            return InterleavedSums.Deviations(SpanViews.As<T, double>(span), mean, scale).Squares;
        }

        var squares = 0.0;
        if (typeof(TMean) == typeof(double))
        {
            // Converting the mean to T can lose its fraction. Converting each item to double first
            // can lose the distance between neighboring large integers.
            foreach (var item in span)
            {
                var deviation = NumericsNumberHelper.GetDistance(item, mean, scale);
                squares += deviation * deviation;
            }

            return squares;
        }

        // FloatingReduction may have unwrapped an NA type.
        var origin = T.CreateChecked(center);
        foreach (var item in span)
        {
            var difference = !NumericsNumberHelper.ConvertsExactlyToDouble<T>()
                && T.IsNegative(item) == T.IsNegative(origin)
                ? NumericsNumberHelper.SubtractSameSign(item, origin)
                : NumericsNumberHelper.ConvertInputChecked<T, double>(item) - mean;
            var deviation = difference * scale;
            squares += deviation * deviation;
        }

        return squares;
    }

    /// <summary>Gets whether the values have no spread. Their standard deviation can also round to zero if they do.</summary>
    public bool IsZero => _scaled == 0.0;

    /// <summary>
    /// Gets the power of two that brings the largest of the standard deviations between one and two, or zero if none of
    /// them is a positive number. It can be too small for a <see cref="double"/>.
    /// </summary>
    public static int GetExponent(params ReadOnlySpan<SampleVariance> variances)
    {
        int? largest = null;

        foreach (var variance in variances)
        {
            if (variance._scaled is > 0.0 and < double.PositiveInfinity)
            {
                var exponent = Math.ILogB(Math.Sqrt(variance._scaled)) + variance._exponent;
                largest = Math.Max(largest ?? exponent, exponent);
            }
        }

        return largest ?? 0;
    }

    public double GetVariance()
    {
        return double.ScaleB(_scaled, 2 * _exponent);
    }

    /// <summary>Gets the standard deviation, divided by two to the power of <paramref name="exponent"/>.</summary>
    public double GetStandardDeviation(int exponent = 0)
    {
        return double.ScaleB(Math.Sqrt(_scaled), _exponent - exponent);
    }

    /// <summary>
    /// Returns whether a sum of squared deviations from a rounded mean is precise enough to use. It is not if a value
    /// is missing or infinite.
    /// </summary>
    public static bool IsAccurate<T>(double squares, double mean, int count)
    {
        // No square has overflowed, and any that vanished are too small to matter. The pattern also refuses NaN,
        // which the correction gives when the sum overflowed.
        if (squares is not (>= 1e-280 and <= 1e300))
        {
            return false;
        }

        // The mean rounds, and so do large integers and decimals when they are converted. Compare that with the
        // size of the deviations. The rounding of the mean is already allowed for, so values that convert exactly can
        // be much closer together.
        var smallestRatio = NumericsNumberHelper.ConvertsExactlyToDouble<T>()
            ? 1.0 / (1L << 30)
            : 1.0 / (1L << 10);

        return Math.Sqrt(squares / count) >= Math.Abs(mean) * smallestRatio;
    }
}
