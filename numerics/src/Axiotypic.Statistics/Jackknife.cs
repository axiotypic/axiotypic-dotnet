// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Statistics;

/// <summary>Estimates bias and standard error by leaving out one observation at a time.</summary>
/// <remarks>
/// With n observations, the jackknife produces n estimates. If one changes sharply when a particular observation
/// is left out, that observation has a large influence on the statistic.
/// Use a statistic that is defined for both sample sizes. It receives the original element type,
/// including missing values, and should leave observations unchanged. Delete-one samples reuse a
/// temporary buffer. Exceptions from the statistic propagate to the caller. No random draws are needed.
/// </remarks>
public static class Jackknife
{
    /// <summary>
    /// Returns one value per observation. Value <c>i</c> is the statistic of the sample with element
    /// <c>i</c> omitted and all other elements in their original order.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The sample has fewer than two observations.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] sample = [2, 4, 9];
    /// double[] means = Jackknife.Replicates&lt;double&gt;(sample, x =&gt; x.Mean());
    /// // [6.5, 5.5, 3] after omitting 2, 4 and 9 in turn
    /// </code>
    /// </example>
    public static double[] Replicates<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ValidateLength(sample.Length);

        var values = new double[sample.Length];
        Fill(sample, statistic, values);
        return values;
    }

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double})"/>
    [OverloadResolutionPriority(-1)]
    public static double[] Replicates<T>(ReadOnlyTensorSpan<T> sample, Func<ReadOnlySpan<T>, double> statistic)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        using var values = new TensorSample<T>(sample);
        return Replicates(values.Values, statistic);
    }

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double})"/>
    public static double[] Replicates<T>(IReadOnlySeries<T> sample, Func<ReadOnlySpan<T>, double> statistic)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Replicates(sample.AsReadOnlySpan(), statistic);
    }

    /// <summary>Estimates the bias and standard error of a sample statistic.</summary>
    /// <remarks>
    /// The bias is the mean difference between the leave-one-out values and the full estimate times
    /// <c>n - 1</c>. The standard error is their population standard deviation times <c>√(n - 1)</c>.
    /// Both are NaN when the estimate or any replicate is nonfinite.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sample has fewer than two observations.</exception>
    public static JackknifeResult Estimate<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ValidateLength(sample.Length);

        var estimate = statistic(sample);
        using var buffer = new PooledBuffer<double>(sample.Length);
        var values = buffer.Values;
        Fill(sample, statistic, values);

        var bias = double.NaN;
        var error = double.NaN;
        if (double.IsFinite(estimate) && !values.ContainsAnyExceptInRange(double.MinValue, double.MaxValue))
        {
            // Accumulate the bias in the original units and scale only the squares.
            // Dividing by n before multiplying by n - 1 can erase a subnormal bias.
            var center = new SampleCenter<double, double>(values);
            var differences = new FiniteSum();
            var squares = 0.0;
            foreach (var value in values)
            {
                differences.Add(value);
                differences.Add(-estimate);
                var deviation = center.GetDeviation(value);
                squares += deviation * deviation;
            }

            bias = differences.Scale(values.Length - 1, values.Length);
            error = Math.ScaleB(Math.Sqrt(squares * (values.Length - 1) / values.Length), center.Exponent);
        }

        return new JackknifeResult { Estimate = estimate, Bias = bias, StandardError = error };
    }

    /// <inheritdoc cref="Estimate{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double})"/>
    [OverloadResolutionPriority(-1)]
    public static JackknifeResult Estimate<T>(ReadOnlyTensorSpan<T> sample, Func<ReadOnlySpan<T>, double> statistic)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        using var values = new TensorSample<T>(sample);
        return Estimate(values.Values, statistic);
    }

    /// <inheritdoc cref="Estimate{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double})"/>
    public static JackknifeResult Estimate<T>(IReadOnlySeries<T> sample, Func<ReadOnlySpan<T>, double> statistic)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Estimate(sample.AsReadOnlySpan(), statistic);
    }

    internal static void Fill<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic, Span<double> values)
    {
        using var buffer = new PooledBuffer<T>(sample.Length - 1);
        var reduced = buffer.Values;
        sample[1..].CopyTo(reduced);
        values[0] = statistic(reduced);
        for (var i = 1; i < sample.Length; i++)
        {
            // Moving the gap one place to the right changes just one element.
            reduced[i - 1] = sample[i - 1];
            values[i] = statistic(reduced);
        }
    }

    internal static void ValidateLength(int length)
    {
        if (length < 2)
        {
            NumericsArgumentException.Throw("Leaving out one observation requires a sample of at least two.");
        }
    }
}
