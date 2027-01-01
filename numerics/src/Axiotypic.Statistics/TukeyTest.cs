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
    /// The size of each difference is divided by its standard error and multiplied by √2. The p-value compares the result
    /// with a <see cref="StudentizedRangeDistribution"/>. If the groups have the same size and the population means are
    /// equal, the largest of these values follows that distribution. The p-values and the confidence level are then exact
    /// under the assumptions. For three groups or more of different sizes this is the Tukey-Kramer method.
    /// <see href="https://doi.org/10.1214/aos/1176346392">Hayter (1984)</see> proved that it is conservative: the chance of
    /// any false finding is no more than stated, and the intervals hold all the true differences together with at least the
    /// stated confidence. With two groups of any size the results are those of a t-test with equal variances.
    /// </para>
    /// <para>
    /// If no group has any spread, different means give a p-value of zero, equal means give NaN, and each interval is the
    /// difference alone. The differences between large integers or decimals are kept, as in <see cref="TTest"/>. If a
    /// difference between two means is too large for a <see cref="double"/>, the results of that pair can be NaN. If the
    /// spread within a group is too large, the pooled variance and every standard error, p-value and interval can be NaN,
    /// because all the pairs share it.
    /// </para>
    /// <para>
    /// With three groups or more, each pair takes about a millisecond, or up to about 15 with fewer than four degrees of
    /// freedom. Each pair also reads the values of both groups again, which adds about 10 milliseconds for two groups of a
    /// million values.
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

        // Two groups need only a t distribution. Going through the studentized range would multiply by √2 and divide again,
        // which can overflow or lose digits at the ends of the range of a double.
        var distribution = count > 2 ? new StudentizedRangeDistribution(count, degreesOfFreedom) : null;
        var critical = distribution is null
            ? StudentTInference.GetCentralQuantile(new StudentTDistribution(degreesOfFreedom), level)
            : new Scaled(GetQuantile(distribution, level) / Math.Sqrt(2.0), 0);
        var comparisons = new TukeyComparison[pairs];
        var next = 0;

        for (var i = 0; i < count; i++)
        {
            var x = getValues(groups[i]);
            for (var j = i + 1; j < count; j++)
            {
                var y = getValues(groups[j]);
                var error = deviation * Math.Sqrt((1.0 / x.Length) + (1.0 / y.Length));

                // The spread of the other groups must not decide how many digits this difference keeps.
                var spread = double.Hypot(shares[i].GetStandardDeviation(exponent), shares[j].GetStandardDeviation(exponent));
                var (difference, distance, distanceExponent) = TTest.GetMeanDifference(
                    x, y, 0.0, IsConstant(shares[i]), IsConstant(shares[j]), Math.Min(error, spread), exponent);
                var statistic = Math.Abs(double.ScaleB(distance / error, distanceExponent - exponent));

                comparisons[next++] = new TukeyComparison
                {
                    First = i,
                    Second = j,
                    Difference = difference,
                    StandardError = double.ScaleB(error, exponent),
                    PValue = distribution is null
                        ? StudentTInference.GetPValue(statistic, degreesOfFreedom, AlternativeHypothesis.TwoSided)
                        : GetPValue(distribution, statistic),
                    ConfidenceInterval = error == 0.0 || !double.IsFinite(distance) || critical.Value == 0.0
                        ? StudentTInference.GetCentralInterval(difference, double.ScaleB(error, exponent), critical)
                        : GetInterval((distance, distanceExponent), (critical.Value * error, critical.Exponent + exponent)),
                };
            }
        }

        return new TukeyTestResult(comparisons, level, degreesOfFreedom, double.ScaleB(squares, 2 * exponent));

        // Scaling up keeps a spread that is too small for a double from looking like none.
        static bool IsConstant(SampleVariance variance) => variance.GetStandardDeviation(-1_000) == 0.0;
    }

    private static double GetPValue(StudentizedRangeDistribution distribution, double statistic)
    {
        // Far out the tail is a power of the value, so this gives the same where √2 times the value would overflow.
        return statistic is > 1e300 and < double.PositiveInfinity
            ? distribution.UpperProbability(statistic) * Math.Pow(2.0, -0.5 * distribution.DegreesOfFreedom)
            : distribution.UpperProbability(statistic * Math.Sqrt(2.0));
    }

    private static double GetQuantile(StudentizedRangeDistribution distribution, double level)
    {
        // Subtracting a small level from one would lose digits.
        return level < 0.5 ? distribution.Quantile(level) : distribution.UpperQuantile(1.0 - level);
    }

    /// <summary>
    /// Gets the ends of an interval from its middle and half its width, each divided by a power of two. They get a common
    /// scale first, because half the width can round to zero, or overflow, when the ends do not.
    /// </summary>
    private static (double Lower, double Upper) GetInterval(
        (double Value, int Exponent) middle, (double Value, int Exponent) half)
    {
        var exponent = half.Exponent + Math.ILogB(half.Value);
        if (middle.Value != 0.0)
        {
            exponent = Math.Max(exponent, middle.Exponent + Math.ILogB(middle.Value));
        }

        var center = double.ScaleB(middle.Value, middle.Exponent - exponent);
        var width = double.ScaleB(half.Value, half.Exponent - exponent);
        return (double.ScaleB(center - width, exponent), double.ScaleB(center + width, exponent));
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

            count = checked(count + values.Length);
        }

        foreach (var group in groups)
        {
            foreach (var value in getValues(group))
            {
                if (!T.IsFinite(value))
                {
                    throw new NumericsArgumentException("Every value must be finite.", nameof(groups));
                }
            }
        }

        return count > groups.Count
            ? count - groups.Count
            : throw new NumericsArgumentException("At least one group needs more than one value.", nameof(groups));
    }
}
