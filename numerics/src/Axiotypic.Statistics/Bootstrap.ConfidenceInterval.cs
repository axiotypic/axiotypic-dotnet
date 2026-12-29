// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Statistics;

public static partial class Bootstrap
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the sample separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>
    /// Evaluates a statistic on each bootstrap sample, using the same indices and draw order as
    /// <see cref="Mean{T}(ReadOnlySpan{T}, int, IRandomSource)"/>.
    /// </summary>
    /// <remarks>
    /// Each resample contains as many observations as the original. The statistic receives the original
    /// element type, including missing values. Its return value is recorded even when nonfinite.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration count is negative.</exception>
    public static double[] Replicates<T>(
        ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic, int iterations, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(rng);
        ValidateSample(sample.Length, iterations);

        var values = new double[iterations];
        if (iterations > 0)
        {
            Fill(sample, statistic, values, rng);
        }

        return values;
    }

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, IRandomSource)"/>
    [OverloadResolutionPriority(-1)]
    public static double[] Replicates<T>(
        ReadOnlyTensorSpan<T> sample, Func<ReadOnlySpan<T>, double> statistic, int iterations, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(rng);
        if (SkipTensor(sample, iterations))
        {
            return [];
        }

        using var values = new TensorSample<T>(sample);
        return Replicates(values.Values, statistic, iterations, rng);
    }

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, IRandomSource)"/>
    public static double[] Replicates<T>(
        IReadOnlySeries<T> sample, Func<ReadOnlySpan<T>, double> statistic, int iterations, IRandomSource rng)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Replicates(sample.AsReadOnlySpan(), statistic, iterations, rng);
    }

    /// <summary>Computes a confidence interval and a standard error for a sample statistic.</summary>
    /// <remarks>
    /// The statistic sees the full sample and then each resample. For BCa it must also accept a sample
    /// one element shorter. A nonfinite estimate or bootstrap replicate gives NaN limits and standard
    /// error. Undefined BCa adjustments, including constant jackknife estimates, give NaN limits.
    /// All methods use the same draws and interpolate quantiles linearly.
    /// Greater gives a lower bound and Less gives an upper bound. The other limit is infinite.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">BCa needs at least two observations.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Fewer than two iterations, a level outside the open interval (0, 1) or an unknown method or alternative.
    /// </exception>
    public static BootstrapResult ConfidenceInterval<T>(
        ReadOnlySpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(rng);
        ValidateInterval(sample.Length, iterations, level, method, alternative);

        var estimate = statistic(sample);
        using var buffer = new PooledBuffer<double>(iterations);
        var values = buffer.Values;
        Fill(sample, statistic, values, rng);

        var bias = Bias(estimate, values, method);
        var acceleration = double.NaN;
        if (double.IsFinite(bias))
        {
            using var jackknife = new PooledBuffer<double>(sample.Length);
            Jackknife.Fill(sample, statistic, jackknife.Values);
            acceleration = Acceleration(jackknife.Values);
        }

        return Summarize(estimate, values, level, method, alternative, bias, acceleration);
    }

    /// <summary>Computes an interval from existing replicates without modifying their order.</summary>
    /// <remarks>
    /// Supply one delete-one estimate per original observation for BCa. A nonfinite estimate or replicate
    /// gives NaN limits and standard error. A nonfinite delete-one estimate gives NaN BCa limits.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">BCa requires at least two delete-one estimates in <paramref name="jackknife"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Fewer than two replicates, a level outside the open interval (0, 1) or an unknown method or alternative.
    /// </exception>
    public static BootstrapResult ConfidenceIntervalFromReplicates(double estimate, ReadOnlySpan<double> replicates,
        double level = 0.95, BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided, ReadOnlySpan<double> jackknife = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(replicates.Length, 2, nameof(replicates));
        ValidateInterval(level, method, alternative);
        if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated && jackknife.Length < 2)
        {
            throw new NumericsArgumentException("BCa requires at least two delete-one estimates.", nameof(jackknife));
        }

        using var buffer = new PooledBuffer<double>(replicates.Length);
        replicates.CopyTo(buffer.Values);
        var bias = Bias(estimate, replicates, method);
        return Summarize(estimate, buffer.Values, level, method, alternative, bias,
            double.IsFinite(bias) ? Acceleration(jackknife) : double.NaN);
    }

    private static void ValidateInterval(int length, int iterations, double level, BootstrapIntervalMethod method,
        AlternativeHypothesis alternative)
    {
        ValidateSample(length, iterations, minimum: 2);
        ValidateInterval(level, method, alternative);
        if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated)
        {
            Jackknife.ValidateLength(length);
        }
    }

    private static void ValidateInterval(double level, BootstrapIntervalMethod method, AlternativeHypothesis alternative)
    {
        StudentTInference.ValidateLevel(level);

        if (!Enum.IsDefined(method))
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The interval method is unknown.");
        }

        StudentTInference.Validate(alternative);
    }

    private static BootstrapResult Summarize(double estimate, Span<double> values, double level,
        BootstrapIntervalMethod method, AlternativeHypothesis alternative, double bias, double acceleration)
    {
        var error = double.NaN;
        var lower = double.NaN;
        var upper = double.NaN;
        if (double.IsFinite(estimate) && !values.ContainsAnyExceptInRange(double.MinValue, double.MaxValue))
        {
            error = Stats.StandardDeviation(values);
            var twoSided = alternative == AlternativeHypothesis.TwoSided;
            // Work from the nearer end. Forming 1 - tail can round to one
            // even when the upper limit is distinct from the maximum.
            var reverse = !twoSided && level < 0.5;
            var tail = twoSided ? 0.5 * (1.0 - level) : Math.Min(level, 1.0 - level);
            var left = new Tail(tail, reverse, twoSided ? level : 0);
            var right = new Tail(tail, !reverse, twoSided ? level : 0);
            // With neither correction BCa is the percentile interval, even at an extreme level.
            if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated && (bias != 0 || acceleration != 0))
            {
                var z = twoSided ? NormalFunctions.MagnitudeWithin(level) : NormalDistribution.Standard.Quantile(level);
                (left, right) = AdjustProbabilities(bias, acceleration, z);
            }

            var reflect = method == BootstrapIntervalMethod.Basic;
            if (reflect)
            {
                (left, right) = (right, left);
            }

            // Only the requested tail must be defined.
            var hasLower = alternative != AlternativeHypothesis.Less;
            var hasUpper = alternative != AlternativeHypothesis.Greater;
            if ((!hasLower || double.IsFinite(left.Probability)) && (!hasUpper || double.IsFinite(right.Probability)))
            {
                // As in Stats.Quantiles, sort a small buffer once instead of selecting twice.
                var sorted = values.Length < 64;
                if (sorted)
                {
                    values.Sort();
                }

                lower = hasLower ? Limit(values, left, estimate, reflect, sorted) : double.NegativeInfinity;
                upper = hasUpper ? Limit(values, right, estimate, reflect, sorted) : double.PositiveInfinity;
            }
        }

        return new BootstrapResult
        {
            Estimate = estimate,
            StandardError = error,
            Lower = lower,
            Upper = upper,
            Level = level,
            Method = method,
            Alternative = alternative,
            Iterations = values.Length,
        };
    }

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, double}, int, IRandomSource, double, BootstrapIntervalMethod, AlternativeHypothesis)"/>
    [OverloadResolutionPriority(-1)]
    public static BootstrapResult ConfidenceInterval<T>(
        ReadOnlyTensorSpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(rng);
        ValidateInterval(TensorViews.VectorLength(sample), iterations, level, method, alternative);
        using var values = new TensorSample<T>(sample);
        return ConfidenceInterval(values.Values, statistic, iterations, rng, level, method, alternative);
    }

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, double}, int, IRandomSource, double, BootstrapIntervalMethod, AlternativeHypothesis)"/>
    public static BootstrapResult ConfidenceInterval<T>(
        IReadOnlySeries<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return ConfidenceInterval(sample.AsReadOnlySpan(), statistic, iterations, rng, level, method, alternative);
    }

    // If CentralLevel is positive, the exact tail probability is (1 - CentralLevel) / 2.
    private readonly record struct Tail(double Probability, bool FromUpper, double CentralLevel = 0);

    private static double Limit(Span<double> values, Tail tail, double estimate, bool reflect, bool sorted)
    {
        // Measure from the nearest observation. Rounding the position before subtracting
        // its index can lose the entire gap. So can forming 1 - level for a narrow interval.
        var last = values.Length - 1;
        var offset = (int)Math.Round(tail.Probability * last);
        var gap = tail.CentralLevel > 0
            ? Math.FusedMultiplyAdd(-tail.CentralLevel, 0.5 * last, 0.5 * last - offset)
            : Math.FusedMultiplyAdd(tail.Probability, last, -offset);
        var index = tail.FromUpper ? last - offset : offset;
        var neighbor = index + Math.Sign(tail.FromUpper ? -gap : gap);
        if (!sorted)
        {
            Selection.Place(values, Math.Min(index, neighbor), Math.Max(index, neighbor));
        }

        var a = values[index];
        var b = values[neighbor];
        if (a == b)
        {
            return reflect ? Math.FusedMultiplyAdd(2, estimate, -a) : a;
        }

        var quantile = Math.FusedMultiplyAdd(Math.Abs(gap), b - a, a);
        var limit = reflect ? Math.FusedMultiplyAdd(2, estimate, -quantile) : quantile;
        if (double.IsNormal(limit) && Math.Abs(limit) > 1e-8 * Math.Max(Math.Abs(a), Math.Abs(b)))
        {
            return limit;
        }

        // Cancellation can expose rounding in either the gap or b - a. Keep the
        // denominator of two so even a subnormal level survives the interpolation.
        var unit = InSubnormalUnits(2);
        var probability = tail.CentralLevel > 0
            ? InSubnormalUnits(1) - InSubnormalUnits(tail.CentralLevel)
            : 2 * InSubnormalUnits(tail.Probability);
        var weight = BigInteger.Abs(probability * last - unit * offset);
        var sum = (unit - weight) * InSubnormalUnits(a) + weight * InSubnormalUnits(b);
        return DivideInSubnormalUnits(reflect ? 2 * unit * InSubnormalUnits(estimate) - sum : sum, unit);
    }

    private static void Fill<T>(
        ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic, Span<double> values, IRandomSource rng)
    {
        using var buffer = new PooledBuffer<T>(sample.Length);
        var resample = buffer.Values;
        for (var i = 0; i < values.Length; i++)
        {
            Draw(sample, resample, rng);
            values[i] = statistic(resample);
        }
    }

    private static void Draw<T>(ReadOnlySpan<T> sample, Span<T> resample, IRandomSource rng)
    {
        for (var i = 0; i < resample.Length; i++)
        {
            resample[i] = sample[rng.NextInt32(sample.Length)];
        }
    }

    private static double Bias(double estimate, ReadOnlySpan<double> values, BootstrapIntervalMethod method)
    {
        if (method != BootstrapIntervalMethod.BiasCorrectedAndAccelerated || !double.IsFinite(estimate)
            || values.ContainsAnyExceptInRange(double.MinValue, double.MaxValue))
        {
            return double.NaN;
        }

        // Midrank counts ties with the observed estimate at half weight.
        var rank = 0.0;
        foreach (var value in values)
        {
            rank += value < estimate ? 1.0 : value == estimate ? 0.5 : 0.0;
        }

        return NormalDistribution.Standard.Quantile(rank / values.Length);
    }

    // The influence values are proportional to the negated jackknife deviations.
    private static double Acceleration(ReadOnlySpan<double> jackknife) =>
        -Stats.PopulationSkewness(jackknife) / (6.0 * Math.Sqrt(jackknife.Length));

    private static (Tail Left, Tail Right) AdjustProbabilities(double bias, double acceleration, double z)
    {
        return (Adjust(bias - z), Adjust(bias + z));

        Tail Adjust(double score)
        {
            var divisor = 1.0 - (acceleration * score);
            if (!(divisor > 0.0))
            {
                return new Tail(double.NaN, false);
            }

            var adjusted = bias + score / divisor;
            // Keep the central probability when a tail is close to a half.
            var (within, beyond) = NormalFunctions.MagnitudeTails(Math.Abs(adjusted), 1);
            return new Tail(0.5 * beyond, adjusted > 0, within < 0.5 ? within : 0);
        }
    }

#pragma warning restore RS0026
}
