// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Estimates the density of the population behind a sample, as a smooth curve in place of a histogram.</summary>
/// <remarks>
/// The area under the curve between two points estimates the probability of a value in that interval. The height
/// is probability per unit of the horizontal axis and can exceed one. A smaller bandwidth shows finer detail,
/// while a larger one smooths away more of the variation.
/// The estimate centers a normal curve on each observation and averages the curves, using the supplied weights for
/// a weighted sample. See chapters 2 and 3 of Silverman (1986), Density Estimation for Statistics and Data
/// Analysis, https://doi.org/10.1201/9781315140919.
/// </remarks>
public static partial class KernelDensity
{
    // A kernel is left out of the sum beyond this many bandwidths. Its height there is below 1.1e-18 / bandwidth.
    private const double Reach = 9;

    // The curve goes this many bandwidths past the outermost values. At most 6.4e-5 of the area lies further out.
    private const double Margin = 4;

    // On this grid, the trapezoid rule integrates a normal curve almost to the last digit.
    private const double StepsPerBandwidth = 2;

    // A kernel between two limits is wide from this fraction of the space between them on. Reflecting it takes more and
    // more sums over the sample as it gets wider, and a cosine series needs at most twelve.
    private const double WideKernel = 0.25;

    // A term of the cosine series is left out if it cannot change the height by more than this fraction of the average.
    private const double SmallestTerm = 1e-18;

    // Points this many units in the last place apart are evenly spaced to within a thousandth.
    private const double MinimumStepInUlps = 1024;

    // How many kernels to evaluate at a time.
    private const int Chunk = 256;

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the sample and the presence of weights separate the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Estimates the density of a sample.</summary>
    /// <remarks>
    /// <para>
    /// <b>Limits.</b> Without a limit, the curve goes four bandwidths past the outermost values. With one, it stops at
    /// the limit, and the part of each kernel that would fall outside is reflected back inside. See Schuster (1985),
    /// Incorporating support constraints into nonparametric estimators of densities,
    /// https://doi.org/10.1080/03610928508828965. The reflected curve is flat at the limit. If the true density rises or
    /// falls steeply there, the estimate is less accurate near the limit than elsewhere.
    /// </para>
    /// <para>
    /// <b>One value, or equal values.</b> With a bandwidth, the curve is one kernel, reflected at the limits. A rule
    /// cannot choose a bandwidth for them, so the curve is undefined.
    /// </para>
    /// <para>
    /// <b>Missing values.</b> A missing or infinite value makes the curve undefined. An undefined
    /// <see cref="DensityCurve"/> has no points, and its bandwidth and mode are NaN.
    /// </para>
    /// <para>
    /// The order of the values does not matter. The method sorts a pooled copy in double precision.
    /// </para>
    /// </remarks>
    /// <param name="sample">The values.</param>
    /// <param name="options">The bandwidth, limits and number of points, or <see langword="null"/> for the
    /// defaults.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The bandwidth is not positive and finite, the rule is unknown, the
    /// lower limit is not below the upper one, or the number of points is outside its range.</exception>
    /// <exception cref="NumericsArgumentException">A value lies outside the limits. Or a <see cref="double"/> cannot hold
    /// the curve, because the numbers are too large or small, the bandwidth is too small beside the values, or the values
    /// differ only in digits that a <see cref="double"/> leaves out.</exception>
    public static DensityCurve Estimate<T>(ReadOnlySpan<T> sample, KernelDensityOptions? options = null)
        where T : struct, INumberBase<T>
    {
        return Estimate(sample, [], isWeighted: false, options);
    }

    /// <summary>Estimates the density of a rank-one sample.</summary>
    /// <inheritdoc cref="Estimate{T}(ReadOnlySpan{T}, KernelDensityOptions?)"/>
    [OverloadResolutionPriority(-1)]
    public static DensityCurve Estimate<T>(ReadOnlyTensorSpan<T> sample, KernelDensityOptions? options = null)
        where T : struct, INumberBase<T>
    {
        if (options is not null)
        {
            KernelDensityOptions.Validate(options);
        }

        using var values = new TensorSample<T>(sample);
        return Estimate(values.Values, options);
    }

    /// <inheritdoc cref="Estimate{T}(ReadOnlySpan{T}, KernelDensityOptions?)"/>
    public static DensityCurve Estimate<T>(IReadOnlySeries<T> sample, KernelDensityOptions? options = null)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Estimate(sample.AsReadOnlySpan(), options);
    }

    /// <summary>Estimates the density of a weighted sample.</summary>
    /// <remarks>
    /// <para>
    /// A weight of 3 counts a value three times, and gives the same curve as three copies of it. A weight of zero leaves
    /// the value out, even if it is missing or outside the limits.
    /// </para>
    /// <para>
    /// The curve at a given bandwidth depends only on the ratios of the weights. A rule also needs their total, because it
    /// treats the total as the size of the sample. If the weights are shares that add up to 1, as importance weights often
    /// do, multiply each by the number of independent values that the sample is worth. Kish's estimate of that number is
    /// the square of the sum of the weights, divided by the sum of their squares.
    /// </para>
    /// <para>
    /// Limits, equal values and missing values are treated as they are without weights.
    /// </para>
    /// </remarks>
    /// <param name="sample">The values.</param>
    /// <param name="weights">One weight for each value, not negative.</param>
    /// <param name="options">The bandwidth, limits and number of points, or <see langword="null"/> for the
    /// defaults.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A weight is negative, NaN or infinite, or the weights add up to zero or
    /// to more than a <see cref="double"/> can hold. Or the bandwidth is not positive and finite, the rule is unknown, the
    /// lower limit is not below the upper one, or the number of points is outside its range.</exception>
    /// <exception cref="NumericsArgumentException">The sample and the weights differ in length. A value lies outside the
    /// limits. A rule must choose the bandwidth for values that differ, and the weights add up to less than 2. Or a
    /// <see cref="double"/> cannot hold the curve, because the numbers are too large or small, the bandwidth is too small
    /// beside the values, or the values differ only in digits that a <see cref="double"/> leaves out.</exception>
    public static DensityCurve Estimate<T>(
        ReadOnlySpan<T> sample, ReadOnlySpan<double> weights, KernelDensityOptions? options = null)
        where T : struct, INumberBase<T>
    {
        return Estimate(sample, weights, isWeighted: true, options);
    }

    /// <summary>Estimates the density of a rank-one sample with rank-one weights.</summary>
    /// <inheritdoc cref="Estimate{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, KernelDensityOptions?)"/>
    [OverloadResolutionPriority(-1)]
    public static DensityCurve Estimate<T>(
        ReadOnlyTensorSpan<T> sample, ReadOnlyTensorSpan<double> weights, KernelDensityOptions? options = null)
        where T : struct, INumberBase<T>
    {
        if (options is not null)
        {
            KernelDensityOptions.Validate(options);
        }

        TensorViews.ValidateWeights(sample, weights);
        using var values = new TensorSample<T>(sample);
        using var shares = new TensorSample<double>(weights);
        return Estimate(values.Values, shares.Values, options);
    }

    /// <inheritdoc cref="Estimate{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, KernelDensityOptions?)"/>
    public static DensityCurve Estimate<T>(
        IReadOnlySeries<T> sample, IReadOnlySeries<double> weights, KernelDensityOptions? options = null)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(weights);
        return Estimate(sample.AsReadOnlySpan(), weights.AsReadOnlySpan(), options);
    }

#pragma warning restore RS0026

    private static DensityCurve Estimate<T>(
        ReadOnlySpan<T> sample, ReadOnlySpan<double> weights, bool isWeighted, KernelDensityOptions? options)
        where T : struct, INumberBase<T>
    {
        options ??= new KernelDensityOptions();
        KernelDensityOptions.Validate(options);
        EmptySequenceException.ThrowIfEmpty(sample);
        var total = isWeighted ? ValidateWeights(weights, sample.Length) : sample.Length;

        using var valueBuffer = new PooledBuffer<double>(sample.Length);
        using var weightBuffer = new PooledBuffer<double>(sample.Length);
        var values = valueBuffer.Values;
        var counts = weightBuffer.Values;
        var used = 0;
        var isTooLarge = false;
        for (var i = 0; i < sample.Length; i++)
        {
            if (isWeighted && weights[i] == 0)
            {
                continue;
            }

            if (T.IsNaN(sample[i]) || T.IsInfinity(sample[i]))
            {
                return DensityCurve.Undefined;
            }

            var value = NumericsNumberHelper.ConvertInputChecked<T, double>(sample[i]);
            isTooLarge |= !double.IsFinite(value);
            values[used] = value;
            counts[used++] = isWeighted ? weights[i] : 1;
        }

        // Wait for the end of the loop, so that a missing value later in the sample gives the same result as an earlier one.
        if (isTooLarge)
        {
            throw new NumericsArgumentException(
                "A value is too large for a double. Change the unit of the values.", nameof(sample));
        }

        values = values[..used];
        counts = counts[..used];
        values.Sort(counts);
        if (values[0] < options.Lower || values[^1] > options.Upper)
        {
            throw new NumericsArgumentException("A value lies outside the limits of the density.", nameof(sample));
        }

        // Whole-number weights and repeated values are the same from here on, to the last bit.
        used = MergeEqualValues(values, counts);
        values = values[..used];
        counts = counts[..used];
        if (options.Bandwidth is null && used == 1)
        {
            ThrowIfAnyDiffer(sample, weights, isWeighted);
            return DensityCurve.Undefined;
        }

        var bandwidth = options.Bandwidth ?? ChooseBandwidth(values, counts, total, options.Rule);
        foreach (ref var count in counts)
        {
            count /= total;
        }

        return Draw(values, counts, bandwidth, options);
    }

    /// <summary>Throws if values that are equal as a <see cref="double"/> differ in their own type.</summary>
    private static void ThrowIfAnyDiffer<T>(ReadOnlySpan<T> sample, ReadOnlySpan<double> weights, bool isWeighted)
        where T : struct, INumberBase<T>
    {
        T? first = null;
        for (var i = 0; i < sample.Length; i++)
        {
            if (isWeighted && weights[i] == 0)
            {
                continue;
            }

            first ??= sample[i];
            if (sample[i] != first.Value)
            {
                throw new NumericsArgumentException(
                    "The values differ only in digits that a double leaves out. Subtract a constant from them first.",
                    nameof(sample));
            }
        }
    }

    private static double ValidateWeights(ReadOnlySpan<double> weights, int length)
    {
        if (weights.Length != length)
        {
            throw new NumericsArgumentException("There must be one weight for each value.", nameof(weights));
        }

        // Summing ten weights of 0.2 without compensation falls just short of the minimum total of two.
        var sum = new NeumaierSum<double>();
        foreach (var weight in weights)
        {
            if (!(double.IsFinite(weight) && weight >= 0))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(weights), weight, "A weight must be finite and not negative.");
            }

            sum.Add(weight);
        }

        var total = sum.GetSum();
        if (!(double.IsFinite(total) && total > 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(weights), total, "The total of the weights must be positive and finite.");
        }

        return total;
    }

    /// <summary>Keeps one of each value, with the total weight of its copies, and returns how many there are.</summary>
    private static int MergeEqualValues(Span<double> sorted, Span<double> weights)
    {
        var used = 0;
        for (var i = 0; i < sorted.Length;)
        {
            var value = sorted[i];
            var sum = new NeumaierSum<double>();
            do
            {
                sum.Add(weights[i++]);
            }
            while (i < sorted.Length && sorted[i] == value);

            // Ties can add in a different order from the original sample.
            var weight = sum.GetSum();
            if (!double.IsFinite(weight))
            {
                throw new ArgumentOutOfRangeException(nameof(weights), weight, "The weight of a value must be finite.");
            }

            sorted[used] = value;
            weights[used++] = weight;
        }

        return used;
    }

    private static DensityCurve Draw(
        Span<double> values, ReadOnlySpan<double> shares, double bandwidth, KernelDensityOptions options)
    {
        var (lower, upper) = (options.Lower, options.Upper);

        var start = Math.Max(lower, values[0] - (Margin * bandwidth));
        var end = Math.Min(upper, values[^1] + (Margin * bandwidth));
        var points = GetPoints(values, start, end, bandwidth, options.PointCount);
        var heights = new double[points.Length];
        if (bandwidth >= WideKernel * (upper - lower))
        {
            SumCosines(values, shares, bandwidth, lower, upper - lower, points, heights);
        }
        else
        {
            // A reflection can overflow even when the point and the height both fit. Leave room for nine
            // bandwidths and two widths on either side. Only the pooled copy changes units.
            var scale = 1.0;
            if (Math.Max(Math.Abs(start), Math.Abs(end)) > double.MaxValue / 16 || bandwidth > double.MaxValue / 16)
            {
                scale = 1.0 / 16;
                foreach (ref var value in values)
                {
                    value *= scale;
                }

                lower *= scale;
                upper *= scale;
            }

            Span<double> scratch = stackalloc double[Chunk];
            var kernels = new KernelSum(values, shares, bandwidth * scale, scratch);
            for (var i = 0; i < points.Length; i++)
            {
                heights[i] = scale * kernels.Within(points[i] * scale, lower, upper);
            }
        }

        return new DensityCurve(points, heights, bandwidth, GetMode(points, heights));
    }

    /// <summary>Gets the heights between two limits from the Fourier series of the reflected kernels.</summary>
    /// <remarks>
    /// With all its reflections, a kernel repeats every two widths and is even about each limit, so its series has only
    /// cosines. The term with <c>k</c> half waves between the limits has the factor
    /// <c>exp(-(k π bandwidth / width)² / 2)</c>, which is the Fourier transform of the normal curve.
    /// </remarks>
    private static void SumCosines(ReadOnlySpan<double> values, ReadOnlySpan<double> shares, double bandwidth,
        double lower, double width, ReadOnlySpan<double> points, Span<double> heights)
    {
        // The first term is the average height.
        heights.Fill(1 / width);
        for (var k = 1; ; k++)
        {
            var phase = k * Math.PI;
            var exponent = phase * (bandwidth / width);
            var factor = 2 * Math.Exp(-0.5 * exponent * exponent);
            if (factor < SmallestTerm)
            {
                return;
            }

            var sum = 0.0;
            for (var i = 0; i < values.Length; i++)
            {
                sum += shares[i] * Math.Cos(phase * ((values[i] - lower) / width));
            }

            for (var i = 0; i < points.Length; i++)
            {
                heights[i] += factor * sum * Math.Cos(phase * ((points[i] - lower) / width)) / width;
            }
        }
    }

    private static double[] GetPoints(
        ReadOnlySpan<double> values, double start, double end, double bandwidth, int pointCount)
    {
        var closest = Math.Ceiling(StepsPerBandwidth * ((end - start) / bandwidth));
        var steps = Math.Max(pointCount - 1, closest);
        var step = (end - start) / steps;
        var largest = Math.Max(Math.Abs(start), Math.Abs(end));
        var spacing = largest == double.MaxValue
            ? largest - Math.BitDecrement(largest)
            : Math.BitIncrement(largest) - largest;

        // A range that overflows gives an infinite or undefined step. A very small bandwidth, or very small space between
        // two limits, gives an infinite height.
        if (!double.IsFinite(step) || !double.IsFinite(1 / bandwidth) || !double.IsFinite(1 / (end - start)) ||
            step < MinimumStepInUlps * spacing)
        {
            throw new NumericsArgumentException(
                $"A double cannot hold this density. The bandwidth is {bandwidth}, and the curve goes from {start} to " +
                $"{end}. If the values are close together for their size, subtract a constant from them. If they are very " +
                "large or very small, change their unit.");
        }

        if (closest < pointCount)
        {
            var even = new double[pointCount];
            for (var i = 0; i < even.Length; i++)
            {
                even[i] = i == steps ? end : start + (i * step);
            }

            return even;
        }

        // A few extreme values can make the range thousands of bandwidths wide. Leave out the grid points that no kernel
        // reaches, so that the length of the curve depends on the sample and not on its range. Go one point past the
        // reach of each kernel, so that the height at either side of such a gap is zero.
        var points = new List<double>();
        var next = 0L;
        foreach (var value in values)
        {
            var first = (long)Math.Max(0, Math.Ceiling((value - (Reach * bandwidth) - start) / step) - 1);
            var last = (long)Math.Min(steps, Math.Floor((value + (Reach * bandwidth) - start) / step) + 1);
            for (next = Math.Max(next, first); next <= last; next++)
            {
                points.Add(next == steps ? end : start + (next * step));
            }
        }

        return [.. points];
    }

    private static double GetMode(ReadOnlySpan<double> points, ReadOnlySpan<double> heights)
    {
        // For two close limits the average height can fit even when the reflected peak does not.
        var maximum = TensorPrimitives.Max(heights);
        if (!double.IsFinite(maximum))
        {
            throw new NumericsArgumentException(
                "A density height is too large for a double. Change the unit of the values.");
        }

        // The top of a peak is within a quarter of a bandwidth of a grid point, which is at least 96% as high. So the
        // highest point can lie on the lower of two peaks. Compare the tops, and only of peaks high enough to matter.
        var enough = 0.9 * maximum;
        var (mode, highest) = (double.NaN, double.NegativeInfinity);
        for (var i = 0; i < heights.Length; i++)
        {
            var height = heights[i];
            if (height < enough || (i > 0 && heights[i - 1] > height) ||
                (i < heights.Length - 1 && heights[i + 1] > height))
            {
                continue;
            }

            var (position, top) = (points[i], Math.Log(height));

            // A peak at either end is at a limit, because the curve goes well past the values where there is none.
            if (i > 0 && i < heights.Length - 1)
            {
                // The logarithm of one kernel is a parabola, so this is exact for one value.
                var before = Math.Log(height / heights[i - 1]);
                var after = Math.Log(height / heights[i + 1]);
                var curvature = before + after;
                if (curvature > 0)
                {
                    position += (points[i + 1] - position) * (before - after) / (2 * curvature);
                    top += (before - after) * (before - after) / (8 * curvature);
                }
            }

            if (top > highest)
            {
                (mode, highest) = (position, top);
            }
        }

        return mode;
    }

    /// <summary>The weighted sum of the normal curves around distinct values in ascending order.</summary>
    private readonly ref struct KernelSum(
        ReadOnlySpan<double> values, ReadOnlySpan<double> shares, double bandwidth, Span<double> scratch)
    {
        private const double InverseSquareRootOfTwoPi = 0.3989422804014327;

        private readonly ReadOnlySpan<double> _values = values;
        private readonly ReadOnlySpan<double> _shares = shares;
        private readonly Span<double> _scratch = scratch;

        /// <summary>Gets the height at a point between the limits, with all that falls outside reflected inside.</summary>
        public double Within(double x, double lower, double upper)
        {
            var height = At(x);
            var belowLower = lower - (x - lower);
            var aboveUpper = upper + (upper - x);
            if (double.IsFinite(lower))
            {
                height += At(belowLower);
            }

            if (double.IsFinite(upper))
            {
                height += At(aboveUpper);
            }

            // Two limits also reflect each reflection. Together, the reflections repeat every two widths. Only those of a
            // wide kernel reach further than the first repeat.
            var width = upper - lower;
            if (width <= Reach * bandwidth)
            {
                var shift = 2 * width;
                height += At(x - shift) + At(x + shift) + At(belowLower - shift) + At(aboveUpper + shift);
            }

            return height;
        }

        private double At(double x)
        {
            var first = FirstNotBelow(x - (Reach * bandwidth));
            var end = FirstNotBelow(x + (Reach * bandwidth));
            var sum = 0.0;
            while (first < end)
            {
                var values = _values.Slice(first, Math.Min(end - first, _scratch.Length));
                var shares = _shares.Slice(first, values.Length);
                var kernels = _scratch[..values.Length];
                for (var i = 0; i < values.Length; i++)
                {
                    var distance = (values[i] - x) / bandwidth;
                    kernels[i] = -0.5 * distance * distance;
                }

                ExponentialKernels.Exp(kernels, kernels);
                for (var i = 0; i < values.Length; i++)
                {
                    sum += shares[i] * kernels[i];
                }

                first += values.Length;
            }

            return sum * (InverseSquareRootOfTwoPi / bandwidth);
        }

        private int FirstNotBelow(double x)
        {
            var index = _values.BinarySearch(x);
            return index < 0 ? ~index : index;
        }
    }
}
