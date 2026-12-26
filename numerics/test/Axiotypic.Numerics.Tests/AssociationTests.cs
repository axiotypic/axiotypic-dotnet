// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Numerics;
using Axiotypic.Numerics.Statistics;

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

        // The first two of these longs round to the same double.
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

    [Fact]
    public void DistanceCorrelations_HaveTheBitsOfOneRowAtATime()
    {
        // The lengths leave every number of rows over after the last whole block of four vectors.
        for (var length = 4; length <= 100; length++)
        {
            var random = new Pcg64Dxsm((ulong)length);
            double[] x = [.. Enumerable.Range(0, length).Select(_ => 100.0 * random.NextDouble())];
            double[] y = [.. x.Select(v => Math.Round(v * v / 50.0) + random.NextDouble())];

            Assert.Equal(
                Math.Sqrt(GetSquaredDistanceCorrelation(x, y, isCorrected: false)),
                SpanPrimitives.DistanceCorrelation(x, y));
            Assert.Equal(
                GetSquaredDistanceCorrelation(PullInEnds(x), PullInEnds(y), isCorrected: true),
                SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(x, y));
        }

        static double[] PullInEnds(double[] values)
        {
            double[] sorted = [.. values.Order()];
            return [.. values.Select(v => Math.Clamp(v, sorted[1], sorted[^2]))];
        }
    }

    private static double GetSquaredDistanceCorrelation(double[] x, double[] y, bool isCorrected)
    {
        var (n, products, squaresX, squaresY) = (x.Length, 0.0, 0.0, 0.0);
        var (tableX, tableY) = (GetCenteredDistances(x), GetCenteredDistances(y));

        for (var i = 0; i < n; i++)
        {
            var (rowProducts, rowSquaresX, rowSquaresY) = (0.0, 0.0, 0.0);

            if (!isCorrected)
            {
                var (diagonalX, diagonalY) = (tableX(i, i), tableY(i, i));
                rowProducts = diagonalX * diagonalY / 2.0;
                rowSquaresX = diagonalX * diagonalX / 2.0;
                rowSquaresY = diagonalY * diagonalY / 2.0;
            }

            for (var j = i + 1; j < n; j++)
            {
                var (distanceX, distanceY) = (tableX(i, j), tableY(i, j));
                rowProducts += distanceX * distanceY;
                rowSquaresX += distanceX * distanceX;
                rowSquaresY += distanceY * distanceY;
            }

            products += rowProducts;
            squaresX += rowSquaresX;
            squaresY += rowSquaresY;
        }

        return products / Math.Sqrt(squaresX * squaresY);

        Func<int, int, double> GetCenteredDistances(double[] sample)
        {
            var center = new SampleCenter<double, double>(sample);
            var values = Array.ConvertAll(sample, center.GetValue);
            double[] sums =
            [
                .. values.Select((value, i) =>
                    values[..i].Aggregate(0.0, (sum, other) => sum + Math.Abs(value - other))
                    + values[(i + 1)..].Aggregate(0.0, (sum, other) => sum + Math.Abs(value - other))),
            ];
            double rowDivisor = isCorrected ? n - 2 : n;
            double tableDivisor = isCorrected ? n - 1 : n;
            var half = sums.Aggregate(0.0, (total, sum) => total + sum) / rowDivisor / tableDivisor / 2.0;
            var offsets = Array.ConvertAll(sums, sum => (sum / rowDivisor) - half);
            return (i, j) => Math.Abs(values[i] - values[j]) - (offsets[i] + offsets[j]);
        }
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
        AssertNaNIsMissing<Decimal32>();
        AssertNaNIsMissing<Decimal64>();
        AssertNaNIsMissing<Decimal128>();

        void AssertNaNIsMissing<T>()
            where T : struct, IFloatingPointIeee754<T>
        {
            Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio([T.One, T.One, T.NaN, T.Zero], values));
            Assert.Equal(Math.Sqrt(0.8), SpanPrimitives.CorrelationRatio([T.One, T.One, T.Zero, T.Zero], values), Tolerance);
        }
    }

    [Fact]
    public void CorrelationRatio_OfLabelsThatShareAHash_TakesLinearTime()
    {
        // The default hash of a long is its high half XOR its low half.
        var labels = new long[200_000];
        var values = new double[labels.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = ((long)i << 32) | (uint)i;
            values[i] = i;
        }

        Assert.Single(labels.Select(label => label.GetHashCode()).Distinct());

        // Comparing each label with all those before it takes a minute, and a hash with a key takes milliseconds.
        var start = TimeProvider.System.GetTimestamp();
        Assert.Equal(1.0, SpanPrimitives.CorrelationRatio(labels, values));
        Assert.InRange(TimeProvider.System.GetElapsedTime(start), TimeSpan.Zero, TimeSpan.FromSeconds(10));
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

    [Fact]
    public void CorrelationRatio_AsksASetThatHidesItsRules()
    {
        // The view does not say that it ignores case. Both groups then have a mean of 1.5.
        var hidden = new ReadOnlySet<string>(new HashSet<string>(["a", "b"], StringComparer.OrdinalIgnoreCase));
        string[] labels = ["a", "A", "b", "B"];
        var groups = ReadOnlySeries.Create(labels, categories: ReadOnlyCategorySet.Create(hidden));

        Assert.Equal([2, 2], groups.CategoryCounts());
        Assert.Equal(0.0, groups.CorrelationRatio(Series.Create([1.0, 2.0, 2.0, 1.0])));
        Assert.Equal(Math.Sqrt(0.8), groups.CorrelationRatio(Series.Create([1.0, 2.0, 3.0, 4.0])), Tolerance);
    }

    [Fact]
    public void CorrelationRatio_AsksASetThatHidesItsRules_AboutLabelsThatAreEqualByDefault()
    {
        // Both labels are the same instant, but the set compares by the hour, which is 12 for one and 13 for the other.
        var noon = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var later = noon.ToOffset(TimeSpan.FromHours(1));
        var byHour = EqualityComparer<DateTimeOffset>.Create((x, y) => x.Hour == y.Hour, time => time.Hour);
        var source = new ReadOnlySet<DateTimeOffset>(
            new HashSet<DateTimeOffset>([noon, noon.AddHours(1)], byHour));
        var groups = new ReadOnlySeries<DateTimeOffset>(
            [noon, later, noon, later], categories: ReadOnlyCategorySet.Create(source));

        Assert.Equal(noon, later);
        Assert.Equal(1.0, groups.CorrelationRatio(Series.Create([1.0, 2.0, 1.0, 2.0])));
    }

    [Fact]
    public void CorrelationRatio_OfACategoricalSeries_AcceptsAnOrderAndUnusedCategories()
    {
        var values = Series.Create([1.0, 2.0, 3.0, 4.0]);
        string[] labels = ["low", "low", "high", "high"];
        CategorySet<string>[] sets =
        [
            CategorySet.CreateOrdered("lowest", "low", "middle", "high"),
            CategorySet.Create(["high", "middle", "low", "lowest"]),
        ];

        foreach (var set in sets)
        {
            var groups = Series.Create(labels, categories: set);
            Assert.Equal(Math.Sqrt(0.8), groups.CorrelationRatio(values), Tolerance);
            _ = Assert.Throws<NumericsArgumentException>(() => groups.CorrelationRatio(Series.Create([1.0, 2.0])));

            // The set can change after the series has checked its labels.
            Assert.True(set.Remove("high"));
            _ = Assert.Throws<NumericsArgumentException>(() => groups.CorrelationRatio(values));
        }
    }

    [Fact]
    public void CorrelationRatio_OfAMissingLabelThatTheSetLists_IsMissing()
    {
        double[] labels = [1, 1, double.NaN, 2];
        var groups = Series.Create(labels, categories: CategorySet.Create([1, 2, double.NaN]));

        Assert.Equal(double.NaN, groups.CorrelationRatio(Series.Create([1.0, 2.0, 3.0, 4.0])));

        var text = Series.Create(["a", null!, "b", "b"], categories: CategorySet.Create<string>(["a", "b", null!]));
        Assert.Equal([1, 2, 1], text.CategoryCounts());
        Assert.Equal(double.NaN, text.CorrelationRatio(Series.Create([1.0, 2.0, 3.0, 4.0])));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CorrelationRatio_OfALabelOutsideTheSet_ThrowsWhereverAMissingLabelIs(bool ordered)
    {
        var values = Series.Create([1.0, 2.0, 3.0, 4.0]);

        foreach (var labels in new double[][] { [double.NaN, 5, 1, 2], [5, 1, double.NaN, 2] })
        {
            CategorySet<double> set = new([1, 2, 5], ordered);
            var groups = Series.Create(labels, categories: set);
            Assert.Equal(double.NaN, groups.CorrelationRatio(values));

            // The set can change after the series has checked its labels.
            Assert.True(set.Remove(5));
            _ = Assert.Throws<NumericsArgumentException>(() => groups.CategoryCounts());
            _ = Assert.Throws<NumericsArgumentException>(() => groups.CorrelationRatio(values));
        }
    }

    [Fact]
    public void CorrelationRatio_OfASeriesWithCategoriesOfAnotherType_NamesTheGroups()
    {
        var groups = new SeriesWithOtherCategories();
        var values = Series.Create([1.0, 2.0]);

        Assert.Equal(
            "groups", Assert.Throws<NumericsArgumentException>(() => groups.CorrelationRatio(values)).ParamName);
        Assert.Equal("series", Assert.Throws<NumericsArgumentException>(() => groups.CategoryCounts()).ParamName);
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
    public void DifferencesTooSmallForADouble_GiveNaNWhereDistanceMatters()
    {
        int[] x = [0, 1, 2, 3];
        var y = Array.ConvertAll(x, i => Decimal128.ScaleB(1, -300) + Decimal128.ScaleB(i, -330));

        Assert.Equal(1.0, SpanPrimitives.KendallCorrelation<int, Decimal128, double>(x, y));
        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation<int, Decimal128, double>(x, y));
        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<int, Decimal128, double>(x, y));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio<int, Decimal128, double>(x, y));
    }

    [Fact]
    public void IntegersBeyondTheRangeOfADouble_DependOnTheirDistances()
    {
        int[] y = [0, 1, 2, 3];
        var inside = CreateFrom(BigInteger.One << 1000);
        var outside = CreateFrom(BigInteger.One << 1100);

        Assert.Equal(1.0, SpanPrimitives.DistanceCorrelation<BigInteger, int, double>(inside, y), Tolerance);
        Assert.Equal(
            1.0, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<BigInteger, int, double>(inside, y), Tolerance);
        Assert.Equal(1.0, SpanPrimitives.CorrelationRatio<int, BigInteger, double>(y, inside));

        Assert.Equal(1.0, SpanPrimitives.KendallCorrelation<BigInteger, int, double>(outside, y));
        Assert.Equal(1.0, SpanPrimitives.DistanceCorrelation<BigInteger, int, double>(outside, y), Tolerance);
        Assert.Equal(
            1.0,
            SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<BigInteger, int, double>(outside, y),
            Tolerance);
        Assert.Equal(1.0, SpanPrimitives.CorrelationRatio<int, BigInteger, double>(y, outside));

        // This is not only for a perfect result.
        int[] mixed = [0, 1, 0, 1];
        Assert.Equal(
            SpanPrimitives.DistanceCorrelation<int, int, double>(y, mixed),
            SpanPrimitives.DistanceCorrelation<BigInteger, int, double>(outside, mixed),
            Tolerance);
        Assert.Equal(
            SpanPrimitives.CorrelationRatio<int, int, double>(mixed, y),
            SpanPrimitives.CorrelationRatio<int, BigInteger, double>(mixed, outside),
            Tolerance);

        // One value is now too far from the rest. The bias-corrected form does not use how far away the ends are.
        inside[3] = outside[3];
        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation<BigInteger, int, double>(inside, y));
        Assert.Equal(
            1.0, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<BigInteger, int, double>(inside, y), Tolerance);

        static BigInteger[] CreateFrom(BigInteger start)
        {
            return [start, start + 1, start + 2, start + 3];
        }
    }

    [Fact]
    public void DoublesFurtherApartThanADoubleCanHold_KeepTheirResult()
    {
        // The odd numbers from -9 to 9, so large that even the second and the ninth are too far apart.
        var x = Enumerable.Range(0, 10).Select(i => Math.ScaleB(((2 * i) - 9) * 3, 1019)).ToArray();
        double[] y = [1, 4, 2, 8, 5, 7, 3, 6, 9, 0];
        int[] groups = [0, 0, 1, 1, 2, 2, 0, 1, 2, 0];
        Assert.Equal(double.PositiveInfinity, x[8] - x[1]);

        // The first two agree with the Python package dcor. The last is the root of 70/3 over 330.
        Assert.Equal(0.47279989982959568, SpanPrimitives.DistanceCorrelation(x, y), Tolerance);
        Assert.Equal(-5.0 / 44.0, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(x, y), Tolerance);
        Assert.Equal(
            Math.Sqrt(7.0 / 99.0), SpanPrimitives.CorrelationRatio<int, double, double>(groups, x), Tolerance);

        // One of these does not fit in a double.
        Decimal128[] wider = [.. x.Select(v => (Decimal128)v)];
        wider[0] = Decimal128.ScaleB(-1, 309);
        wider[1] = Decimal128.ScaleB(-1, 309);
        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation<Decimal128, double, double>(wider, y));
        Assert.Equal(
            double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation<Decimal128, double, double>(wider, y));
        Assert.Equal(double.NaN, SpanPrimitives.CorrelationRatio<int, Decimal128, double>(groups, wider));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void DistanceCorrelations_OfManyPairs_StopAtAValueThatIsNotFinite(double value)
    {
        // Comparing every two of these pairs takes minutes. Reading them once takes milliseconds.
        var other = Enumerable.Range(0, 300_000).Select(i => (double)i).ToArray();
        double[] values = [value, .. other[1..]];
        var watch = Stopwatch.StartNew();

        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation(values, other));
        Assert.Equal(double.NaN, SpanPrimitives.DistanceCorrelation(other, values));
        Assert.Equal(double.NaN, SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation(values, other));
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(20));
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

    [Fact]
    public void PermutationTests_OfARoundedMeasure_CountEveryTie()
    {
        // Counted in whole numbers, 432 of the 720 orders of y reach the first statistic. The second is exactly zero, so
        // all 720 do. Without the rounding the p-values are 0.2111 and 0.6889. The square root magnifies a rounding error
        // near zero, so the distance correlation is squared first.
        Assert.Equal(
            0.6,
            GetPValue(SpanPrimitives.BiasCorrectedSquaredDistanceCorrelation, [0, 1, 0, 1, 0, 3], [3, 4, 2, 0, 4, 1]),
            Tolerance);
        Assert.Equal(
            1.0,
            GetPValue(
                (a, b) => Math.Pow(SpanPrimitives.DistanceCorrelation(a, b), 2),
                [0, 0, 0, 1, 1, 1],
                [0, 1, 2, 0, 1, 2]),
            Tolerance);

        // The outlier brings the results close together. Only the 2 of the 20 ways to share out y that keep the zeros
        // together reach the statistic.
        double[] x = [0, 0, 0, 1, 1, 1];
        double[] y = [0, 0, 0, 1, 1, 1e9];
        Assert.Equal(0.1, GetPValue((a, b) => Math.Pow(SpanPrimitives.DistanceCorrelation(a, b), 2), x, y), Tolerance);
        Assert.Equal(0.1, GetPValue((a, b) => Math.Pow(SpanPrimitives.CorrelationRatio(a, b), 2), x, y), Tolerance);

        static double GetPValue(Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double> statistic, double[] x, double[] y)
        {
            var result = PermutationTest.Pairings(
                x,
                y,
                (a, b) => Math.Round(statistic(a, b), 13),
                iterations: 720,
                rng: new Philox(1),
                alternative: AlternativeHypothesis.Greater);
            Assert.True(result.IsExact);
            return result.PValue;
        }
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
    /// <summary>A series from outside the library whose categories are of another type than its labels.</summary>
    private sealed class SeriesWithOtherCategories : IReadOnlySeries<string>
    {
        private readonly string[] _labels = ["a", "b"];

        public string? Name => null;

        public int Length => _labels.Length;

        public int Count => _labels.Length;

        public bool IsCategorical => true;

        public bool IsNumeric => false;

        public SeriesDataType DataType => SeriesDataType.String;

        public bool IsEmpty => false;

        public bool IsNullable => true;

        public Type ItemType => typeof(string);

        public IReadOnlyCategorySet Categories => ReadOnlyCategorySet.Create([1, 2]);

        public bool HasValueLabels => false;

        public IReadOnlyValueLabelCollection<string> ValueLabels => throw new NotSupportedException();

        IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => throw new NotSupportedException();

        public string this[int index] => _labels[index];

        public ReadOnlySpan<string> AsReadOnlySpan() => _labels;

        public SeriesValue GetValue(int index) => throw new NotSupportedException();

        public IReadOnlySeries<string> Slice(int start, int length) => throw new NotSupportedException();

        public bool Equals(IReadOnlySeries<string>? other) => ReferenceEquals(this, other);

        public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)_labels).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
