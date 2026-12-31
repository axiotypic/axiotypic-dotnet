// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The Kruskal-Wallis test, which compares several independent samples by the ranks of their values.</summary>
/// <remarks>
/// <para>
/// The null hypothesis is that every sample comes from the same distribution. A small p-value is evidence against that. It
/// does not say which samples differ, so it does not replace a comparison of each pair.
/// </para>
/// <para>
/// If the distributions have similar shapes and spreads, a small p-value also points to larger values in at least one
/// population than in another. If the spreads differ, the test can reject too often although no population tends to have
/// larger values, above all if the smallest samples have the widest spread. For the same reason, it compares medians only
/// if the shapes and spreads are the same.
/// </para>
/// <para>
/// The observations must be independent, so do not use the test for repeated measurements of the same subjects.
/// </para>
/// </remarks>
public static class KruskalWallisTest
{
    /// <summary>Tests whether independent samples could come from the same distribution.</summary>
    /// <remarks>
    /// <para>
    /// The test ranks all N values together and gives equal values their mean rank. With <c>n</c> values in a sample, H is
    /// N − 1 times the sum of <c>n (mean rank of the sample − mean of all ranks)²</c>, divided by the sum of the squared
    /// distances of all ranks from their mean. This includes the usual correction for ties. H depends only on the order of
    /// the values, so taking logarithms does not change it.
    /// </para>
    /// <para>
    /// The p-value uses a chi-squared distribution with one degree of freedom fewer than the number of samples. This is an
    /// approximation, which can be poor for small samples, or for larger ones if most values are equal. Check
    /// <see cref="KruskalWallisTestResult.SmallestSampleSize"/>.
    /// </para>
    /// </remarks>
    /// <param name="samples">
    /// At least two samples, which can differ in length. Each has at least one value. They stay as they are.
    /// </param>
    /// <returns>
    /// The statistic, its degrees of freedom and the p-value. If all values are equal, the ranks have no spread, so the
    /// statistic and the p-value are NaN.
    /// </returns>
    /// <exception cref="ArgumentNullException">The list or a sample is null.</exception>
    /// <exception cref="NumericsArgumentException">
    /// There are fewer than two samples, a sample is empty, or a value is missing or infinite.
    /// </exception>
    /// <exception cref="OverflowException">There are more than <see cref="int.MaxValue"/> values together.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] first = [27, 31, 29, 35, 30];
    /// double[] second = [33, 38, 36, 40, 35, 41];
    /// double[] third = [25, 28, 24, 30, 26];
    /// var test = KruskalWallisTest.IndependentSamples([first, second, third]);
    /// double h = test.Statistic;           // 11.27
    /// int degrees = test.DegreesOfFreedom; // 2
    /// double p = test.PValue;              // 0.0036
    /// </code>
    /// </example>
    public static KruskalWallisTestResult IndependentSamples<T>(IReadOnlyList<T[]> samples)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(samples);
        return Test(samples, static sample => sample);
    }

    /// <inheritdoc cref="IndependentSamples{T}(IReadOnlyList{T[]})"/>
    public static KruskalWallisTestResult IndependentSamples<T>(IReadOnlyList<IReadOnlySeries<T>> samples)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(samples);
        return Test(samples, static sample => sample.AsReadOnlySpan());
    }

    private static KruskalWallisTestResult Test<TSample, T>(
        IReadOnlyList<TSample> samples, Func<TSample, ReadOnlySpan<T>> getValues)
        where TSample : class
        where T : struct, INumber<T>
    {
        if (samples.Count < 2)
        {
            throw new NumericsArgumentException("The test needs at least two samples.", nameof(samples));
        }

        var (count, smallest) = (0, int.MaxValue);
        foreach (var sample in samples)
        {
            ArgumentNullException.ThrowIfNull(sample, nameof(samples));
            var length = getValues(sample).Length;
            if (length == 0)
            {
                throw new NumericsArgumentException("Every sample needs at least one value.", nameof(samples));
            }

            count = checked(count + length);
            smallest = Math.Min(smallest, length);
        }

        using var valueBuffer = new PooledBuffer<T>(count);
        using var rankBuffer = new PooledBuffer<double>(count);
        var values = valueBuffer.Values;
        var ranks = rankBuffer.Values;
        var start = 0;

        foreach (var sample in samples)
        {
            var source = getValues(sample);
            source.CopyTo(values[start..]);
            start += source.Length;
        }

        foreach (var value in values)
        {
            if (!T.IsFinite(value))
            {
                throw new NumericsArgumentException("Every value must be finite.", nameof(samples));
            }
        }

        _ = Stats.TryGetMeanRanks<T>(values, ranks, out var ties);

        // Subtracting the mean rank first loses no digits to cancellation. Both are multiples of a half, so each
        // difference is exact. With many samples, adding up their squares needs compensation.
        var center = (count + 1.0) / 2.0;
        var between = new NeumaierSum<double>();
        start = 0;

        foreach (var sample in samples)
        {
            var length = getValues(sample).Length;
            var sum = 0.0;

            foreach (var rank in ranks.Slice(start, length))
            {
                sum += rank - center;
            }

            between.Add(sum * (sum / length));
            start += length;
        }

        // Ties leave less spread among the ranks. If all values are equal, there is none, and this is zero over zero.
        var total = (double)(Stats.GetCubeLessItself(count) - ties) / 12.0;
        var statistic = (count - 1.0) * (between.GetSum() / total);
        var degrees = samples.Count - 1;
        return new KruskalWallisTestResult
        {
            Statistic = statistic,
            DegreesOfFreedom = degrees,
            PValue = double.IsNaN(statistic) ? double.NaN : new ChiSquaredDistribution(degrees).UpperProbability(statistic),
            SmallestSampleSize = smallest,
        };
    }
}
