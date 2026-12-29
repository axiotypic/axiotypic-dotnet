// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks the mean, variance and standard deviation where the plain sums overflow, vanish or round.
/// </summary>
public sealed class MeanAndDeviationRangeTests
{
    // The squared deviations from the mean of 4 add up to 38.
    private static readonly int[] s_small = [1, 2, 4, 9];

    [Theory]
    [InlineData(new[] { 1e308, 1e308 }, 1e308)]
    [InlineData(new[] { -1e308, -1e308, -1e308 }, -1e308)]
    [InlineData(new[] { 1.2e308, 1.6e308 }, 1.4e308)]
    [InlineData(new[] { 1e308, 1e308, -1e308, -1e308 }, 0.0)]
    [InlineData(new[] { double.MaxValue, double.MaxValue, double.MaxValue }, double.MaxValue)]
    [InlineData(new[] { double.MinValue, double.MinValue, double.MinValue }, double.MinValue)]
    public void Mean_OfLargeFiniteValues_IsFinite(double[] values, double expected)
    {
        ArgumentNullException.ThrowIfNull(values);
        var tolerance = Math.Abs(expected) * 1e-15;

        Assert.Equal(expected, Stats.Mean<double>(values), tolerance);
        Assert.Equal(expected, Series.Create(values).Mean(), tolerance);
        Assert.Equal(expected, Sequence.Mean(values), tolerance);
        Assert.Equal(expected, Sequence.Mean(Stream(values)), tolerance);
        Assert.Equal(expected, Stats.Describe<double>(values).Mean, tolerance);
    }

    [Theory]
    [InlineData(new[] { 1.0, double.PositiveInfinity }, double.PositiveInfinity)]
    [InlineData(new[] { 1e308, 1e308, double.NegativeInfinity }, double.NegativeInfinity)]
    [InlineData(new[] { double.PositiveInfinity, double.NegativeInfinity }, double.NaN)]
    [InlineData(new[] { 1e308, 1e308, double.NaN }, double.NaN)]
    public void Mean_OfNonFiniteValues_FollowsIeeeArithmetic(double[] values, double expected)
    {
        ArgumentNullException.ThrowIfNull(values);

        Assert.Equal(expected, Stats.Mean<double>(values));
        Assert.Equal(expected, Sequence.Mean(Stream(values)));
        Assert.Equal(double.NaN, Stats.StandardDeviation<double>(values));
        Assert.Equal(double.NaN, Stats.PopulationVariance<double>(values));
    }

    [Fact]
    public void Variance_WithNonRealCenter_PreservesTheConversionToNaN()
    {
        Complex[] values = [new(1, 2), new(3, 2)];
        var center = new Complex(2, 2);
        Assert.True(double.IsNaN(Stats.PopulationVariance<Complex, double>(values)));
        Assert.True(double.IsNaN(Stats.PopulationVariance<Complex, double>(values, center)));
        Assert.True(double.IsNaN(Stats.Variance<Complex, double>(values, center)));
    }

    [Fact]
    public void Statistics_OfNarrowTypes_DoNotOverflowOrStopGrowing()
    {
        var halves = Enumerable.Repeat((Half)60_000, 1_000).ToArray();
        var floats = Enumerable.Range(0, 1_000_000).Select(i => i % 2 == 0 ? 100.1f : 200.3f).ToArray();
        var missing = Array.ConvertAll(floats, v => (NaFloat<float>)v);

        Assert.Equal((Half)60_000, Stats.Mean<Half>(halves));
        Assert.Equal((Half)60_000, Sequence.Mean(Stream(halves)));
        Assert.Equal(Half.Zero, Stats.StandardDeviation<Half>(halves));

        // A running total of ones stops growing at 256 in BFloat16.
        var ones = Enumerable.Repeat(BFloat16.One, 1_000).ToArray();
        var missingOnes = Array.ConvertAll(ones, v => (NaFloat<BFloat16>)v);

        Assert.Equal(BFloat16.One, Stats.Mean<BFloat16>(ones));
        Assert.Equal(BFloat16.One, Sequence.Mean(Stream(ones)));
        Assert.Equal(new NaFloat<BFloat16>(BFloat16.One), Stats.Mean<NaFloat<BFloat16>>(missingOnes));
        Assert.Equal((BFloat16)3, Stats.Mean<int, BFloat16>(Enumerable.Repeat(3, 1_000).ToArray()));

        Assert.Equal(150.2f, Stats.Mean<float>(floats), 1e-5f);
        Assert.Equal(150.2f, Sequence.Mean(Stream(floats)), 1e-5f);
        Assert.Equal(50.1f, Stats.PopulationStandardDeviation<float>(floats), 1e-5f);
        Assert.Equal(150.2f, (float)Stats.Mean<NaFloat<float>>(missing), 1e-5f);
    }

    [Fact]
    public void Statistics_OfDecimal32_DoNotOverflowOrStopGrowing()
    {
        // Seven digits are not enough for a running total of so many values.
        var value = Decimal32.Parse("1.234567", CultureInfo.InvariantCulture);
        var values = Enumerable.Repeat(value, 100_000).ToArray();
        var missing = Array.ConvertAll(values, v => (NaFloat<Decimal32>)v);

        Assert.Equal(value, Stats.Mean<Decimal32>(values));
        Assert.Equal(value, Sequence.Mean(Stream(values)));
        Assert.Equal(new NaFloat<Decimal32>(value), Stats.Mean<NaFloat<Decimal32>>(missing));
        Assert.Equal(value, Stats.HarmonicMean<Decimal32>(values));
        Assert.Equal(value, Sequence.HarmonicMean(Stream(values)));
        Assert.Equal(value, Stats.GeometricMean<Decimal32>(values));
        Assert.Equal(value, Sequence.GeometricMean(Stream(values)));
        Assert.Equal(Decimal32.Zero, Stats.StandardDeviation<Decimal32>(values));
        Assert.Equal(Decimal32.Zero, Stats.PopulationVariance<Decimal32>(values));

        Assert.Equal(
            Decimal32.MaxValue, Stats.Mean<Decimal32>([Decimal32.MaxValue, Decimal32.MaxValue]));
    }

    [Fact]
    public void Mean_OfDecimals_AsDecimal32_KeepsWhatIsLeftWhenLargeValuesCancel()
    {
        // A double cannot hold 1E30, so the sum of the first three would not be zero.
        string[] text = ["1E30", "2E30", "-3E30", "4"];
        Check(Decimal32.One, text, v => Decimal32.Parse(v, CultureInfo.InvariantCulture));
        Check(Decimal32.One, text, v => Decimal64.Parse(v, CultureInfo.InvariantCulture));
        Check(Decimal32.One, text, v => Decimal128.Parse(v, CultureInfo.InvariantCulture));
        Check(Decimal32.One, text, v => (NaFloat<Decimal32>)Decimal32.Parse(v, CultureInfo.InvariantCulture));

        // These are outside the range of a double, or have more digits than one.
        Check(Decimal32.One, ["1E6000", "-1E6000", "2", "2"], v => Decimal128.Parse(v, CultureInfo.InvariantCulture));
        Check(Decimal32.One, ["9007199254740993", "-9007199254740992", "1", "2"], v => long.Parse(v, CultureInfo.InvariantCulture));
        Check(
            Decimal32.One,
            ["9007199254740993.1", "-9007199254740992.1", "1", "2"],
            v => decimal.Parse(v, CultureInfo.InvariantCulture));
        Check(
            Decimal32.One,
            ["9007199254740993", "-9007199254740992", "1", "2"],
            v => (NaInt<long>)long.Parse(v, CultureInfo.InvariantCulture));

        // A missing value and an infinite one still decide the result.
        Check(Decimal32.NaN, ["1E30", "NaN"], v => Decimal32.Parse(v, CultureInfo.InvariantCulture));
        Check(Decimal32.PositiveInfinity, ["1E6000", "1"], v => Decimal128.Parse(v, CultureInfo.InvariantCulture));

        static void Check<T>(Decimal32 expected, string[] text, Converter<string, T> parse)
            where T : struct, INumber<T>
        {
            var values = Array.ConvertAll(text, parse);
            Assert.Equal(expected, Stats.Mean<T, Decimal32>(values));
            Assert.Equal(expected, Sequence.Mean<T, Decimal32>(Stream(values)));
            Assert.Equal((NaFloat<Decimal32>)expected, Stats.Mean<T, NaFloat<Decimal32>>(values));
            Assert.Equal(expected, Stats.Describe<T, Decimal32>(values).Mean);
        }
    }

    [Fact]
    public void Mean_OfMissingIntegers_AsDecimal32_IsMissing()
    {
        NaInt<long>[] values = [1, NaInt<long>.Na, 3];
        Assert.True(Decimal32.IsNaN(Stats.Mean<NaInt<long>, Decimal32>(values)));
        Assert.True(Decimal32.IsNaN(Sequence.Mean<NaInt<long>, Decimal32>(Stream(values))));
    }

    [Theory]
    [InlineData(1e200)]
    [InlineData(1e-200)]
    [InlineData(1e-310)]
    public void StandardDeviation_AtExtremeScales_ScalesWithTheValues(double scale)
    {
        var values = Array.ConvertAll(s_small, v => v * scale);
        var sample = Math.Sqrt(38.0 / 3.0) * scale;
        var population = Math.Sqrt(38.0 / 4.0) * scale;
        var tolerance = Math.Max(scale * 1e-14, 4 * double.Epsilon);

        Assert.Equal(sample, Stats.StandardDeviation<double>(values), tolerance);
        Assert.Equal(sample, Series.Create(values).StandardDeviation(), tolerance);
        Assert.Equal(sample, Sequence.StandardDeviation(Stream(values)), tolerance);
        Assert.Equal(sample, Stats.Describe<double>(values).StandardDeviation, tolerance);
        Assert.Equal(population, Stats.PopulationStandardDeviation<double>(values), tolerance);
        Assert.Equal(population, Series.Create(values).PopulationStandardDeviation(), tolerance);
        Assert.Equal(population, Sequence.PopulationStandardDeviation(Stream(values)), tolerance);
    }

    [Fact]
    public void Deviation_OfCloseLargeIntegers_MatchesSmallOnes()
    {
        // Neighboring integers this large become the same double.
        AssertMatchesSmall<long>(1L << 60);
        AssertMatchesSmall<long>(long.MinValue);
        AssertMatchesSmall<ulong>(ulong.MaxValue - 10);
        AssertMatchesSmall<Int128>(Int128.MaxValue - 10);
        AssertMatchesSmall<decimal>(decimal.MaxValue - 10);
        AssertMatchesSmall<NaInt<long>>(new NaInt<long>(1L << 60));

        static void AssertMatchesSmall<T>(T origin)
            where T : struct, INumberBase<T>
        {
            var values = Array.ConvertAll(s_small, v => origin + T.CreateChecked(v));

            Assert.Equal(38.0 / 3.0, Stats.Variance<T, double>(values), 1e-13);
            Assert.Equal(38.0 / 4.0, Stats.PopulationVariance<T, double>(values), 1e-13);
            Assert.Equal(Math.Sqrt(38.0 / 3.0), Stats.StandardDeviation<T, double>(values), 1e-14);
            Assert.Equal(Math.Sqrt(38.0 / 4.0), Sequence.PopulationStandardDeviation<T, double>(values), 1e-14);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1L << 10)]
    [InlineData(1L << 20)]
    [InlineData(1L << 30)]
    [InlineData(1L << 40)]
    [InlineData(1L << 50)]
    public void Deviation_OfCloseValues_IsAccurateAtEveryOffset(long offset)
    {
        // Every value is exact, so the offset should not change the result. The offsets cover the direct
        // calculation and the scaled one, and the mean of most of them rounds.
        double[] values = [.. Enumerable.Range(0, 1_000).Select(i => offset + (i * 7 % 10) + (i % 3 * 0.25))];
        var expected = Stats.Variance<double>(Array.ConvertAll(values, v => v - offset));

        var decimals = Array.ConvertAll(values, v => offset + (decimal)(v - offset));

        Assert.Equal(expected, Stats.Variance<double>(values), expected * 1e-13);
        Assert.Equal(expected, Stats.Variance<decimal, double>(decimals), expected * 1e-13);
    }

    [Fact]
    public void Variance_WhenTheTotalRounds_IsCorrectedForTheMean()
    {
        // Each value is exact, but the total of a million of them has too few digits left for the fractions.
        double[] fractions = [.. Enumerable.Range(0, 1_000_000).Select(i => i * 7 % 1_000 / 1_024.0)];
        var values = Array.ConvertAll(fractions, v => v + (1L << 27));
        var expected = Stats.Variance<double>(fractions);

        // Adding up a million squares rounds too, by much less than the mean does.
        Assert.Equal(expected, Stats.Variance<double>(values), expected * 1e-11);
    }

    [Fact]
    public void Deviation_OfEqualValues_IsZero()
    {
        // The mean of these rounds, which left a deviation of about 1e-17.
        var values = Enumerable.Repeat(0.1, 10).ToArray();

        Assert.Equal(0.0, Stats.Variance<double>(values));
        Assert.Equal(0.0, Stats.StandardDeviation<double>(values));
    }

    [Fact]
    public void Variance_OfCloseDecimals_IsCorrectedForTheMean()
    {
        // The mean of 1, 2 and 4 has no digits left for its fraction after each of these origins.
        AssertVariance<decimal>("1000000000000000000000000000", "1e-26");
        AssertVariance<Decimal64>("1000000000000000", "1e-14");
        AssertVariance<Decimal128>("1000000000000000000000000000000000", "1e-32");
        AssertVariance<NaFloat<Decimal64>>("1000000000000000", "1e-14");

        var values = Array.ConvertAll([1, 2, 4], v => Parse<Decimal64>("1e15") + v);
        AssertClose("1.527525231651947", Stats.StandardDeviation<Decimal64>(values), "1e-14");
        AssertClose("1.247219128924647", Stats.PopulationStandardDeviation<Decimal64>(values), "1e-14");
        AssertClose("1.527525231651947", Stats.Describe<Decimal64>(values).StandardDeviation, "1e-14");

        static void AssertVariance<T>(string origin, string tolerance)
            where T : struct, INumber<T>
        {
            var values = Array.ConvertAll([1, 2, 4], v => Parse<T>(origin) + T.CreateChecked(v));

            AssertClose("2.3333333333333333333333333333333333", Stats.Variance<T>(values), tolerance);
            AssertClose("1.5555555555555555555555555555555556", Stats.PopulationVariance<T>(values), tolerance);
            AssertClose("2.3333333333333333333333333333333333", Sequence.Variance(Stream(values)), tolerance);
        }

        static void AssertClose<T>(string expected, T actual, string tolerance)
            where T : struct, INumber<T>
        {
            Assert.InRange(T.Abs(actual - Parse<T>(expected)), T.Zero, Parse<T>(tolerance));
        }

        static T Parse<T>(string text)
            where T : struct, INumber<T>
        {
            return T.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public void StandardDeviation_OfManyDecimals_IsCorrectedForTheMean()
    {
        // Each value from 0 to 999 occurs 100 times. The total has no digits left for these thousandths, and the
        // mean is off by almost half of the range.
        const int Count = 100_000;
        var origin = Decimal64.Parse("1e12", CultureInfo.InvariantCulture);
        Decimal64[] values = [.. Enumerable.Range(0, Count).Select(i => origin + ((Decimal64)(i * 7 % 1_000) / 1_000))];
        var expected = Math.Sqrt((1e6 - 1) / 12 / 1e6 * Count / (Count - 1));

        Assert.Equal(expected, (double)Stats.StandardDeviation<Decimal64>(values), 1e-13);
    }

    [Fact]
    public void Deviation_OfEqualDecimals_IsZero()
    {
        // The mean of each of these samples rounds.
        AssertZero(Decimal64.Parse("0.3846865689013741", CultureInfo.InvariantCulture));
        AssertZero(Decimal128.Parse("0.9433478480919932589273814981052207", CultureInfo.InvariantCulture));

        static void AssertZero<T>(T value)
            where T : struct, IFloatingPointIeee754<T>
        {
            var values = Enumerable.Repeat(value, 10).ToArray();

            Assert.NotEqual(value, Stats.Mean<T>(values));
            Assert.Equal(T.Zero, Stats.Variance<T>(values));
            Assert.Equal(T.Zero, Stats.StandardDeviation<T>(values));
        }
    }

    [Fact]
    public void Deviation_OfManyEqualDecimals_IsNotNaN()
    {
        // Here the correction for the mean rounds to a little more than the sum of the squares.
        var value = Decimal64.Parse("0.9445329305432208", CultureInfo.InvariantCulture);
        var values = Enumerable.Repeat(value, 300_000).ToArray();

        Assert.Equal(Decimal64.Zero, Stats.Variance<Decimal64>(values));
        Assert.Equal(Decimal64.Zero, Stats.StandardDeviation<Decimal64>(values));
    }

    [Fact]
    public void Variance_InDecimals_KeepsAMissingOrInfiniteResult()
    {
        var one = Decimal64.One;

        Assert.True(Decimal64.IsNaN(Stats.Variance<Decimal64>([one, Decimal64.NaN])));
        Assert.True(Decimal64.IsNaN(Stats.Variance<Decimal64>([one, -Decimal64.NaN])));
        Assert.True(Decimal64.IsNaN(Stats.Variance<Decimal64>([one, Decimal64.PositiveInfinity])));
        Assert.True(Stats.Variance<NaFloat<Decimal64>>([one, NaFloat<Decimal64>.Na]).IsNa);

        // The squares are too large, and so is the running total for the mean.
        Decimal64[] large = [Decimal64.MaxValue, Decimal64.MaxValue, Decimal64.MinValue];
        Assert.Equal(Decimal64.PositiveInfinity, Stats.Variance<Decimal64>(large));
    }

    [Fact]
    public void Variance_OfComplexValues_AddsTheirSquares()
    {
        Complex[] values = [Complex.ImaginaryOne, -Complex.ImaginaryOne];

        Assert.Equal(new Complex(-2, 0), Stats.Variance<Complex>(values));
        Assert.Equal(new Complex(-1, 0), Stats.PopulationVariance<Complex>(values));
    }

    [Fact]
    public void Variance_WithASuppliedMean_UsesIt()
    {
        Assert.Equal(4.0, Stats.Variance<double>([1.0, 3.0], 1.0));
        Assert.Equal(2.0, Stats.PopulationVariance<double>([1.0, 3.0], 1.0));
    }

    [Fact]
    public void Variance_WithASuppliedMean_KeepsTheDifferencesBetweenNeighbors()
    {
        const ulong Mean = ulong.MaxValue - 1;
        ulong[] values = [Mean - 1, Mean + 1];

        Assert.Equal(2.0, Stats.Variance<ulong, double>(values, Mean));
        Assert.Equal(1.0, Sequence.PopulationVariance<ulong, double>(Stream(values), Mean));
        Assert.Equal(2.0, Series.Create(values).Variance<ulong, double>(Mean));
        Assert.Equal(1.0, Stats.PopulationVariance<long, double>([long.MinValue + 1], long.MinValue));
        Assert.Equal(1.0, Stats.PopulationVariance<decimal, double>([decimal.MaxValue], decimal.MaxValue - 1));
    }

    [Fact]
    public void Variance_WithASuppliedMean_HandlesOverflowAndUnderflowInTheSquares()
    {
        double[] values = [-1e154, 0.0, 1e154];
        Assert.Equal(1e308, Stats.Variance<double>(values, 0.0), 1e294);
        Assert.Equal(1e308, Sequence.PopulationVariance<double>([-1e154, 1e154], 0.0), 1e294);

        // Each square alone rounds to zero. Together they round to the smallest positive double.
        var tiny = double.ScaleB(1.25, -538);
        Assert.Equal(double.Epsilon, Stats.Variance<double>([-tiny, tiny], 0.0));

        var halves = Enumerable.Repeat((Half)2, 70_000).ToArray();
        Assert.Equal((Half)4, Stats.PopulationVariance<Half>(halves, Half.Zero));
        Assert.Equal((Half)4, Sequence.Variance(Stream(halves), Half.Zero));
    }

    /// <summary>Hides the array, so that the values can only be read in turn.</summary>
    private static IEnumerable<T> Stream<T>(T[] values)
    {
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
