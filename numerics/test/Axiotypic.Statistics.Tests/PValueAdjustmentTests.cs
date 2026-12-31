// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class PValueAdjustmentTests
{
    // Each value needs a few multiplications and divisions, and the harmonic sum of up to 100 terms.
    private const double RelativeTolerance = 1e-14;

    private static readonly JsonElement s_document = ReferenceFile.Load("false_discovery.json");

    private static readonly JsonElement s_reference = s_document.GetProperty("cases");

    private static readonly JsonElement s_holm = ReferenceFile.Load("holm.json").GetProperty("cases");

    public static TheoryData<string> References => ReferenceFile.Names(s_reference);

    public static TheoryData<string> HolmReferences => ReferenceFile.Names(s_holm);

    [Fact]
    public void ThreePValuesMatchTheHandCalculation()
    {
        // In order of size, the products are 0.03, 0.045 and 0.04. The second is replaced by the third.
        double[] values = [0.01, 0.04, 0.03];
        AssertClose([0.03, 0.04, 0.04], PValueAdjustment.BenjaminiHochberg(values));

        // The harmonic sum is 1 + 1/2 + 1/3.
        AssertClose([0.03 * 11 / 6, 0.04 * 11 / 6, 0.04 * 11 / 6], PValueAdjustment.BenjaminiYekutieli(values));

        // Holm multiplies 0.01, 0.03 and 0.04 by 3, 2 and 1, and replaces the last product by the one before it.
        AssertClose([0.03, 0.06, 0.06], PValueAdjustment.Holm(values));
        Assert.Equal([0.01, 0.04, 0.03], values);
    }

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        var values = ReferenceFile.Doubles(entry.GetProperty("pValues"));
        AssertClose(
            ReferenceFile.Doubles(entry.GetProperty("benjaminiHochberg")), PValueAdjustment.BenjaminiHochberg(values));
        AssertClose(
            ReferenceFile.Doubles(entry.GetProperty("benjaminiYekutieli")), PValueAdjustment.BenjaminiYekutieli(values));
    }

    [Theory]
    [MemberData(nameof(HolmReferences))]
    public void HolmMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_holm, name);
        var adjusted = PValueAdjustment.Holm(ReferenceFile.Doubles(entry.GetProperty("pValues")));
        var expected = ReferenceFile.Doubles(entry.GetProperty("adjusted"));
        Assert.Equal(expected.Length, adjusted.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], adjusted[i], 1e-12);
        }
    }

    [Fact]
    public void HolmGivesEqualPValuesEqualResultsAndStaysWithinOne()
    {
        var adjusted = PValueAdjustment.Holm([0.4, 0.004, 0.4, 0.004, 1, 0]);
        AssertClose([1, 0.02, 1, 0.02, 1, 0], adjusted);
        Assert.Equal(adjusted[1], adjusted[3]);
    }

    [Fact]
    public void DecisionsMatchTheThresholds()
    {
        // Every ordered list of one to four of these thousandths, which include zeros, ones and repeats.
        int[] thousandths = [0, 5, 10, 20, 30, 50, 400, 1000];
        var rejections = 0;

        for (var count = 1; count <= 4; count++)
        {
            for (var code = 0; code < (int)Math.Pow(thousandths.Length, count); code++)
            {
                var list = Enumerable.Range(0, count)
                    .Select(i => thousandths[(code >> (3 * i)) & 7]).ToArray();
                var values = Array.ConvertAll(list, v => v / 1000.0);
                var independent = PValueAdjustment.BenjaminiHochberg(values);
                var dependent = PValueAdjustment.BenjaminiYekutieli(values);
                var holm = PValueAdjustment.Holm(values);

                foreach (var level in new[] { 10, 50, 200 })
                {
                    // The extra 101st of a thousandth keeps every p-value off its threshold, where rounding would decide.
                    var threshold = (level + (1.0 / 101)) / 1000;
                    var expected = Reject(list, (101 * level) + 1, isDependent: false);
                    Assert.Equal(expected, independent.Select(p => p <= threshold));
                    Assert.Equal(
                        Reject(list, (101 * level) + 1, isDependent: true), dependent.Select(p => p <= threshold));
                    Assert.Equal(RejectInTurn(list, (101 * level) + 1), holm.Select(p => p <= threshold));
                    rejections += expected.Count(r => r);
                }
            }
        }

        Assert.True(rejections > 1000, $"Only {rejections} hypotheses were rejected.");
    }

    [Fact]
    public void APValueExactlyAtItsThresholdIsRejected()
    {
        // For the numbers that these doubles hold, 37 times the p-value is exactly 29 times 0.05.
        double[] values = [.. Enumerable.Repeat(0.03918918918918919, 29), .. Enumerable.Repeat(1.0, 8)];
        Assert.Equal(29, PValueAdjustment.BenjaminiHochberg(values).Count(p => p <= 0.05));
    }

    [Fact]
    public void APValueJustPastItsThresholdIsKept()
    {
        // The exact product with the harmonic sum of 1,000 terms rounds to 0.05000000000000002.
        var values = Enumerable.Repeat(0.00667960652462201, 1000).ToArray();
        Assert.All(PValueAdjustment.BenjaminiYekutieli(values), p => Assert.Equal(0.05000000000000002, p));
    }

    [Fact]
    public void ValuesBesideAThresholdAreRoundedOnce()
    {
        var cutoffs = s_document.GetProperty("cutoffs").EnumerateArray().ToArray();
        Assert.Equal(472, cutoffs.Length);

        foreach (var entry in cutoffs)
        {
            var rank = entry.GetProperty("rank").GetInt32();
            var others = entry.GetProperty("count").GetInt32() - rank;
            double[] values =
            [
                .. Enumerable.Repeat(entry.GetProperty("pValue").GetDouble(), rank), .. Enumerable.Repeat(1.0, others),
            ];
            Assert.Equal(
                entry.GetProperty("benjaminiHochberg").GetDouble(), PValueAdjustment.BenjaminiHochberg(values)[0]);
            Assert.Equal(
                entry.GetProperty("benjaminiYekutieli").GetDouble(), PValueAdjustment.BenjaminiYekutieli(values)[0]);
        }
    }

    [Fact]
    public void TheSmallestPValuesKeepTheirDigits()
    {
        double[] values = [double.Epsilon, 0.0, 1.0, 3e-310];
        Assert.Equal([2 * double.Epsilon, 0.0, 1.0, 4e-310], PValueAdjustment.BenjaminiHochberg(values));

        // The harmonic sum of two terms is 3/2.
        Assert.Equal([3 * double.Epsilon, 1.0], PValueAdjustment.BenjaminiYekutieli([double.Epsilon, 1.0]));
        Assert.Equal([0.0, 0.0], PValueAdjustment.BenjaminiYekutieli([0.0, 0.0]));

        // Holm multiplies zero by 4, the smallest double by 3 and 3e-310 by 2.
        Assert.Equal([3 * double.Epsilon, 0.0, 1.0, 2 * 3e-310], PValueAdjustment.Holm(values));
    }

    [Fact]
    public void HolmRejectsOneHypothesisWhereTheFalseDiscoveryRateRejectsThree()
    {
        // Holm gives 0.03, 0.06 and 0.06. At 0.05 it keeps two hypotheses that Benjamini and Hochberg's method rejects.
        double[] values = [0.01, 0.04, 0.03];
        Assert.Equal([true, false, false], PValueAdjustment.Holm(values).Select(p => p <= 0.05));
        Assert.Equal([true, true, true], PValueAdjustment.BenjaminiHochberg(values).Select(p => p <= 0.05));
        Assert.Equal([false, false, false], PValueAdjustment.BenjaminiYekutieli(values).Select(p => p <= 0.05));

        // Without the step up from the largest p-value, 0.03 would become 0.045.
        Assert.Equal([true, true, true], PValueAdjustment.BenjaminiHochberg(values).Select(p => p <= 0.042));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(double.Epsilon)]
    [InlineData(0.07)]
    [InlineData(1.0)]
    public void ASingleTestNeedsNoAdjustment(double value)
    {
        Assert.Equal([value], PValueAdjustment.BenjaminiHochberg([value]));
        Assert.Equal([value], PValueAdjustment.BenjaminiYekutieli([value]));
        Assert.Equal([value], PValueAdjustment.Holm([value]));
    }

    [Fact]
    public void TheLargestPValueIsUnchangedAndNoneFallsBelowItsInput()
    {
        // Repeated values cannot be told apart, so they must agree.
        var values = Enumerable.Range(1, 1000).Select(i => (i * 389 % 1009 / 5) / 203.0).ToArray();
        var adjusted = PValueAdjustment.BenjaminiHochberg(values);
        Assert.Equal(values.Max(), adjusted.Max());

        foreach (var group in values.Zip(adjusted).GroupBy(pair => pair.First))
        {
            Assert.All(group, pair => Assert.InRange(pair.Second, pair.First, 1.0));
            Assert.Single(group.Select(pair => pair.Second).Distinct());
        }
    }

    [Fact]
    public void ReorderingTheInputReordersTheResult()
    {
        double[] values = [0.2, 0.001, 0.04, 0.04, 0.9, 0.012, 0.0, 1.0];
        var order = Enumerable.Range(0, values.Length).Select(i => i * 3 % values.Length).ToArray();
        var reordered = Array.ConvertAll(order, i => values[i]);

        foreach (var adjust in new Func<double[], double[]>[]
        {
            v => PValueAdjustment.BenjaminiHochberg(v), v => PValueAdjustment.BenjaminiYekutieli(v),
            v => PValueAdjustment.Holm(v),
        })
        {
            var expected = adjust(values);
            Assert.Equal(Array.ConvertAll(order, i => expected[i]), adjust(reordered));
        }
    }

    [Fact]
    public void SeriesAndTensorsGiveTheSameResult()
    {
        double[] values = [0.01, 0.04, 0.03];
        double[] spaced = [0.01, 9, 0.04, 9, 0.03];
        Assert.Equal(PValueAdjustment.BenjaminiHochberg(values), PValueAdjustment.BenjaminiHochberg(Series.Create(values)));
        Assert.Equal(PValueAdjustment.BenjaminiYekutieli(values), PValueAdjustment.BenjaminiYekutieli(Series.Create(values)));
        Assert.Equal(
            PValueAdjustment.BenjaminiHochberg(values),
            PValueAdjustment.BenjaminiHochberg(new ReadOnlyTensorSpan<double>(spaced, [3], [2])));
        Assert.Equal(
            PValueAdjustment.BenjaminiYekutieli(values),
            PValueAdjustment.BenjaminiYekutieli(new ReadOnlyTensorSpan<double>(spaced, [3], [2])));
        Assert.Equal(PValueAdjustment.Holm(values), PValueAdjustment.Holm(Series.Create(values)));
        Assert.Equal(
            PValueAdjustment.Holm(values), PValueAdjustment.Holm(new ReadOnlyTensorSpan<double>(spaced, [3], [2])));
    }

    [Fact]
    public void NoTestsGiveNoAdjustedValues()
    {
        Assert.Empty(PValueAdjustment.BenjaminiHochberg([]));
        Assert.Empty(PValueAdjustment.BenjaminiYekutieli([]));
        Assert.Empty(PValueAdjustment.Holm([]));
        Assert.Empty(PValueAdjustment.BenjaminiHochberg(Series.Create(Array.Empty<double>())));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-double.Epsilon)]
    [InlineData(1.0000000000000002)]
    public void AValueThatIsNotAProbabilityIsRefused(double value)
    {
        double[] values = [0.2, value, 0.1];
        Assert.Throws<NumericsArgumentException>("pValues", () => PValueAdjustment.BenjaminiHochberg(values));
        Assert.Throws<NumericsArgumentException>("pValues", () => PValueAdjustment.BenjaminiYekutieli(values));
        Assert.Throws<NumericsArgumentException>("pValues", () => PValueAdjustment.Holm(values));
    }

    [Fact]
    public void AMissingSeriesIsRefused()
    {
        IReadOnlySeries<double> missing = null!;
        Assert.Throws<ArgumentNullException>("pValues", () => PValueAdjustment.BenjaminiHochberg(missing));
        Assert.Throws<ArgumentNullException>("pValues", () => PValueAdjustment.BenjaminiYekutieli(missing));
        Assert.Throws<ArgumentNullException>("pValues", () => PValueAdjustment.Holm(missing));
    }

    /// <summary>
    /// Finds the largest rank whose p-value is at most rank / count of the rate, or of the rate divided by the harmonic
    /// sum, and rejects every p-value up to it. The rate counts parts of 101,000.
    /// </summary>
    private static bool[] Reject(int[] thousandths, int rate, bool isDependent)
    {
        var count = thousandths.Length;
        var sorted = thousandths.Order().ToArray();

        // The harmonic sum is a whole number of twelfths for up to four tests.
        BigInteger twelfths = isDependent ? Enumerable.Range(1, count).Sum(i => 12 / i) : 12;
        var rank = Enumerable.Range(1, count)
            .LastOrDefault(i => 101 * sorted[i - 1] * count * twelfths <= (BigInteger)i * rate * 12);
        return Array.ConvertAll(thousandths, v => rank > 0 && v <= sorted[rank - 1]);
    }

    /// <summary>
    /// Follows Holm's rule. From the smallest p-value up, it rejects while the p-value is at most the limit divided by
    /// the number of tests left, and stops at the first that is not. The limit counts parts of 101,000.
    /// </summary>
    private static bool[] RejectInTurn(int[] thousandths, int limit)
    {
        var count = thousandths.Length;
        var sorted = thousandths.Order().ToArray();
        var rejected = sorted.TakeWhile((v, i) => 101 * v * (count - i) <= limit).Count();
        return Array.ConvertAll(thousandths, v => rejected > 0 && v <= sorted[rejected - 1]);
    }

    private static void AssertClose(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);

        foreach (var (e, a) in expected.Zip(actual))
        {
            Assert.True(
                Math.Abs(a - e) <= RelativeTolerance * e, FormattableString.Invariant($"Expected {e:R}, got {a:R}."));
        }
    }
}
