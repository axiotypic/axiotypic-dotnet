// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Nonparametric bootstrap replicates and confidence intervals for sample statistics.</summary>
/// <remarks>
/// <para>
/// The bootstrap estimates how a statistic might vary if you repeated the study. For n observations, draw n times
/// from the sample with replacement. An observation can appear several times or be absent. Compute the statistic
/// on this new sample to obtain one replicate. The spread across replicates estimates the standard error.
/// </para>
/// <para>
/// Resample independent observations. Resampling individual measurements from the same subject or neighboring
/// points in a time series can lose important dependence.
/// </para>
/// Use a deterministic statistic that leaves the observations unchanged. Resamples reuse temporary storage.
/// Exceptions from the statistic propagate to the caller. A tensor sample must have rank one.
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics;
///
/// double[] times = [4, 5, 5, 6, 7, 9];
/// var result = Bootstrap.ConfidenceInterval&lt;double&gt;(
///     times, sample =&gt; sample.Mean(), iterations: 10_000,
///     seed: 42, maxDegreeOfParallelism: 1);
/// double mean = result.Estimate; // 6, computed on the original sample
/// double lower = result.Lower;
/// double upper = result.Upper;
/// </code>
/// By default the limits are the 2.5th and 97.5th percentiles of the replicate means. Reusing the seed repeats the
/// draws.
/// </example>
public static partial class Bootstrap
{
    /// <summary>
    /// Returns one mean per iteration. Each iteration draws as many observations as the original
    /// sample contains, uniformly and with replacement, from the supplied random stream.
    /// </summary>
    /// <remarks>
    /// A replicate containing an NA or NaN has a NaN mean. It consumes all its draws so that the
    /// positions used by later replicates do not depend on which observations were missing.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration count is negative.</exception>
    public static double[] Mean<T>(ReadOnlySpan<T> sample, int iterations, IRandomSource rng)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(rng);
        ValidateSample(sample.Length, iterations);

        var results = new double[iterations];
        for (var i = 0; i < iterations; i++)
        {
            results[i] = DrawMean(sample, rng);
        }

        return results;
    }

    /// <summary>Draws bootstrap means from a rank-one sample.</summary>
    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T}, int, IRandomSource)"/>
    [OverloadResolutionPriority(-1)]
    public static double[] Mean<T>(ReadOnlyTensorSpan<T> sample, int iterations, IRandomSource rng)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (SkipTensor(sample, iterations))
        {
            return [];
        }

        using var values = new TensorSample<T>(sample);
        return Mean(values.Values, iterations, rng);
    }

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T}, int, IRandomSource)"/>
    public static double[] Mean<T>(IReadOnlySeries<T> sample, int iterations, IRandomSource rng)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Mean(sample.AsReadOnlySpan(), iterations, rng);
    }

    private static void ValidateSample(int length, int iterations, int minimum = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, minimum);
        if (length == 0)
        {
            EmptySequenceException.Throw();
        }
    }

    // A broadcast view can have more observations than an array can hold. Validate it even for zero draws.
    private static bool SkipTensor<T>(ReadOnlyTensorSpan<T> sample, int iterations, ResamplingProgress? progress = null)
    {
        ValidateSample(TensorViews.VectorLength(sample), iterations);
        if (iterations != 0)
        {
            return false;
        }

        progress?.Begin(0);
        return true;
    }

    private static double DrawMean<T>(ReadOnlySpan<T> sample, IRandomSource rng)
        where T : struct, INumberBase<T>
    {
        var mean = new MeanAccumulator();
        for (var i = 0; i < sample.Length; i++)
        {
            var value = sample[rng.NextInt32(sample.Length)];
            mean.Add(NumericsNumberHelper.ConvertInputChecked<T, double>(value));
        }

        return mean.GetMean();
    }
}
