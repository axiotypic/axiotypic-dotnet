// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        ArgumentOutOfRangeException.ThrowIfNegative(iterations);
        EmptySequenceException.ThrowIfEmpty(sample);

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
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 2);
        EmptySequenceException.ThrowIfEmpty(sample);
        ValidateInterval(level, method, alternative);
        if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated)
        {
            Jackknife.ValidateLength(sample.Length);
        }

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
            var left = new Tail(tail, reverse);
            var right = new Tail(tail, !reverse);
            if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated)
            {
                var normal = NormalDistribution.Standard;
                var z = twoSided ? normal.UpperQuantile(tail) : normal.Quantile(level);
                (left, right) = AdjustProbabilities(bias, acceleration, z);
            }

            var reflect = method == BootstrapIntervalMethod.Basic;
            if (reflect)
            {
                (left, right) = (right, left);
            }

            // Only the requested tail must be defined. The pooled buffer
            // belongs to this call, so sort it in place after computing BCa.
            var hasLower = alternative != AlternativeHypothesis.Less;
            var hasUpper = alternative != AlternativeHypothesis.Greater;
            if ((!hasLower || double.IsFinite(left.Probability)) && (!hasUpper || double.IsFinite(right.Probability)))
            {
                values.Sort();
                lower = hasLower ? Limit(values, left, estimate, reflect) : double.NegativeInfinity;
                upper = hasUpper ? Limit(values, right, estimate, reflect) : double.PositiveInfinity;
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

    private readonly record struct Tail(double Probability, bool FromUpper);

    private static double Limit(ReadOnlySpan<double> sorted, Tail tail, double estimate, bool reflect)
    {
        // Linear quantile, indexed from either end. Probability is at most
        // one half, so the next element exists even with two replicates.
        var position = tail.Probability * (sorted.Length - 1);
        var offset = (int)position;
        var fraction = position - offset;
        var a = tail.FromUpper ? sorted[^(offset + 1)] : sorted[offset];
        var b = tail.FromUpper ? sorted[^(offset + 2)] : sorted[offset + 1];
        if (fraction == 0 || a == b)
        {
            return reflect ? Math.FusedMultiplyAdd(2, estimate, -a) : a;
        }

        var quantile = Math.FusedMultiplyAdd(fraction, b - a, a);
        var limit = reflect ? Math.FusedMultiplyAdd(2, estimate, -quantile) : quantile;
        if (double.IsNormal(limit) && Math.Abs(limit) > 1e-8 * Math.Max(Math.Abs(a), Math.Abs(b)))
        {
            return limit;
        }

        // Cancellation during interpolation or reflection can expose the
        // rounding error in b - a. Combine both steps before rounding.
        var unit = InSubnormalUnits(1);
        var weight = InSubnormalUnits(fraction);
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
        var normal = NormalDistribution.Standard;
        return (Adjust(bias - z), Adjust(bias + z));

        Tail Adjust(double score)
        {
            var divisor = 1.0 - (acceleration * score);
            if (!(divisor > 0.0))
            {
                return new Tail(double.NaN, false);
            }

            var adjusted = bias + score / divisor;
            return new Tail(normal.UpperProbability(Math.Abs(adjusted)), adjusted > 0);
        }
    }

#pragma warning restore RS0026
}
