// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// A test of whether values are spread evenly between 0 and 1. It is made for leave-one-out values, which depend on each
/// other, but not every kind of dependence is safe.
/// </summary>
public static class UniformityTest
{
    // This keeps the statistic finite when a value is 0 or 1, and the sum of int.MaxValue terms too.
    private const double SmallestProbability = 1e-290;

    /// <summary>Tests whether probability integral transform (PIT) values are spread evenly between 0 and 1.</summary>
    /// <remarks>
    /// <para>
    /// The PIT value of an observation is the probability that the model gave to a value at or below it. If the model
    /// predicts well, these values spread evenly. A small p-value is evidence against an even spread.
    /// </para>
    /// <para>
    /// This is the pointwise order test of Tesso and Vehtari (2026), with the truncated Cauchy combination, which they call
    /// POT-C. It compares each sorted value with the beta distribution that it would have among independent values, and
    /// combines the p-values. The combined p-value is approximate. At a nominal 5%, the test rejects 6% to 7% of
    /// independent samples of 20 to 1,000 values that are spread evenly.
    /// </para>
    /// <para>
    /// Leave-one-out PIT values depend on each other, because any two of them share most of the data. If a high value makes
    /// the others lower, as when the rows of a group share an unknown mean, the test rejects good models less often than it
    /// states. If the values rise and fall together, it rejects them too often. With 100 values and a correlation of 0.05
    /// between every two, it rejected about 40% of good samples. Then a small p-value is not evidence against the model.
    /// </para>
    /// <para>
    /// The test finds values that crowd near 0 and 1, or to one side, more easily than values that crowd near the middle.
    /// So it can miss a model whose predictions are too wide.
    /// </para>
    /// <para>
    /// The values must come from a continuous distribution. For counts, choose a random point inside each step. A value of
    /// exactly 0 or 1 cannot come from an even spread, so it makes the p-value almost 0. A missing value makes every result
    /// NaN.
    /// </para>
    /// <para>
    /// Calculate the values from the distribution of the model where you can. If a value is the share of S simulated draws
    /// that are at or below the observation, it is 0 or 1 by chance about twice in S + 1 times, and the test then rejects a
    /// good model. So pass <c>(S share + u) / (S + 1)</c> instead, with a new random u between 0 and 1 for each value. If
    /// the draws are independent and continuous, these values spread evenly when the model is right.
    /// </para>
    /// <para>See <see href="https://arxiv.org/abs/2603.02928">Tesso and Vehtari (2026)</see>.</para>
    /// </remarks>
    /// <param name="values">The values, which stay in their order.</param>
    /// <exception cref="EmptySequenceException">There are no values.</exception>
    /// <exception cref="NumericsArgumentException">A value is below 0 or above 1.</exception>
    public static UniformityTestResult PitValues(ReadOnlySpan<double> values)
    {
        EmptySequenceException.ThrowIfEmpty(values);
        var hasMissing = false;
        foreach (var value in values)
        {
            if (value is < 0.0 or > 1.0)
            {
                throw new NumericsArgumentException("Every value must be between 0 and 1.", nameof(values));
            }

            hasMissing |= double.IsNaN(value);
        }

        var n = values.Length;
        var contributions = new double[n];
        if (hasMissing)
        {
            Array.Fill(contributions, double.NaN);
            return new UniformityTestResult(double.NaN, double.NaN, contributions);
        }

        using var sortedBuffer = new PooledBuffer<double>(n);
        using var orderBuffer = new PooledBuffer<int>(n);
        var sorted = sortedBuffer.Values;
        var order = orderBuffer.Values;
        values.CopyTo(sorted);
        for (var i = 0; i < n; i++)
        {
            order[i] = i;
        }

        sorted.Sort(order);
        var sum = 0.0;
        var harmonic = 0.0;
        for (var start = 0; start < n;)
        {
            var end = start;
            var shared = 0.0;
            do
            {
                shared += GetTerm(sorted[end], end + 1, n);
                harmonic += 1.0 / (end + 1);
                end++;
            }
            while (end < n && sorted[end] == sorted[start]);

            // Equal values share their terms, so that their order in the input does not matter.
            foreach (var index in order[start..end])
            {
                contributions[index] = shared / (end - start);
            }

            sum += shared;
            start = end;
        }

        // Appendix A.4 of the paper derives the Shapley values. With one value, the sum over the others is empty.
        if (n > 1)
        {
            for (var i = 0; i < n; i++)
            {
                var term = contributions[i];
                contributions[i] = (term + ((harmonic - 1.0) * (term - ((sum - term) / (n - 1))))) / n;
            }
        }

        // This is the upper tail of the Cauchy distribution. In this form it keeps its digits when it is small.
        var statistic = sum / n;
        return new UniformityTestResult(statistic, Math.Atan2(1.0, statistic) / Math.PI, contributions);
    }

    /// <summary>Tests whether the PIT values in a rank-one tensor are spread evenly between 0 and 1.</summary>
    /// <inheritdoc cref="PitValues(ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public static UniformityTestResult PitValues(ReadOnlyTensorSpan<double> values)
    {
        using var sample = new TensorSample<double>(values);
        return PitValues(sample.Values);
    }

    /// <inheritdoc cref="PitValues(ReadOnlySpan{double})"/>
    public static UniformityTestResult PitValues(IReadOnlySeries<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return PitValues(values.AsReadOnlySpan());
    }

    /// <summary>Gets the Cauchy value of the p-value of one sorted value, or 0 if that p-value is at least 0.5.</summary>
    private static double GetTerm(double value, int rank, int count)
    {
        // Among independent values with an even spread, the value of this rank has a beta distribution.
        var distribution = new BetaDistribution(rank, count + 1.0 - rank);
        var tail = value < distribution.Mean
            ? distribution.CumulativeProbability(value)
            : distribution.UpperProbability(value);

        // The tail beyond the mean can hold more than half, and then the other one is the smaller. Both hold at least 1/e,
        // because the density is log-concave, so the p-value from the other one would be above 0.5 too.
        var probability = 2.0 * tail;
        return probability >= 0.5 ? 0.0 : 1.0 / double.TanPi(Math.Max(probability, SmallestProbability));
    }
}
