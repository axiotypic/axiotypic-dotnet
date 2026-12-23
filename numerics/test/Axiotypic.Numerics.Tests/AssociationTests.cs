// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Checks Kendall's correlation, the distance correlations and the correlation ratio on small examples.</summary>
public sealed class AssociationTests
{
    private const double Tolerance = 1e-15;

    // -------- Kendall --------

    [Fact]
    public void KendallCorrelation_CountsThePairsThatAgree()
    {
        // Five of the six comparisons agree and the sixth has equal x, so this is 5 over the root of 5 times 6.
        double[] x = [1, 2, 2, 3];
        double[] y = [1, 3, 2, 4];

        Assert.Equal(5.0 / Math.Sqrt(30.0), SpanPrimitives.KendallCorrelation(x, y), Tolerance);
        Assert.Equal(5.0 / Math.Sqrt(30.0), Series.Create(x).KendallCorrelation(Series.Create(y)), Tolerance);
    }

    [Fact]
    public void KendallCorrelation_OfTwoPairs_IsTheirDirection()
    {
        Assert.Equal(1.0, SpanPrimitives.KendallCorrelation<double>([1, 2], [5, 9]));
        Assert.Equal(-1.0, SpanPrimitives.KendallCorrelation<double>([1, 2], [9, 5]));
    }

    [Fact]
    public void KendallCorrelation_UsesOnlyTheOrder()
    {
        double[] y = [2, 1, 3, 4];

        Assert.Equal(
            SpanPrimitives.KendallCorrelation<double>([1, 2, 3, 4], y),
            SpanPrimitives.KendallCorrelation<double>([double.NegativeInfinity, -1e300, 5, double.PositiveInfinity], y));

        // These longs round to the same double.
        long[] close = [(1L << 53) + 1, 1L << 53, (1L << 53) + 2];
        int[] order = [2, 1, 3];
        Assert.Equal(1.0, SpanPrimitives.KendallCorrelation<long, int, double>(close, order));
    }

    [Fact]
    public void KendallCorrelation_OfManyPairs_CountsPastTheRangeOfAnInt()
    {
        // 100,000 pairs have 4,999,950,000 comparisons. Moving the first value to the end turns 99,999 around.
        const int Count = 100_000;
        var x = Enumerable.Range(0, Count).ToArray();
        int[] y = [Count, .. x[1..]];
        const double Comparisons = Count * (Count - 1.0) / 2.0;

        Assert.Equal(-1.0, SpanPrimitives.KendallCorrelation<int, int, double>(x, [.. x.Reverse()]));
        Assert.Equal(
            1.0 - (2.0 * (Count - 1) / Comparisons),
            SpanPrimitives.KendallCorrelation<int, int, double>(x, y),
            Tolerance);
    }

    // -------- Distance correlation --------

    [Fact]
    public void DistanceCorrelation_FindsACurveThatTheOthersMiss()
    {
        double[] x = [-1, 0, 1];
        double[] y = [1, 0, 1];

        Assert.Equal(0.0, SpanPrimitives.PearsonCorrelation(x, y), Tolerance);
        Assert.Equal(0.0, SpanPrimitives.SpearmanCorrelation(x, y), Tolerance);
        Assert.Equal(0.0, SpanPrimitives.KendallCorrelation(x, y), Tolerance);
        Assert.Equal(Math.Pow(10.0, -0.25), SpanPrimitives.DistanceCorrelation(x, y), Tolerance);
        Assert.Equal(Math.Pow(10.0, -0.25), Series.Create(x).DistanceCorrelation(Series.Create(y)), Tolerance);
    }

    [Fact]
    public void DistanceCorrelation_OfEveryCombinationOnce_IsZero()
    {
        // Rounding can carry the square below zero, and its root must not then be NaN.
        double[] x = [0.1, 0.1, 0.1, 0.7, 0.7, 0.7, 1.9, 1.9, 1.9];
        double[] y = [0.3, 0.4, 1.1, 0.3, 0.4, 1.1, 0.3, 0.4, 1.1];

        Assert.InRange(SpanPrimitives.DistanceCorrelation(x, y), 0.0, 1e-7);
    }

    [Fact]
    public void BiasCorrectedSquaredDistanceCorrelation_IgnoresHowFarAwayTheEndsAre()
    {
        double[] near = [0, 1, 2, 4, 5, 6];
        double[] far = [-1e15, 1, 2, 4, 5, 1e18];
        double[] y = [3, 1, 4, 1, 5, 9];
        var expected = SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(near, y);

        Assert.Equal(expected, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(far, y));
        Assert.Equal(
            expected, Series.Create(far).BiasCorrectedSquaredDistanceCorrelation(Series.Create(y)));

        // An infinite end is still an error in the data.
        far[5] = double.PositiveInfinity;
        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(far, y));
    }

    [Theory]
    [InlineData(new double[] { 2, 2, 2, 2, 2 })]
    [InlineData(new double[] { 2, 9, 2, 2, 2 })]
    [InlineData(new double[] { 2, 2, -9, 2, 2 })]
    [InlineData(new double[] { 9, 2, 2, 2, -9 })]
    public void BiasCorrectedSquaredDistanceCorrelation_NeedsSpreadBetweenTheEnds(double[] x)
    {
        double[] y = [1, 2, 3, 4, 5];

        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(x, y));
        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(y, x));
    }

    // -------- Correlation ratio --------

    [Fact]
    public void CorrelationRatio_ComparesTheGroupMeans()
    {
        // The means are 1.5 and 3.5. Four fifths of the variation is between them.
        string[] groups = ["a", "a", "b", "b"];
        double[] values = [1, 2, 3, 4];

        Assert.Equal(Math.Sqrt(0.8), SpanPrimitives.CorrelationRatio(groups, values), Tolerance);
        Assert.Equal(Math.Sqrt(0.8), Series.Create(groups).CorrelationRatio(Series.Create(values)), Tolerance);
        Assert.Equal(Math.Sqrt(0.8), SpanPrimitives.CorrelationRatio<string, int, double>(groups, [1, 2, 3, 4]), Tolerance);
    }

    [Fact]
    public void CorrelationRatio_RunsFromZeroToOne()
    {
        double[] values = [0.1, 0.7, 0.3, 1.9];

        Assert.Equal(0.0, SpanPrimitives.CorrelationRatio([1, 1, 1, 1], values));
        Assert.Equal(1.0, SpanPrimitives.CorrelationRatio([1, 2, 3, 4], values));
        Assert.Equal(1.0, SpanPrimitives.CorrelationRatio([1, 2, 1, 2], [0.1, 0.7, 0.1, 0.7]));

        // Both groups have a mean of two.
        Assert.Equal(0.0, SpanPrimitives.CorrelationRatio([1, 2, 1, 2], [1.0, 0.0, 3.0, 4.0]));
    }

    [Fact]
    public void CorrelationRatio_OfAMissingLabel_IsMissing()
    {
        double[] values = [1, 2, 3, 4];
        NaInt<int>[] numbers = [1, 1, NaInt<int>.Na, 2];
        string[] text = ["a", "a", null!, "b"];

        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio(numbers, values));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio(text, values));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio([1.0, 1.0, double.NaN, 2.0], values));
    }

    [Fact]
    public void CorrelationRatio_OfACategoricalSeries_UsesTheRulesOfItsCategories()
    {
        double[] values = [1, 2, 3, 4];
        string[] labels = ["a", "A", "b", "B"];
        var numbers = Series.Create(values);

        ISet<string>[] sets =
        [
            new HashSet<string>(["a", "b"], StringComparer.OrdinalIgnoreCase),
            new SortedSet<string>(["a", "b"], StringComparer.OrdinalIgnoreCase),
        ];

        Assert.Equal(1.0, Series.Create(labels).CorrelationRatio(numbers));

        foreach (var set in sets)
        {
            var groups = Series.Create(labels, categories: CategorySet.Create(set));
            Assert.Equal(Math.Sqrt(0.8), groups.CorrelationRatio(numbers), Tolerance);
        }
    }

    // -------- All of them --------

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.0)]
    [InlineData(1e300)]
    public void ConstantValues_GiveNaN(double value)
    {
        // The mean of ten 0.1s is not 0.1, which must not read as spread.
        var constant = Enumerable.Repeat(value, 10).ToArray();
        double[] other = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        Assert.All(MeasureAll(constant, other), v => Assert.Equal(double.NaN, v));
        Assert.All(MeasureAll(other, constant), v => Assert.Equal(double.NaN, v));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio(other, constant));
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnInfiniteValue_GivesNaNWhereDistanceMatters(double value)
    {
        double[] infinite = [1, 2, value, 4, 7];
        double[] other = [3, 1, 4, 1, 5];

        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation(infinite, other));
        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation(other, infinite));
        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(infinite, other));
        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(other, infinite));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio([1, 1, 2, 2, 2], infinite));
    }

    [Fact]
    public void AMissingInteger_GivesNaN()
    {
        NaInt<int>[] values = [1, 2, NaInt<int>.Na, 4];
        int[] other = [4, 1, 3, 2];

        Assert.Equal(double.NaN, SpanPrimitives.KendallCorrelation<NaInt<int>, int, double>(values, other));
        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation<int, NaInt<int>, double>(other, values));
        Assert.Equal(
            double.NaN,
            SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<NaInt<int>, int, double>(values, other));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio<int, NaInt<int>, double>(other, values));
    }

    [Fact]
    public void OtherNumberTypes_GiveTheResultForDoubles()
    {
        double[] x = [3, 1, 4, 1, 5, 9, 2, 6];
        double[] y = [2, 7, 1, 8, 2, 8, 1, 8];
        var expected = MeasureAll(x, y);
        var ratio = SpanPrimitives.CorrelationRatio(x, y);

        AssertRounded<Half>();
        AssertRounded<BFloat16>();
        AssertRounded<float>();

        Assert.Equal(expected[1], SpanPrimitives.DistanceCorrelation<decimal, byte, double>(
            Array.ConvertAll(x, v => (decimal)v), Array.ConvertAll(y, v => (byte)v)));

        void AssertRounded<T>()
            where T : struct, IFloatingPointIeee754<T>
        {
            var a = Array.ConvertAll(x, T.CreateChecked);
            var b = Array.ConvertAll(y, T.CreateChecked);

            Assert.Equal(Array.ConvertAll(expected, T.CreateChecked), MeasureAll(a, b));
            Assert.Equal(T.CreateChecked(ratio), SpanPrimitives.CorrelationRatio(a, b));
        }
    }

    [Fact]
    public void LargeIntegersCloseTogether_KeepTheirDifferences()
    {
        long[] large = [long.MaxValue - 5, long.MaxValue - 3, long.MaxValue - 4, long.MaxValue, long.MaxValue - 1];
        long[] small = [0, 2, 1, 5, 4];
        int[] y = [3, 1, 4, 1, 5];
        int[] groups = [1, 1, 2, 2, 2];

        Assert.Equal(
            SpanPrimitives.DistanceCorrelation<long, int, double>(small, y),
            SpanPrimitives.DistanceCorrelation<long, int, double>(large, y),
            Tolerance);
        Assert.Equal(
            SpanPrimitives.CorrelationRatio<int, long, double>(groups, small),
            SpanPrimitives.CorrelationRatio<int, long, double>(groups, large),
            Tolerance);

        // One value far away does not cost the others their digits.
        large[0] = small[0] = -1;
        Assert.Equal(
            SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<long, int, double>(small, y),
            SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<long, int, double>(large, y),
            Tolerance);
    }

    [Fact]
    public void ShortOrUnequalSamples_AreRejected()
    {
        AssertRejected([1.0], [2.0]);
        AssertRejected([1.0, 2.0, 3.0, 4.0], [1.0, 2.0, 3.0, 4.0, 5.0]);
        _ = Assert.Throws<NumericsArgumentException>(
            () => SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<double>([1, 2, 3], [1, 2, 3]));

        IReadOnlySeries<double> missing = null!;
        var series = Series.Create([1.0, 2.0]);
        _ = Assert.Throws<ArgumentNullException>(() => missing.KendallCorrelation(series));
        _ = Assert.Throws<ArgumentNullException>(() => series.DistanceCorrelation(missing));
        _ = Assert.Throws<ArgumentNullException>(() => missing.BiasCorrectedSquaredDistanceCorrelation(series));
        _ = Assert.Throws<ArgumentNullException>(() => series.CorrelationRatio(missing));
        _ = Assert.Throws<ArgumentNullException>(() => missing.CorrelationRatio(series));

        static void AssertRejected(double[] x, double[] y)
        {
            _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.KendallCorrelation(x, y));
            _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.DistanceCorrelation(x, y));
            _ = Assert.Throws<NumericsArgumentException>(
                () => SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(x, y));
            _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.CorrelationRatio(x, y));
        }
    }

    [Fact]
    public void PermutationTests_AcceptTheMeasuresOfPairs()
    {
        double[] x = [1, 2, 3, 4, 5, 6];
        double[] y = [1, 2, 3, 4, 5, 6];

        // Of the 720 orders, one agrees fully with x, and one is its reverse, which has the same distances.
        var kendall = PermutationTest.Pairings(
            x, y, SpanPrimitives.KendallCorrelation, 720, new Philox(1), AlternativeHypothesis.Greater);
        var distance = PermutationTest.Pairings(
            x, y, SpanPrimitives.DistanceCorrelation, 720, new Philox(1), AlternativeHypothesis.Greater);

        Assert.True(kendall.IsExact);
        Assert.Equal(1.0 / 720.0, kendall.PValue, Tolerance);
        Assert.Equal(2.0 / 720.0, distance.PValue, Tolerance);
    }

    private static T[] MeasureAll<T>(T[] x, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return
        [
            SpanPrimitives.KendallCorrelation(x, y),
            SpanPrimitives.DistanceCorrelation(x, y),
            SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(x, y),
        ];
    }
}
