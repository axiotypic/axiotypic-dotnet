// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public static partial class Integrate
{
    /// <summary>Integrates equally spaced samples using the composite trapezoidal rule.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is not finite.</exception>
    public static double Trapezoid(ReadOnlySpan<double> y, double dx = 1) =>
        Samples(y, default, dx, default, uniform: true, simpson: false);

    /// <summary>Integrates y against x along the supplied path, including decreasing or repeated coordinates.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or a
    /// coordinate is not finite.</exception>
    public static double Trapezoid(ReadOnlySpan<double> y, ReadOnlySpan<double> x) =>
        Samples(y, x, 0, default, uniform: false, simpson: false);

    /// <summary>Integrates equally spaced samples by Simpson's rule with a quadratic final interval if necessary.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is zero or not finite.</exception>
    public static double Simpson(ReadOnlySpan<double> y, double dx = 1) =>
        Samples(y, default, dx, default, uniform: true, simpson: true);

    /// <summary>Integrates y over strictly monotone x using successive parabolas through three points.</summary>
    /// <remarks>Two points use the trapezoid. A leftover interval uses the final three points.</remarks>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or the
    /// coordinates are not finite and strictly monotone.</exception>
    public static double Simpson(ReadOnlySpan<double> y, ReadOnlySpan<double> x) =>
        Samples(y, x, 0, default, uniform: false, simpson: true);

    /// <summary>Returns one cumulative trapezoidal integral per sample, starting with zero.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is not finite.</exception>
    public static double[] CumulativeTrapezoid(ReadOnlySpan<double> y, double dx = 1) =>
        Cumulative(y, default, dx, uniform: true, simpson: false);

    /// <summary>Returns cumulative trapezoidal integrals along the supplied path, starting with zero.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or a
    /// coordinate is not finite.</exception>
    public static double[] CumulativeTrapezoid(ReadOnlySpan<double> y, ReadOnlySpan<double> x) =>
        Cumulative(y, x, 0, uniform: false, simpson: false);

    /// <summary>Writes cumulative trapezoidal integrals including an initial zero. The output must not overlap the input.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, or the destination is too short or
    /// overlaps it.</exception>
    public static void WriteCumulativeTrapezoid(ReadOnlySpan<double> y, Span<double> destination) =>
        CumulativeTrapezoid(y, 1, destination);

    /// <summary>Writes cumulative trapezoidal integrals including an initial zero. The output must not overlap the input.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, or the destination is too short or
    /// overlaps it.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is not finite.</exception>
    public static void WriteCumulativeTrapezoid(ReadOnlySpan<double> y, Span<double> destination, double dx) =>
        CumulativeTrapezoid(y, dx, destination);

    /// <summary>Writes cumulative trapezoidal integrals along x, including an initial zero. Use disjoint output storage.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or a
    /// coordinate is not finite. The destination is too short or overlaps an input.</exception>
    public static void WriteCumulativeTrapezoid(ReadOnlySpan<double> y, ReadOnlySpan<double> x,
        Span<double> destination) =>
        CumulativeTrapezoid(y, x, destination);

    /// <summary>Writes cumulative trapezoidal integrals including an initial zero. The output must not overlap the input.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, or the destination is too short or
    /// overlaps it.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is not finite.</exception>
    public static void CumulativeTrapezoid(ReadOnlySpan<double> y, double dx, Span<double> destination) =>
        Write(y, default, dx, destination, uniform: true, simpson: false);

    /// <summary>Writes cumulative trapezoidal integrals along x, including an initial zero. Use disjoint output storage.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or a
    /// coordinate is not finite. The destination is too short or overlaps an input.</exception>
    public static void CumulativeTrapezoid(ReadOnlySpan<double> y, ReadOnlySpan<double> x, Span<double> destination) =>
        Write(y, x, 0, destination, uniform: false, simpson: false);

    /// <summary>Returns cumulative integrals of successive quadratic interpolants, starting with zero.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is zero or not finite.</exception>
    public static double[] CumulativeSimpson(ReadOnlySpan<double> y, double dx = 1) =>
        Cumulative(y, default, dx, uniform: true, simpson: true);

    /// <summary>Returns cumulative Simpson integrals over strictly monotone x, starting with zero.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or the
    /// coordinates are not finite and strictly monotone.</exception>
    public static double[] CumulativeSimpson(ReadOnlySpan<double> y, ReadOnlySpan<double> x) =>
        Cumulative(y, x, 0, uniform: false, simpson: true);

    /// <summary>Writes cumulative Simpson integrals including an initial zero. The output must not overlap the input.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, or the destination is too short or
    /// overlaps it.</exception>
    public static void WriteCumulativeSimpson(ReadOnlySpan<double> y, Span<double> destination) =>
        CumulativeSimpson(y, 1, destination);

    /// <summary>Writes cumulative Simpson integrals including an initial zero. The output must not overlap the input.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, or the destination is too short or
    /// overlaps it.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is zero or not finite.</exception>
    public static void WriteCumulativeSimpson(ReadOnlySpan<double> y, Span<double> destination, double dx) =>
        CumulativeSimpson(y, dx, destination);

    /// <summary>Writes cumulative Simpson integrals over strictly monotone x. Use disjoint output storage.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or the
    /// coordinates are not finite and strictly monotone. The destination is too short or overlaps an input.</exception>
    public static void WriteCumulativeSimpson(ReadOnlySpan<double> y, ReadOnlySpan<double> x, Span<double> destination) =>
        CumulativeSimpson(y, x, destination);

    /// <summary>Writes cumulative Simpson integrals including an initial zero. The output must not overlap the input.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, or the destination is too short or
    /// overlaps it.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dx"/> is zero or not finite.</exception>
    public static void CumulativeSimpson(ReadOnlySpan<double> y, double dx, Span<double> destination) =>
        Write(y, default, dx, destination, uniform: true, simpson: true);

    /// <summary>Writes cumulative Simpson integrals over strictly monotone x. Use disjoint output storage.</summary>
    /// <exception cref="ArgumentException"><paramref name="y"/> is empty, <paramref name="x"/> has another length, or the
    /// coordinates are not finite and strictly monotone. The destination is too short or overlaps an input.</exception>
    public static void CumulativeSimpson(ReadOnlySpan<double> y, ReadOnlySpan<double> x, Span<double> destination) =>
        Write(y, x, 0, destination, uniform: false, simpson: true);

    private static double[] Cumulative(ReadOnlySpan<double> y, ReadOnlySpan<double> x, double dx,
        bool uniform, bool simpson)
    {
        var result = new double[y.Length];
        Samples(y, x, dx, result, uniform, simpson);
        return result;
    }

    private static void Write(ReadOnlySpan<double> y, ReadOnlySpan<double> x, double dx, Span<double> destination,
        bool uniform, bool simpson)
    {
        if (destination.Length < y.Length || destination.Overlaps(y) || destination.Overlaps(x))
        {
            throw new ArgumentException("Supply disjoint storage for one output per sample.", nameof(destination));
        }

        Samples(y, x, dx, destination, uniform, simpson);
    }

    private static double Samples(ReadOnlySpan<double> y, ReadOnlySpan<double> x, double dx,
        Span<double> destination, bool uniform, bool simpson)
    {
        if (y.IsEmpty)
        {
            throw new ArgumentException("Supply at least one sample.", nameof(y));
        }

        if (uniform)
        {
            if (!double.IsFinite(dx) || (simpson && dx == 0))
            {
                throw new ArgumentOutOfRangeException(nameof(dx));
            }
        }
        else
        {
            if (x.Length != y.Length)
            {
                throw new ArgumentException("Supply one coordinate per sample.", nameof(x));
            }

            var increasing = x[^1] > x[0];
            for (var i = 0; i < x.Length; i++)
            {
                if (!double.IsFinite(x[i]))
                {
                    throw new ArgumentException("Coordinates must be finite.", nameof(x));
                }

                if (simpson && i > 0 && (increasing ? x[i] <= x[i - 1] : x[i] >= x[i - 1]))
                {
                    throw new ArgumentException("Simpson integration needs strictly monotone coordinates.", nameof(x));
                }
            }
        }

        if (!destination.IsEmpty)
        {
            destination[0] = 0;
        }

        // Each partial interval needs a copy of the sum through the preceding complete panel.
        var sum = new NeumaierSum<double>();
        if (!simpson || y.Length <= 2)
        {
            for (var i = 1; i < y.Length; i++)
            {
                var pair = y[i - 1] + y[i];
                var mean = double.IsInfinity(pair) ? 0.5 * y[i - 1] + 0.5 * y[i] : 0.5 * pair;
                if (double.IsSubnormal(pair))
                {
                    sum.Add((uniform ? 0.5 * dx : HalfWidth(x[i - 1], x[i])) * pair);
                }
                else
                {
                    sum.Add(uniform ? dx * mean : Area(x[i - 1], x[i], mean));
                }
                if (!destination.IsEmpty)
                {
                    destination[i] = sum.GetSum();
                }
            }

            return sum.GetSum();
        }

        for (var i = 2; i < y.Length; i += 2)
        {
            var a = y[i - 2];
            var b = y[i - 1];
            var c = y[i];
            var (h, k, shift) = uniform ? (dx, dx, 0) : Widths(x[i - 2], x[i - 1], x[i]);
            var (exponent, minimumMean) = NormalizeTriple(ref a, ref b, ref c);
            if (!destination.IsEmpty)
            {
                var partial = sum;
                partial.Add(TryFirstInterval(a, b, c, h, k, exponent + shift, minimumMean, out var first) ? first
                    : RecoverArea(first, a, b, c, SampleGrid.At(x, i, dx), exponent, firstOnly: true));
                destination[i - 1] = partial.GetSum();
            }

            // Integrate the quadratic interpolant over both intervals in one
            // operation. Differences from the middle value preserve constants.
            var mean = h == k ? ((a + c) + 4 * b) / 6
                : b + ((2 - k / h) * (a - b) + (2 - h / k) * (c - b)) / 6;
            var area = uniform ? RescaleProduct(dx, 2 * mean, exponent)
                : ScaleByHalfWidth(x[i - 2], x[i], 2 * mean, exponent);
            sum.Add(Math.Abs(mean) >= minimumMean && double.IsFinite(area) ? area
                : RecoverArea(area, a, b, c, SampleGrid.At(x, i, dx), exponent, firstOnly: false));
            if (!destination.IsEmpty)
            {
                destination[i] = sum.GetSum();
            }
        }

        if ((y.Length & 1) == 0)
        {
            var (k, h, shift) = uniform ? (dx, dx, 0) : Widths(x[^3], x[^2], x[^1]);
            var a = y[^1];
            var b = y[^2];
            var c = y[^3];
            var (exponent, minimumMean) = NormalizeTriple(ref a, ref b, ref c);
            sum.Add(TryFirstInterval(a, b, c, h, k, exponent + shift, minimumMean, out var last) ? last
                : RecoverArea(last, a, b, c, SampleGrid.At(x, y.Length - 1, dx).Reflect(), exponent, firstOnly: true));
            if (!destination.IsEmpty)
            {
                destination[y.Length - 1] = sum.GetSum();
            }
        }

        return sum.GetSum();
    }

    private static (double First, double Second, int Shift) Widths(double a, double b, double c)
    {
        var h = b - a;
        var k = c - b;
        return double.IsFinite(h) && double.IsFinite(k) ? (h, k, 0) : (HalfWidth(a, b), HalfWidth(b, c), 1);
    }

    private readonly record struct SampleGrid(double Left, double Middle, double Right)
    {
        internal static SampleGrid At(ReadOnlySpan<double> x, int end, double dx) =>
            x.IsEmpty ? new(-dx, 0, dx) : new(x[end - 2], x[end - 1], x[end]);

        // Put the last interval first without changing the sign of the widths.
        internal SampleGrid Reflect() => new(-Right, -Middle, -Left);

        internal bool IsSymmetric()
        {
            var h = Middle - Left;
            var k = Right - Middle;
            return h == k && FloatingPointSummation<double>.RoundingError(Middle, -Left, h)
                == FloatingPointSummation<double>.RoundingError(Right, -Middle, k);
        }
    }

    // Integral on just the first interval of a three-point quadratic.
    // The correction to the trapezoid is -h³/6 times the second divided difference.
    private static bool TryFirstInterval(double a, double b, double c, double h, double k, int exponent,
        double minimumMean, out double area)
    {
        var denominator = 6 * (1 + k / h);
        var mean = (a + b) * 0.5 + ((b - a) - h / k * (c - b)) / denominator;
        area = RescaleProduct(h, mean, exponent);
        // An infinite denominator can erase the whole correction and leave a finite area.
        return Math.Abs(mean) >= minimumMean && double.IsFinite(area) && double.IsFinite(denominator);
    }

    // To recover from overflow or cancellation, integrate the parabola as a trapezoid minus width³/6 times
    // the second divided difference. Clear the denominators before combining the terms.
    private static double RecoverArea(double area, double a, double b, double c, in SampleGrid grid,
        int exponent, bool firstOnly)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b) || !double.IsFinite(c))
        {
            return area;
        }

        // A symmetric crossing has exactly zero area, even if the samples are too small to scale.
        if (!firstOnly && b == 0 && a == -c && grid.IsSymmetric())
        {
            return 0;
        }

        var left = ExactDouble.InSubnormalUnits(a);
        var middle = ExactDouble.InSubnormalUnits(b);
        var right = ExactDouble.InSubnormalUnits(c);
        // Subtract the coordinates exactly. Rounding the two widths can erase the entire area.
        var center = ExactDouble.InSubnormalUnits(grid.Middle);
        var first = center - ExactDouble.InSubnormalUnits(grid.Left);
        var second = ExactDouble.InSubnormalUnits(grid.Right) - center;
        var width = firstOnly ? first : first + second;
        var endpoints = left + (firstOnly ? middle : right);
        var curvature = (right - middle) * first - (middle - left) * second;
        var denominator = first * second * (first + second);
        var numerator = width * (3 * endpoints * denominator - width * width * curvature);
        // The area has one power of the sample unit and one of the spacing unit.
        return ExactDouble.DivideInSubnormalUnits(numerator,
            (6 * denominator) << (-ExactDouble.SubnormalExponent - exponent));
    }

    // Scale before differencing. Recompute the area exactly if scaling would lose a sample or if cancellation
    // in the weighted mean could lose more than half the digits of the largest scaled sample.
    private static (int Exponent, double MinimumMean) NormalizeTriple(ref double a, ref double b, ref double c)
    {
        // Abs removes negative zero. A NaN still propagates through both means regardless of the scale chosen.
        var magnitude = double.MaxNative(Math.Abs(a), double.MaxNative(Math.Abs(b), Math.Abs(c)));
        var exponent = NormalizationExponent(magnitude);
        var threshold = SmallSampleThreshold(exponent);
        if ((Math.Abs(a) < threshold && a != 0) || (Math.Abs(b) < threshold && b != 0)
            || (Math.Abs(c) < threshold && c != 0))
        {
            return (0, double.PositiveInfinity);
        }

        if (exponent != 0)
        {
            a = Math.ScaleB(a, -exponent);
            b = Math.ScaleB(b, -exponent);
            c = Math.ScaleB(c, -exponent);
            magnitude = Math.ScaleB(magnitude, -exponent);
        }

        return (exponent, 1e-8 * magnitude);
    }
}
