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
        ArgumentOutOfRangeException.ThrowIfNegative(iterations);
        EmptySequenceException.ThrowIfEmpty(sample);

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
