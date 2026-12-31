// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>Tukey's test, which compares the means of every pair of several independent groups.</summary>
/// <remarks>
/// <para>
/// A separate t-test for each pair finds differences by chance too often, because there are many pairs. This test allows for
/// all of them. If all the population means are equal, the chance of finding any difference at the 5% level is at most 5%.
/// </para>
/// <para>
/// The observations must be independent, within a group and between groups. Each group must come from a normal population,
/// and all the populations must have the same variance. The test pools the groups to estimate that variance. If the
/// variances differ, the p-values can be too small or too large, most of all when the group sizes differ too.
/// </para>
/// </remarks>
public static class TukeyTest
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the groups separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Compares the means of every pair of groups, with p-values and intervals that allow for all the pairs.</summary>
    /// <remarks>
    /// <para>
    /// The size of each difference is divided by its standard error and multiplied by √2. If the population means are
    /// equal, the largest of these values follows a <see cref="StudentizedRangeDistribution"/>. For groups of the same size
    /// the p-values and the confidence level are exact under the assumptions. For different sizes this is the Tukey-Kramer
    /// method. <see href="https://doi.org/10.1214/aos/1176346392">Hayter (1984)</see> proved that it is conservative: the
    /// chance of any false finding is no more than stated, and the intervals hold all the true differences together with at
    /// least the stated confidence. With two groups the results are those of a t-test with equal variances.
    /// </para>
    /// <para>
    /// If no group has any spread, different means give a p-value of zero, equal means give NaN, and each interval is the
    /// difference alone. The differences between large integers or decimals are kept, as in <see cref="TTest"/>. With three
    /// groups or more, each pair takes about a millisecond, or up to about 15 with fewer than four degrees of freedom.
    /// </para>
    /// <para>See <see href="https://doi.org/10.2307/3001469">Kramer (1956)</see> for groups of different sizes.</para>
    /// </remarks>
    /// <param name="groups">
    /// At least two groups, which can differ in size. Each has at least one value, and one of them has more. They stay as
    /// they are.
    /// </param>
    /// <param name="level">The confidence level that all the intervals share, such as 0.95, strictly between 0 and 1.</param>
    /// <returns>Each pair once, with the group that is earlier in the list first.</returns>
    /// <exception cref="ArgumentNullException">The list or a group is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="NumericsArgumentException">
    /// There are fewer than two groups, a group is empty, every group has one value, or a value is missing or infinite.
    /// </exception>
    /// <exception cref="OverflowException">
    /// There are more than <see cref="int.MaxValue"/> values, or more pairs than an array can hold.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] first = [24, 27, 25, 28, 26];
    /// double[] second = [31, 29, 33, 30, 32];
    /// double[] third = [27, 25, 29, 28];
    /// var test = TukeyTest.PairwiseMeans([first, second, third]);
    /// var pair = test.Comparisons[0];               // The first group and the second.
    /// double difference = pair.Difference;          // -5
    /// double p = pair.PValue;                       // 0.0013
    /// var (lower, upper) = pair.ConfidenceInterval; // -7.76 to -2.24
    /// </code>
    /// </example>
    public static TukeyTestResult PairwiseMeans<T>(IReadOnlyList<T[]> groups, double level = 0.95)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(groups);
        return Test(groups, static group => group, level);
    }

    /// <inheritdoc cref="PairwiseMeans{T}(IReadOnlyList{T[]}, double)"/>
    public static TukeyTestResult PairwiseMeans<T>(IReadOnlyList<IReadOnlySeries<T>> groups, double level = 0.95)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(groups);
        return Test(groups, static group => group.AsReadOnlySpan(), level);
    }
#pragma warning restore RS0026

    private static TukeyTestResult Test<TGroup, T>(
        IReadOnlyList<TGroup> groups, Func<TGroup, ReadOnlySpan<T>> getValues, double level)
        where TGroup : class
        where T : struct, INumber<T>
    {
        var degreesOfFreedom = Validate(groups, getValues, level);
        var count = groups.Count;
        var pairs = (long)count * (count - 1) / 2;
        if (pairs > Array.MaxLength)
        {
            throw new OverflowException("There are too many pairs of groups.");
        }

        // The variance has a scale of its own, because it can be far smaller or larger than the values.
        var shares = new SampleVariance[count];
        var largest = 0.0;
        for (var i = 0; i < count; i++)
        {
            shares[i] = SampleVariance.Create(getValues(groups[i]), degreesOfFreedom);
            largest = Math.Max(largest, shares[i].GetStandardDeviation(2));
        }

        // The larger exponent leaves room for the sum of the squares.
        var exponent = 2 + TTest.GetExponent(largest);
        var squares = 0.0;
        foreach (var share in shares)
        {
            var part = share.GetStandardDeviation(exponent);
            squares += part * part;
        }

        var deviation = Math.Sqrt(squares);
        var distribution = new StudentizedRangeDistribution(count, degreesOfFreedom);

        // Subtracting a small level from one would lose digits. The interval is a number of standard errors, which are √2
        // times the unit of the studentized range.
        var critical = (level < 0.5 ? distribution.Quantile(level) : distribution.UpperQuantile(1.0 - level)) / Math.Sqrt(2.0);
        var comparisons = new TukeyComparison[pairs];
        var next = 0;

        for (var i = 0; i < count; i++)
        {
            var x = getValues(groups[i]);
            for (var j = i + 1; j < count; j++)
            {
                var y = getValues(groups[j]);
                var error = deviation * Math.Sqrt((1.0 / x.Length) + (1.0 / y.Length));
                var (difference, distance, distanceExponent) = TTest.GetMeanDifference(
                    x, y, 0.0, IsConstant(shares[i]), IsConstant(shares[j]), error, exponent);
                var statistic = Math.Abs(double.ScaleB(distance / error, distanceExponent - exponent));
                var standardError = double.ScaleB(error, exponent);

                comparisons[next++] = new TukeyComparison
                {
                    First = i,
                    Second = j,
                    Difference = difference,
                    StandardError = standardError,
                    PValue = distribution.UpperProbability(statistic * Math.Sqrt(2.0)),
                    ConfidenceInterval = StudentTInference.GetCentralInterval(difference, standardError, new Scaled(critical, 0)),
                };
            }
        }

        return new TukeyTestResult(comparisons, level, degreesOfFreedom, double.ScaleB(squares, 2 * exponent));

        // Scaling up keeps a spread that is too small for a double from looking like none.
        static bool IsConstant(SampleVariance variance) => variance.GetStandardDeviation(-1_000) == 0.0;
    }

    /// <summary>Checks the arguments and gets the number of values less the number of groups.</summary>
    private static int Validate<TGroup, T>(
        IReadOnlyList<TGroup> groups, Func<TGroup, ReadOnlySpan<T>> getValues, double level)
        where TGroup : class
        where T : struct, INumber<T>
    {
        StudentTInference.ValidateLevel(level);
        if (groups.Count < 2)
        {
            throw new NumericsArgumentException("The test needs at least two groups.", nameof(groups));
        }

        var count = 0;
        foreach (var group in groups)
        {
            ArgumentNullException.ThrowIfNull(group, nameof(groups));
            var values = getValues(group);
            if (values.IsEmpty)
            {
                throw new NumericsArgumentException("Every group needs at least one value.", nameof(groups));
            }

            foreach (var value in values)
            {
                if (!T.IsFinite(value))
                {
                    throw new NumericsArgumentException("Every value must be finite.", nameof(groups));
                }
            }

            count = checked(count + values.Length);
        }

        return count > groups.Count
            ? count - groups.Count
            : throw new NumericsArgumentException("At least one group needs more than one value.", nameof(groups));
    }
}
