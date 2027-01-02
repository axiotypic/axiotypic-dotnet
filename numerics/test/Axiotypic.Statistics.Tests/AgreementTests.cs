// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Checks Lin's concordance correlation and the intraclass correlations on small examples.</summary>
public sealed class AgreementTests
{
    // The sums are exact, so the only errors are those of the last division here and there.
    private const double Tolerance = 4e-16;

    // The example of Shrout and Fleiss (1979), https://doi.org/10.1037/0033-2909.86.2.420: four judges and six targets.
    private static readonly double[] s_published =
    [
        9, 2, 5, 8,
        6, 1, 3, 2,
        8, 4, 6, 8,
        7, 1, 2, 6,
        10, 5, 6, 9,
        6, 2, 4, 7,
    ];

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    public static TheoryData<IntraclassCorrelationForm> Forms => [.. Enum.GetValues<IntraclassCorrelationForm>()];

    // -------- Lin's concordance correlation --------

    [Fact]
    public void Concordance_CountsADistanceThatPearsonIgnores()
    {
        // The covariance and both variances are 2/3 and the means are 1 apart, so this is 4/3 over 7/3.
        double[] x = [1, 2, 3];
        double[] y = [2, 3, 4];

        Assert.Equal(1.0, Stats.PearsonCorrelation(x, y), Tolerance);
        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation(x, y));
        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation(y, x));
        Assert.Equal(4.0 / 7.0, Series.Create(x).ConcordanceCorrelation(Series.Create(y)));
        Assert.Equal(
            (float)(4.0 / 7.0), Stats.ConcordanceCorrelation<int, decimal, float>([1, 2, 3], [2, 3, 4]));
    }

    [Fact]
    public void Concordance_ReadsStridedTensors()
    {
        double[] pairs = [1, 2, 2, 3, 3, 4];
        var x = new ReadOnlyTensorSpan<double>(pairs, [3], [2]);
        var y = new ReadOnlyTensorSpan<double>(pairs.AsSpan(1), [3], [2]);

        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation(x, y));
        Assert.Equal((Half)(4.0 / 7.0), Stats.ConcordanceCorrelation<double, double, Half>(x, y));
    }

    [Fact]
    public void Concordance_IsOneOnlyForEqualPairs()
    {
        double[] x = [0.1, 0.7, 0.3, 1.9];

        Assert.Equal(1.0, Stats.ConcordanceCorrelation<double>(x, [.. x]));
        Assert.Equal(-1.0, Stats.ConcordanceCorrelation<double>([-1, 0, 1], [1, 0, -1]));
        Assert.InRange(Stats.ConcordanceCorrelation<double>(x, [0.1, 0.7, 0.3, 1.8]), 0.99, 0.999);
    }

    [Fact]
    public void Concordance_OfConstants_IsZeroUnlessNothingVaries()
    {
        Assert.Equal(0.0, Stats.ConcordanceCorrelation<double>([5, 5, 5], [1, 2, 3]));
        Assert.Equal(0.0, Stats.ConcordanceCorrelation<double>([5, 5, 5], [6, 6, 6]));
        Assert.Equal(double.NaN, Stats.ConcordanceCorrelation<double>([0.1, 0.1, 0.1], [0.1, 0.1, 0.1]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Concordance_OfAMissingOrInfiniteValue_IsNaN(double value)
    {
        double[] x = [1, value, 3];
        double[] y = [2, 3, 4];

        Assert.Equal(double.NaN, Stats.ConcordanceCorrelation(x, y));
        Assert.Equal(double.NaN, Stats.ConcordanceCorrelation(y, x));
        Assert.Equal(double.NaN, Stats.ConcordanceCorrelation(x, x));
        Assert.Equal(
            double.NaN,
            Stats.ConcordanceCorrelation<NaInt<int>, double, double>([1, NaInt<int>.Na, 3], y));
    }

    [Fact]
    public void Concordance_KeepsTheDigitsOfLargeNumbers()
    {
        // The nearest doubles of these are 128 or 256 apart.
        const long Origin = 1L << 60;
        long[] x = [Origin + 1, Origin + 2, Origin + 3];
        long[] y = [Origin + 2, Origin + 3, Origin + 4];
        ulong[] other = [.. y.Select(v => (ulong)v)];

        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation<long, long, double>(x, y));
        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation<long, ulong, double>(x, other));

        var huge = BigInteger.One << 2000;
        BigInteger[] hugeX = [huge + 1, huge + 2, huge + 3];
        BigInteger[] hugeY = [huge + 2, huge + 3, huge + 4];
        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation<BigInteger, BigInteger, double>(hugeX, hugeY));

        // A caller's own number may convert to nothing but a double, which cannot tell these apart.
        var own = Array.ConvertAll(x, v => new OneWayNumber<long, double>(v));
        var ownNext = Array.ConvertAll(y, v => new OneWayNumber<long, double>(v));
        Assert.Equal(
            4.0 / 7.0,
            Stats.ConcordanceCorrelation<
                OneWayNumber<long, double>, OneWayNumber<long, double>, double>(own, ownNext));
    }

    [Theory]
    [InlineData(1e-320)]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    [InlineData(4e307)]
    public void Concordance_IsTheSameInAnyUnit(double unit)
    {
        double[] x = [1 * unit, 2 * unit, 3 * unit];
        double[] y = [2 * unit, 3 * unit, 4 * unit];

        // A number near 1e-320 has only three or four digits, but these are whole multiples of the unit.
        Assert.Equal(4.0 / 7.0, Stats.ConcordanceCorrelation(x, y), 1e-3 * (unit < 1e-300 ? 1 : 1e-12));
    }

    [Fact]
    public void Concordance_OfDoublesFurtherApartThanADoubleCanHold_IsExact()
    {
        // In units of 2¹⁰²², the covariance is 3, both variances are 5, and both means are zero.
        double[] x = [.. new[] { -3.0, -1.0, 1.0, 3.0 }.Select(v => Math.ScaleB(v, 1022))];
        double[] y = [x[1], x[0], x[3], x[2]];
        Assert.Equal(double.PositiveInfinity, x[3] - x[0]);
        Assert.Equal(0.6, Stats.ConcordanceCorrelation(x, y));

        // One of these does not fit in a double.
        Decimal128[] wider = [Decimal128.ScaleB(-1, 309), .. x[1..].Select(v => (Decimal128)v)];
        Assert.Equal(double.NaN, Stats.ConcordanceCorrelation<Decimal128, double, double>(wider, y));
    }

    [Fact]
    public void Concordance_MatchesTheExactAnswer()
    {
        var random = new Philox(1989);

        for (var i = 0; i < 400; i++)
        {
            var (count, digits, offset) = (random.NextInt32(2, 9), random.NextInt32(0, 4), random.NextInt32(3) * 1e6);
            var x = Sample(random, count, digits, 0.0);
            var y = random.NextInt32(4) == 0 ? [.. x] : Sample(random, count, digits, offset);
            var expected = ExactAssociation.ConcordanceCorrelation(Exact(x), Exact(y));

            Assert.Equal(expected?.ToDouble() ?? double.NaN, Stats.ConcordanceCorrelation(x, y), Tolerance);

            // The same values as decimals, against the exact answer for those.
            decimal[] tenthsX = [.. x.Select(v => (decimal)v)];
            decimal[] tenthsY = [.. y.Select(v => (decimal)v)];
            expected = ExactAssociation.ConcordanceCorrelation(Exact(tenthsX), Exact(tenthsY));

            Assert.Equal(
                expected?.ToDouble() ?? double.NaN,
                Stats.ConcordanceCorrelation<decimal, decimal, double>(tenthsX, tenthsY),
                2 * Tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Agreement_OfDifficultNumbers_MatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < 25; seed++)
        {
            var values = GeneratedSamples.Create(kind, seed);
            var half = values.Length / 2;
            var (x, y) = (values[..half], values[half..(2 * half)]);
            var expected = ExactAssociation.ConcordanceCorrelation(Exact(x), Exact(y));

            AssertClose(expected?.ToDouble() ?? double.NaN, Stats.ConcordanceCorrelation(x, y));

            foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
            {
                double[] ratings = [.. x, .. y];
                var (numerator, denominator) = ExactAssociation.IntraclassCorrelation(
                    [.. Exact(ratings).Chunk(2)], form);

                AssertClose(GetQuotient(numerator, denominator), Intraclass(Table(ratings, 2), form));
            }
        }
    }

    [Fact]
    public void Concordance_KeepsTheGapWhenOnlyOneTypeIsExact()
    {
        // The variances and the covariance are 16,384 and the means are 128 apart. The nearest double of the lower long
        // is the lower value of the other sequence.
        const long Origin = 1L << 60;
        OneWayNumber<double, double>[] x = [new(Origin), new(Origin + 256)];
        NFloat[] native = [(NFloat)Origin, (NFloat)(Origin + 256)];
        double[] exact = [Origin, Origin + 256];
        long[] y = [Origin + 128, Origin + 384];

        Assert.Equal(
            2.0 / 3.0, Stats.ConcordanceCorrelation<OneWayNumber<double, double>, long, double>(x, y));
        Assert.Equal(
            2.0 / 3.0, Stats.ConcordanceCorrelation<long, OneWayNumber<double, double>, double>(y, x));
        Assert.Equal(2.0 / 3.0, Stats.ConcordanceCorrelation<double, long, double>(exact, y));

        if (NFloat.Size == 8)
        {
            Assert.Equal(2.0 / 3.0, Stats.ConcordanceCorrelation<NFloat, long, double>(native, y));
            Assert.Equal(2.0 / 3.0, Stats.ConcordanceCorrelation<long, NFloat, double>(y, native));
        }
    }

    [Fact]
    public void Concordance_KeepsSmallNumbersBesideLargeOnes()
    {
        // The exact answer is 16 of the smallest numbers over a little more than 24.
        double[] x = [4, 2 * double.Epsilon, -2 * double.Epsilon];
        double[] y = [0, 2, -2];

        Assert.Equal(double.Epsilon, Stats.ConcordanceCorrelation(x, y));
        Assert.Equal(double.Epsilon, Stats.ConcordanceCorrelation(y, x));
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-315)]
    [InlineData(-322)]
    [InlineData(-324)]
    [InlineData(-325)]
    [InlineData(-390)]
    [InlineData(-6170)]
    public void Concordance_OfDecimalsTooSmallForADouble_IsTheSameInAnyUnit(int power)
    {
        // Times 4, the covariance is 23.5, the variances are 21 and 30.75, and the squared distance of the means is 2.25.
        int[] x = [1, 2, 4, 7];
        int[] y = [2, 3, 3, 9];
        var (wideX, wideY) = (Scale(x, power), Scale(y, power));
        Assert.Equal(47.0 / 54.0, Stats.ConcordanceCorrelation<Decimal128, Decimal128, double>(wideX, wideY));

        if (power < -398)
        {
            return;
        }

        var (narrowX, narrowY) = (Array.ConvertAll(wideX, v => (Decimal64)v), Array.ConvertAll(wideY, v => (Decimal64)v));
        Assert.Equal(47.0 / 54.0, Stats.ConcordanceCorrelation<Decimal64, Decimal64, double>(narrowX, narrowY));
        Assert.Equal(47.0 / 54.0, Stats.ConcordanceCorrelation<Decimal64, Decimal128, double>(narrowX, wideY));

        var optionalX = Array.ConvertAll(narrowX, v => (NaFloat<Decimal64>)v);
        var optionalY = Array.ConvertAll(narrowY, v => (NaFloat<Decimal64>)v);
        Assert.Equal(
            47.0 / 54.0,
            Stats.ConcordanceCorrelation<NaFloat<Decimal64>, NaFloat<Decimal64>, double>(optionalX, optionalY));
    }

    [Theory]
    [InlineData(-315, -10)]
    [InlineData(-330, -100)]
    [InlineData(-330, -321)]
    [InlineData(-6100, -5900)]
    public void Concordance_OfDecimalsInDifferentUnits_MatchesTheExactAnswer(int small, int large)
    {
        int[] x = [1, 2, 4, 7];
        int[] y = [2, 3, 3, 9];
        var expected = ExactAssociation.ConcordanceCorrelation(
            Array.ConvertAll(x, v => (ExactFraction)v),
            Array.ConvertAll(y, v => new ExactFraction(v * BigInteger.Pow(10, large - small), 1)))!.Value.ToDouble();
        var (smallX, largeY) = (Scale(x, small), Scale(y, large));

        Assert.NotEqual(0.0, expected);
        Assert.Equal(
            expected, Stats.ConcordanceCorrelation<Decimal128, Decimal128, double>(smallX, largeY), 1e-15 * expected);
        Assert.Equal(
            expected, Stats.ConcordanceCorrelation<Decimal128, Decimal128, double>(largeY, smallX), 1e-15 * expected);
    }

    [Fact]
    public void Concordance_OfATinyDecimalSequenceAndDoubles_KeepsItsDigits()
    {
        // In units of 1e-330, the first sequence is 1, 2, 4, 7. The smallest double is about 4,940,656 of those.
        var x = Scale([1, 2, 4, 7], -330);
        double[] y = [2 * double.Epsilon, 3 * double.Epsilon, 3 * double.Epsilon, 9 * double.Epsilon];
        var unit = new ExactFraction(1, BigInteger.Pow(10, 330));
        var expected = ExactAssociation.ConcordanceCorrelation(
            [unit, 2 * unit, 4 * unit, 7 * unit], Exact(y))!.Value.ToDouble();

        Assert.InRange(expected, 1e-8, 1e-6);
        Assert.Equal(expected, Stats.ConcordanceCorrelation<Decimal128, double, double>(x, y), 1e-15 * expected);
        Assert.Equal(expected, Stats.ConcordanceCorrelation<double, Decimal128, double>(y, x), 1e-15 * expected);

        // Two different constants, of which only one is zero as a double.
        Assert.Equal(0.0, Stats.ConcordanceCorrelation<Decimal128, double, double>(Scale([5, 5], -330), [0, 0]));
    }

    [Fact]
    public void Concordance_KeepsTinyDifferencesBetweenLargerDecimals()
    {
        // Only the differences are too small for a double. The values themselves are not.
        var origin = Decimal128.ScaleB(1, -300);
        var x = Array.ConvertAll(Scale([1, 2, 4, 7], -330), v => origin + v);
        var y = Array.ConvertAll(Scale([12, 13, 13, 19], -330), v => origin + v);
        var expected = ExactAssociation.ConcordanceCorrelation([1, 2, 4, 7], [12, 13, 13, 19])!.Value.ToDouble();

        Assert.Equal(expected, Stats.ConcordanceCorrelation<Decimal128, Decimal128, double>(x, y), Tolerance);
    }

    [Fact]
    public void Concordance_CountsTinyDifferencesBesideMuchLargerOnesAsNone()
    {
        // In units of 1e-280, the exact answer is 16e-50 over a little more than 24.
        var tiny = Decimal128.ScaleB(2, -330);
        Decimal128[] x = [Decimal128.ScaleB(4, -280), tiny, -tiny];
        Decimal128[] y = Scale([0, 2, -2], -280);

        Assert.Equal(0.0, Stats.ConcordanceCorrelation<Decimal128, Decimal128, double>(x, y));
    }

    [Fact]
    public void Concordance_NeedsRoundingBeforeAPermutationTest()
    {
        // The covariance of these tenths is zero, so every order is at least as extreme. Doubles do not hold them
        // exactly.
        double[] x = [0.4, 0.5, 0.3, 0.3, 0.4, 0.5];
        double[] y = [0.5, 0.3, 0.3, 0.3, 0.5, 0.3];

        Assert.InRange(GetPValue(v => v), 0.0, 0.99);
        Assert.Equal(1.0, GetPValue(v => Math.Round(v, 13)));

        double GetPValue(Func<double, double> change)
        {
            // There are 720 orders, so this tries them all.
            return PermutationTest.Pairings(
                x,
                y,
                (a, b) => change(Stats.ConcordanceCorrelation(a, b)),
                iterations: 1_000,
                rng: new Philox(1)).PValue;
        }
    }

    [Fact]
    public void Concordance_RejectsSequencesThatDoNotPair()
    {
        Assert.Throws<NumericsArgumentException>(
            () => Stats.ConcordanceCorrelation<double>([1, 2], [1, 2, 3]));
        Assert.Throws<NumericsArgumentException>(() => Stats.ConcordanceCorrelation<double>([1], [1]));
        Assert.Throws<ArgumentNullException>(
            () => Series.Create([1.0, 2.0]).ConcordanceCorrelation<double>(null!));
        Assert.Throws<NumericsArgumentException>(() => Stats.ConcordanceCorrelation(
            new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2]),
            new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2])));
    }

    // -------- Intraclass correlation --------

    [Theory]
    [InlineData(IntraclassCorrelationForm.OneWaySingle, 0.17)]
    [InlineData(IntraclassCorrelationForm.AgreementSingle, 0.29)]
    [InlineData(IntraclassCorrelationForm.ConsistencySingle, 0.71)]
    [InlineData(IntraclassCorrelationForm.OneWayAverage, 0.44)]
    [InlineData(IntraclassCorrelationForm.AgreementAverage, 0.62)]
    [InlineData(IntraclassCorrelationForm.ConsistencyAverage, 0.91)]
    public void Intraclass_MatchesShroutAndFleiss(IntraclassCorrelationForm form, double published)
    {
        var result = ColumnStatistics.IntraclassCorrelation(Table(s_published, 4), form);
        IReadOnlySeries<double>[] raters =
            [.. Enumerable.Range(0, 4).Select(j => Series.Create(s_published.Where((_, i) => i % 4 == j).ToArray()))];

        Assert.Equal(form, result.Form);
        Assert.Equal(published, Math.Round(result.Value, 2));
        Assert.Equal(result, ColumnStatistics.IntraclassCorrelation(raters, form));

        // The same ratings, stored by rater and with a gap after each.
        var strided = new double[48];

        for (var i = 0; i < s_published.Length; i++)
        {
            strided[(((i % 4 * 6) + (i / 4)) * 2)] = s_published[i];
        }

        Assert.Equal(
            result,
            ColumnStatistics.IntraclassCorrelation(new ReadOnlyTensorSpan<double>(strided, [6, 4], [2, 12]), form));
    }

    [Fact]
    public void Intraclass_DiffersInWhatCountsAsDisagreement()
    {
        // The second rater always gives one more.
        var table = Table([1, 2, 2, 3, 3, 4], 2);

        // The mean squares are 2 between subjects, 1/2 within them, 3/2 between raters and 0 for what is left.
        Assert.Equal(0.6, Intraclass(table, IntraclassCorrelationForm.OneWaySingle), Tolerance);
        Assert.Equal(2.0 / 3.0, Intraclass(table, IntraclassCorrelationForm.AgreementSingle), Tolerance);
        Assert.Equal(1.0, Intraclass(table, IntraclassCorrelationForm.ConsistencySingle));
        Assert.Equal(0.75, Intraclass(table, IntraclassCorrelationForm.OneWayAverage), Tolerance);
        Assert.Equal(0.8, Intraclass(table, IntraclassCorrelationForm.AgreementAverage), Tolerance);
        Assert.Equal(1.0, Intraclass(table, IntraclassCorrelationForm.ConsistencyAverage));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void Intraclass_OfRatersWhoAgreeFully_IsOne(IntraclassCorrelationForm form)
    {
        Assert.Equal(1.0, Intraclass(Table([0.1, 0.1, 0.1, 0.7, 0.7, 0.7, 1.9, 1.9, 1.9], 3), form));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void Intraclass_OfAMissingInfiniteOrConstantTable_IsNaN(IntraclassCorrelationForm form)
    {
        Assert.Equal(double.NaN, Intraclass(Table([1, 2, double.NaN, 4, 5, 7], 2), form));
        Assert.Equal(double.NaN, Intraclass(Table([1, 2, double.PositiveInfinity, 4, 5, 7], 2), form));
        Assert.Equal(double.NaN, Intraclass(Table([0.1, 0.1, 0.1, 0.1, 0.1, 0.1], 2), form));

        NaInt<int>[] ratings = [1, 2, NaInt<int>.Na, 4, 5, 7];
        Assert.Equal(
            double.NaN,
            ColumnStatistics.IntraclassCorrelation(new ReadOnlyTensorSpan<NaInt<int>>(ratings, [3, 2]), form).Value);
    }

    [Fact]
    public void Intraclass_OfRatersWhoEachGiveOneScore_ComparesOnlyTheRaters()
    {
        // In doubles, ten times 0.1 does not add up to 1. The rows are still all alike.
        double[] row = [0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.7];
        var table = Table([.. row, .. row, .. row], 10);

        Assert.Equal(-1.0 / 9.0, Intraclass(table, IntraclassCorrelationForm.OneWaySingle), Tolerance);
        Assert.Equal(0.0, Intraclass(table, IntraclassCorrelationForm.AgreementSingle));
        Assert.Equal(double.NaN, Intraclass(table, IntraclassCorrelationForm.ConsistencySingle));
        Assert.Equal(double.NegativeInfinity, Intraclass(table, IntraclassCorrelationForm.OneWayAverage));
        Assert.Equal(0.0, Intraclass(table, IntraclassCorrelationForm.AgreementAverage));
        Assert.Equal(double.NaN, Intraclass(table, IntraclassCorrelationForm.ConsistencyAverage));
    }

    [Fact]
    public void Intraclass_OfOppositeRatings_IsNeverPositive()
    {
        // Both raters have the same mean, and both rows. The formula for the agreement of averages gives 2.
        var table = Table([1, 2, 2, 1], 2);

        Assert.Equal(-1.0, Intraclass(table, IntraclassCorrelationForm.OneWaySingle));
        Assert.Equal(double.NegativeInfinity, Intraclass(table, IntraclassCorrelationForm.AgreementSingle));
        Assert.Equal(-1.0, Intraclass(table, IntraclassCorrelationForm.ConsistencySingle));
        Assert.Equal(double.NegativeInfinity, Intraclass(table, IntraclassCorrelationForm.OneWayAverage));
        Assert.Equal(double.NaN, Intraclass(table, IntraclassCorrelationForm.AgreementAverage));
        Assert.Equal(double.NegativeInfinity, Intraclass(table, IntraclassCorrelationForm.ConsistencyAverage));
    }

    [Fact]
    public void Intraclass_OfRowsWithTheSameMean_DependsOnTheForm()
    {
        // The mean squares are 0 between subjects, 7 within them, 27/2 between raters and 1/2 for what is left.
        var table = Table([1, 2, 6, 2, 1, 6], 3);

        Assert.Equal(-0.5, Intraclass(table, IntraclassCorrelationForm.OneWaySingle));
        Assert.Equal(-1.0 / 41.0, Intraclass(table, IntraclassCorrelationForm.AgreementSingle), Tolerance);
        Assert.Equal(-0.5, Intraclass(table, IntraclassCorrelationForm.ConsistencySingle));
        Assert.Equal(double.NegativeInfinity, Intraclass(table, IntraclassCorrelationForm.OneWayAverage));
        Assert.Equal(-1.0 / 13.0, Intraclass(table, IntraclassCorrelationForm.AgreementAverage), Tolerance);
        Assert.Equal(double.NegativeInfinity, Intraclass(table, IntraclassCorrelationForm.ConsistencyAverage));

        // Both rows of the first table add up to 1.5 + a, and both of the second to 0.5 + a. Subtracting a from one would
        // round.
        var a = Math.BitDecrement(0.5);

        foreach (var form in (IntraclassCorrelationForm[])
            [IntraclassCorrelationForm.OneWayAverage, IntraclassCorrelationForm.ConsistencyAverage])
        {
            Assert.Equal(double.NegativeInfinity, Intraclass(Table([1, 0.5, a, 0.75, 0.75, a], 3), form));
            Assert.Equal(double.NegativeInfinity, Intraclass(Table([1, a - 0.5, a, 0.5], 2), form));
        }
    }

    [Fact]
    public void Intraclass_ReadsDecimalFractionsAsDoubles()
    {
        // Each row has a mean of 0.3, but the nearest doubles of these do not.
        decimal[] tenths = [0.1m, 0.5m, 0.2m, 0.4m, 0.3m, 0.3m];
        decimal[] whole = [1, 5, 2, 4, 3, 3];
        const IntraclassCorrelationForm Form = IntraclassCorrelationForm.OneWayAverage;

        Assert.InRange(
            ColumnStatistics.IntraclassCorrelation(new ReadOnlyTensorSpan<decimal>(tenths, [3, 2]), Form).Value,
            -1e34,
            -1e29);
        Assert.Equal(
            double.NegativeInfinity,
            ColumnStatistics.IntraclassCorrelation(new ReadOnlyTensorSpan<decimal>(whole, [3, 2]), Form).Value);
    }

    [Theory]
    [InlineData(1e200, 1e-200)]
    [InlineData(1e10, double.Epsilon)]
    [InlineData(double.MaxValue, double.Epsilon)]
    public void Intraclass_KeepsSmallScoresBesideLargeOnes(double large, double unit)
    {
        // One rater gives everyone the same score, so the ratings do not go together. The size of it changes nothing.
        var table = Table([large, 1 * unit, large, 3 * unit, large, 4 * unit], 2);

        Assert.Equal(0.0, Intraclass(table, IntraclassCorrelationForm.ConsistencySingle));
        Assert.Equal(0.0, Intraclass(table, IntraclassCorrelationForm.ConsistencyAverage));
    }

    [Fact]
    public void Intraclass_KeepsTheDifferencesOfRatersWhoAreFarApart()
    {
        // One origin for the whole table is zero here, and the nearest doubles of the large scores are all the same.
        const long Far = 1L << 60;
        long[] consistent = [0, Far, 1, Far + 1, 2, Far + 2];
        long[] mixed = [0, Far + 5, 1, Far + 1, 2, Far + 3, 7, Far + 9];

        foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
        {
            Check(consistent, form);
            Check(mixed, form);
        }

        Assert.Equal(1.0, GetValue(consistent, IntraclassCorrelationForm.ConsistencySingle));
        Assert.Equal(1.0, GetValue(consistent, IntraclassCorrelationForm.ConsistencyAverage));

        static void Check(long[] ratings, IntraclassCorrelationForm form)
        {
            ExactFraction[] exact = [.. ratings.Select(v => (ExactFraction)v)];
            var (numerator, denominator) = ExactAssociation.IntraclassCorrelation([.. exact.Chunk(2)], form);
            var expected = GetQuotient(numerator, denominator);
            Assert.Equal(expected, GetValue(ratings, form), 1e-14 * Math.Abs(expected));
        }

        static double GetValue(long[] ratings, IntraclassCorrelationForm form)
        {
            var table = new ReadOnlyTensorSpan<long>(ratings, [ratings.Length / 2, 2]);
            return ColumnStatistics.IntraclassCorrelation(table, form).Value;
        }
    }

    [Fact]
    public void IntraclassConsistency_IgnoresRaterOffsetsBeyondDoubleRange()
    {
        // The two raters have identical differences between subjects. Only their offset is too large for a double.
        var shift = BigInteger.One << 1100;
        BigInteger[] ratings = [0, shift, 1, shift + 1, 2, shift + 2];
        var table = new ReadOnlyTensorSpan<BigInteger>(ratings, [3, 2]);

        Assert.Equal(
            1.0, ColumnStatistics.IntraclassCorrelation(table, IntraclassCorrelationForm.ConsistencySingle).Value);
        Assert.Equal(
            1.0, ColumnStatistics.IntraclassCorrelation(table, IntraclassCorrelationForm.ConsistencyAverage).Value);
    }

    [Fact]
    public void Intraclass_KeepsTheDigitsOfLargeAndSmallNumbers()
    {
        long[] large = [.. s_published.Select(v => (1L << 60) + (long)v)];
        var huge = BigInteger.One << 2000;
        BigInteger[] beyondDouble = [.. s_published.Select(v => huge + (long)v)];
        var tiny = Table([.. s_published.Select(v => v * double.Epsilon)], 4);
        var wide = Table([.. s_published.Select(v => (v - 5.5) * 3e307)], 4);

        foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
        {
            var expected = Intraclass(Table(s_published, 4), form);

            Assert.Equal(
                expected,
                ColumnStatistics.IntraclassCorrelation(new ReadOnlyTensorSpan<long>(large, [6, 4]), form).Value);
            Assert.Equal(
                expected,
                ColumnStatistics.IntraclassCorrelation(
                    new ReadOnlyTensorSpan<BigInteger>(beyondDouble, [6, 4]), form).Value);
            Assert.Equal(expected, Intraclass(tiny, form));
            Assert.Equal(expected, Intraclass(wide, form), 1e-14);
        }
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-315)]
    [InlineData(-322)]
    [InlineData(-324)]
    [InlineData(-325)]
    [InlineData(-390)]
    [InlineData(-6170)]
    public void Intraclass_OfDecimalsTooSmallForADouble_IsTheSameInAnyUnit(int power)
    {
        // The last two give minus infinity or NaN for some forms, because the rows have the same mean.
        Check([1, 2, 2, 3, 4, 3, 7, 9], 2);
        Check([.. s_published.Select(v => (int)v)], 4);
        Check([1, 2, 2, 1], 2);
        Check([1, 2, 6, 2, 1, 6], 3);

        var example = new ReadOnlyTensorSpan<Decimal128>(Scale([1, 2, 2, 3, 4, 3, 7, 9], power), [4, 2]);
        Assert.Equal(
            188.0 / 209.0,
            ColumnStatistics.IntraclassCorrelation(example, IntraclassCorrelationForm.AgreementSingle).Value);

        void Check(int[] ratings, int columns)
        {
            ExactFraction[][] exact = [.. ratings.Select(v => (ExactFraction)v).Chunk(columns)];
            var wide = Scale(ratings, power);

            foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
            {
                var (numerator, denominator) = ExactAssociation.IntraclassCorrelation(exact, form);
                var expected = GetQuotient(numerator, denominator);
                AssertClose(expected, GetValue(wide, columns, form));

                if (power >= -398)
                {
                    var narrow = Array.ConvertAll(wide, v => (Decimal64)v);
                    AssertClose(expected, GetValue(narrow, columns, form));
                    AssertClose(
                        expected, GetValue(Array.ConvertAll(narrow, v => (NaFloat<Decimal64>)v), columns, form));
                }
            }
        }

        static double GetValue<T>(T[] ratings, int columns, IntraclassCorrelationForm form)
            where T : struct, INumber<T>
        {
            var table = new ReadOnlyTensorSpan<T>(ratings, [ratings.Length / columns, columns]);
            return ColumnStatistics.IntraclassCorrelation(table, form).Value;
        }
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void Intraclass_OfTinyDecimalsWithAMissingScoreOrNoSpread_IsNaN(IntraclassCorrelationForm form)
    {
        NaFloat<Decimal64> tiny = Decimal64.ScaleB(1, -390);
        NaFloat<Decimal64>[] missing = [tiny, tiny + tiny, NaFloat<Decimal64>.Na, tiny];
        NaFloat<Decimal64>[] constant = [tiny, tiny, tiny, tiny];

        Assert.Equal(double.NaN, GetValue(missing));
        Assert.Equal(double.NaN, GetValue(constant));
        Assert.Equal(double.NaN, GetValue(new NaFloat<Decimal64>[4]));

        double GetValue(NaFloat<Decimal64>[] ratings)
        {
            return ColumnStatistics.IntraclassCorrelation(
                new ReadOnlyTensorSpan<NaFloat<Decimal64>>(ratings, [2, 2]), form).Value;
        }
    }

    [Theory]
    [InlineData(-550, null)]
    [InlineData(-550, -210)]
    [InlineData(-550, 0)]
    [InlineData(-6170, 6000)]
    public void IntraclassConsistency_OfTinyDecimals_IgnoresAConstantRater(int power, int? constantPower)
    {
        // Two raters agree and the third gives everyone the same score. The mean squares are 4/3 between subjects and
        // 1/3 for what is left, so these are 1 over 2 and 1 over 4/3, whatever the third rater's score is.
        var tiny = Scale([1, 2, 3], power);
        var constant = constantPower is { } size ? Decimal128.ScaleB(1, size) : Decimal128.Zero;
        Decimal128[] ratings = [.. tiny.SelectMany(v => new[] { v, v, constant })];
        var table = new ReadOnlyTensorSpan<Decimal128>(ratings, [3, 3]);

        Assert.Equal(
            0.5, ColumnStatistics.IntraclassCorrelation(table, IntraclassCorrelationForm.ConsistencySingle).Value);
        Assert.Equal(
            0.75, ColumnStatistics.IntraclassCorrelation(table, IntraclassCorrelationForm.ConsistencyAverage).Value);
    }

    [Theory]
    [InlineData(-330, 100)]
    [InlineData(-400, 130)]
    [InlineData(-6100, 140)]
    public void Intraclass_OfTinyDecimalsFromRatersFarApart_MatchesTheExactAnswer(int power, int distance)
    {
        // The second rater gives everyone one score, far higher than the others. So the differences between the raters
        // need another power of ten than those within each.
        var far = BigInteger.Pow(10, distance);
        int[] scores = [1, 2, 4, 7];
        var tiny = Scale(scores, power);
        Decimal128[] ratings = [.. tiny.SelectMany(v => new[] { v, Decimal128.ScaleB(1, power + distance), v + v })];
        ExactFraction[][] exact = [.. scores.Select(v => new ExactFraction[] { v, new(far, 1), 2 * v })];
        var table = new ReadOnlyTensorSpan<Decimal128>(ratings, [4, 3]);

        foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
        {
            var (numerator, denominator) = ExactAssociation.IntraclassCorrelation(exact, form);
            var expected = GetQuotient(numerator, denominator);

            Assert.NotEqual(0.0, expected);
            Assert.Equal(
                expected, ColumnStatistics.IntraclassCorrelation(table, form).Value, 1e-15 * Math.Abs(expected));
        }
    }

    [Fact]
    public void Intraclass_CountsTinyScoresBesideMuchLargerOnesAsZero()
    {
        // The second rater gives 1e140 times as much, so the exact answer is 2e-140. If the differences of both raters
        // are tiny, they keep their digits even at a ratio of 1e290.
        const IntraclassCorrelationForm Form = IntraclassCorrelationForm.ConsistencySingle;

        Assert.Equal(0.0, GetValue(-330, -190));
        Assert.Equal(2e-290, GetValue(-600, -310), 1e-305);

        static double GetValue(int first, int second)
        {
            var (x, y) = (Scale([1, 3, 4], first), Scale([1, 3, 4], second));
            Decimal128[] ratings = [x[0], y[0], x[1], y[1], x[2], y[2]];
            return ColumnStatistics.IntraclassCorrelation(
                new ReadOnlyTensorSpan<Decimal128>(ratings, [3, 2]), Form).Value;
        }
    }

    [Fact]
    public void Intraclass_MatchesTheExactAnswer()
    {
        var random = new Philox(1979);
        var (finite, infinite, undefined) = (0, 0, 0);

        for (var i = 0; i < 300; i++)
        {
            var (rows, columns) = (random.NextInt32(2, 7), random.NextInt32(2, 6));
            var values = Sample(random, rows * columns, random.NextInt32(0, 3), random.NextInt32(3) * 1e6);
            ExactFraction[][] exact = [.. Exact(values).Chunk(columns)];

            foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
            {
                var (numerator, denominator) = ExactAssociation.IntraclassCorrelation(exact, form);
                var expected = GetQuotient(numerator, denominator);

                AssertClose(expected, Intraclass(Table(values, columns), form));
                finite += double.IsFinite(expected) ? 1 : 0;
                infinite += double.IsNegativeInfinity(expected) ? 1 : 0;
                undefined += double.IsNaN(expected) ? 1 : 0;
            }
        }

        // Each kind of answer must occur, or the loop checks less than it seems to.
        Assert.All([finite, infinite, undefined], count => Assert.InRange(count, 5, 1800));
    }

    [Fact]
    public void Intraclass_RejectsATableThatIsTooSmall()
    {
        const IntraclassCorrelationForm Form = IntraclassCorrelationForm.ConsistencySingle;
        IReadOnlySeries<double> scores = Series.Create([1.0, 2.0]);

        Assert.Throws<NumericsArgumentException>(() => ColumnStatistics.IntraclassCorrelation(Table([1, 2], 2), Form));
        Assert.Throws<NumericsArgumentException>(() => ColumnStatistics.IntraclassCorrelation(Table([1, 2], 1), Form));
        Assert.Throws<NumericsArgumentException>(
            () => ColumnStatistics.IntraclassCorrelation(new ReadOnlyTensorSpan<double>([1, 2, 3, 4]), Form));
        Assert.Throws<NumericsArgumentException>(
            "raters", () => ColumnStatistics.IntraclassCorrelation([scores], Form));
        Assert.Throws<NumericsArgumentException>(
            "raters", () => ColumnStatistics.IntraclassCorrelation([scores, Series.Create([1.0, 2.0, 3.0])], Form));
        Assert.Throws<ArgumentNullException>(
            "raters",
            () => ColumnStatistics.IntraclassCorrelation((IReadOnlyList<IReadOnlySeries<double>>)null!, Form));
        Assert.Throws<ArgumentNullException>(
            "raters", () => ColumnStatistics.IntraclassCorrelation([scores, null!], Form));
        Assert.Throws<ArgumentOutOfRangeException>("form", () => ColumnStatistics.IntraclassCorrelation(
            Table([1, 2, 3, 4], 2), (IntraclassCorrelationForm)6));
        Assert.Throws<ArgumentOutOfRangeException>("form", () => ColumnStatistics.IntraclassCorrelation(
            [scores, scores], (IntraclassCorrelationForm)(-1)));
    }

    /// <summary>
    /// Gets the quotient if the denominator is positive. As the denominator falls to zero, that falls without limit.
    /// </summary>
    private static double GetQuotient(ExactFraction numerator, ExactFraction denominator)
    {
        return denominator.Numerator.Sign switch
        {
            > 0 => (numerator / denominator).ToDouble(),
            0 when numerator.Numerator.Sign < 0 => double.NegativeInfinity,
            _ => double.NaN,
        };
    }

    private static void AssertClose(double expected, double actual)
    {
        if (double.IsFinite(expected))
        {
            Assert.Equal(expected, actual, Tolerance * Math.Max(1.0, Math.Abs(expected)));
        }
        else
        {
            Assert.Equal(expected, actual);
        }
    }

    private static double Intraclass(ReadOnlyTensorSpan<double> table, IntraclassCorrelationForm form)
    {
        return ColumnStatistics.IntraclassCorrelation(table, form).Value;
    }

    private static ReadOnlyTensorSpan<double> Table(double[] values, int columns)
    {
        return new ReadOnlyTensorSpan<double>(values, [values.Length / columns, columns]);
    }

    private static double[] Sample(Philox random, int count, int digits, double offset)
    {
        return [.. Enumerable.Range(0, count).Select(_ => offset + Math.Round(random.NextDouble() * 3, digits))];
    }

    private static Decimal128[] Scale(int[] values, int power)
    {
        return Array.ConvertAll(values, v => Decimal128.ScaleB(v, power));
    }

    private static ExactFraction[] Exact(double[] values)
    {
        return Array.ConvertAll(values, v => (ExactFraction)v);
    }

    private static ExactFraction[] Exact(decimal[] values)
    {
        return Array.ConvertAll(values, v => (ExactFraction)v);
    }
}
