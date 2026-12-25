// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Numerics;

public sealed class SeriesChangesTests
{
    private const double Missing = double.NaN;

    [Fact]
    public void Changes_KeepTheLengthAndName()
    {
        var series = Series.Create([10.0, 11, 22], "income");

        AssertSeries([Missing, 10, 11], series.Lag(1));
        AssertSeries([Missing, Missing, 10], series.Lag(2));
        AssertSeries([Missing, 1, 11], series.Difference(1));
        AssertSeries([Missing, 0.1, 1], series.RelativeChange(1));
        AssertSeries([Missing, Missing, Missing], series.Lag(3));
        AssertSeries([Missing, Missing, Missing], series.Difference(int.MaxValue));

        static void AssertSeries(double[] expected, Series<double> actual)
        {
            Assert.Equal("income", actual.Name);
            Assert.Equal(expected, actual.ToArray());
        }
    }

    [Fact]
    public void Changes_AcrossAMissingValue_AreMissing()
    {
        var series = Series.Create([10, 20, Missing, 40]);

        Assert.Equal([Missing, 10, 20, Missing], series.Lag(1).ToArray());
        Assert.Equal([Missing, 10, Missing, Missing], series.Difference(1).ToArray());
        Assert.Equal([Missing, 1, Missing, Missing], series.RelativeChange(1).ToArray());
    }

    [Fact]
    public void Changes_AfterACompleteCalendar_DoNotCompareAprilWithFebruary()
    {
        DateTime[] dates = [new(2024, 1, 10), new(2024, 2, 20), new(2024, 4, 3)];
        var months = Resampler.Resample<double>(
            dates,
            [10, 20, 40],
            ResamplingFrequency.Monthly,
            ResamplingMethod.Sum,
            new() { EmptyPeriods = EmptyPeriods.Missing });

        var change = months.GetRequiredNamedSeriesWithElementType<double>("value").Difference(1);

        Assert.Equal([Missing, 10, Missing, Missing], change.ToArray());
    }

    [Fact]
    public void Changes_OfAnEmptySeries_AreEmpty()
    {
        Assert.Empty(Series.Create(Array.Empty<decimal>()).Lag(1).ToArray());
        Assert.Empty(Series.Create(Array.Empty<int>()).Difference(1).ToArray());
        Assert.Empty(Series.Create(Array.Empty<double>()).RelativeChange(1).ToArray());
    }

    [Fact]
    public void Changes_ToATypeWithoutAMissingValue_Throw()
    {
        var decimals = Series.Create([1m, 2m]);
        var integers = Series.Create([1, 2]);

        var error = Assert.Throws<OverflowException>(() => decimals.Lag(1));
        Assert.Equal(
            "The first row of a lag or change has no value, and Decimal cannot represent a missing one. Use a type that can, such as double or NaInt<T>.",
            error.Message);
        _ = Assert.Throws<OverflowException>(() => decimals.Difference(1));
        _ = Assert.Throws<OverflowException>(() => integers.Lag(1));
        _ = Assert.Throws<OverflowException>(() => integers.Difference(5));
        _ = Assert.Throws<OverflowException>(() => Series.Create([1.0, 2]).Lag<double, int>(1));
    }

    [Fact]
    public void Changes_ToAnotherType_HoldTheMissingValue()
    {
        var decimals = Series.Create([10m, 11m]);
        var integers = Series.Create([5, 3]);

        Assert.Equal([Missing, 10], decimals.Lag<decimal, double>(1).ToArray());
        Assert.Equal([Missing, 1], decimals.Difference<decimal, double>(1).ToArray());
        Assert.Equal([Missing, 0.1], decimals.RelativeChange<decimal, double>(1).ToArray());
        Assert.Equal([NaInt<int>.Na, 5], integers.Lag<int, NaInt<int>>(1).ToArray());
        Assert.Equal([NaInt<int>.Na, -2], integers.Difference<int, NaInt<int>>(1).ToArray());
        Assert.Equal([Missing, -0.4], integers.RelativeChange<int, double>(1).ToArray());
    }

    [Fact]
    public void Changes_OfNaInt_PropagateNa()
    {
        var na = NaInt<int>.Na;
        var series = Series.Create(new NaInt<int>[] { 5, na, 3, 9 });

        Assert.Equal([na, 5, na, 3], series.Lag(1).ToArray());
        Assert.Equal([na, na, na, 6], series.Difference(1).ToArray());
        Assert.Equal([Missing, Missing, Missing, 2], series.RelativeChange<NaInt<int>, double>(1).ToArray());
    }

    [Fact]
    public void Difference_ThatDoesNotFit_Throws()
    {
        _ = Assert.Throws<OverflowException>(() => Series.Create(new NaInt<uint>[] { 5, 3 }).Difference(1));
        Assert.Equal(
            [Missing, -2], Series.Create(new uint[] { 5, 3 }).Difference<uint, double>(1).ToArray());
    }

    [Fact]
    public void Changes_KeepTheDifferenceOfLargeIntegersAndDecimals()
    {
        // Neighbors above 2⁵³ convert to the same double.
        long[] integers = [(1L << 60) + 1, (1L << 60) + 2, 1L << 60];
        decimal[] decimals = [1e20m, 1e20m + 1];

        Assert.Equal([Missing, 1, -2], Series.Create(integers).Difference<long, double>(1).ToArray());
        Assert.Equal([Missing, 1], Series.Create(decimals).Difference<decimal, double>(1).ToArray());
        Assert.Equal(Math.ScaleB(1, -60), Series.Create(integers).RelativeChange<long, double>(1)[1]);
        Assert.Equal(1e-20, Series.Create(decimals).RelativeChange<decimal, double>(1)[1]);
    }

    [Fact]
    public void RelativeChange_FromZeroOrANegativeValue_FollowsTheDefinition()
    {
        var series = Series.Create([-10.0, 5, 0, 0, 3, 0, -3]);

        Assert.Equal(
            [Missing, -1.5, -1, Missing, double.PositiveInfinity, -1, double.NegativeInfinity],
            series.RelativeChange(1).ToArray());
    }

    [Fact]
    public void RelativeChange_OfExtremeOrInfiniteValues_DoesNotOverflow()
    {
        var series = Series.Create([-1.5e308, 1.5e308, double.PositiveInfinity]);

        Assert.Equal([Missing, -2, double.PositiveInfinity], series.RelativeChange(1).ToArray());
    }

    [Fact]
    public void RelativeChange_FromAnInfiniteValue_IsMinusOne()
    {
        var series = Series.Create([double.PositiveInfinity, 5, double.NegativeInfinity, 0, 5, 10]);

        Assert.Equal(
            [Missing, -1, double.NegativeInfinity, -1, double.PositiveInfinity, 1], series.RelativeChange(1).ToArray());
        Assert.Equal(-1, series.RelativeChange(1).RelativeChange(1)[5]);
    }

    [Theory]
    // The earlier value becomes infinite or zero as a double.
    [InlineData("1e399", "1e400", 9.0)]
    [InlineData("1e-400", "3e-400", 2.0)]
    [InlineData("2e308", "1e308", -0.5)]
    [InlineData("3e400", "4e400", 1.0 / 3)]
    [InlineData("-1e400", "1e400", -2.0)]
    [InlineData("-1e-400", "-1e-400", 0.0)]
    [InlineData("1e400", "0", -1.0)]
    [InlineData("1e-400", "0", -1.0)]
    [InlineData("1e6144", "9e6144", 8.0)]
    [InlineData("-1e-6176", "7e-6176", -8.0)]
    // Only the later value does. The changes are 1e4 - 1 and -1e4 - 1.
    [InlineData("1e305", "1e309", 9_999.0)]
    [InlineData("1e305", "-1e309", -10_001.0)]
    // The change does too, or is too close to -1 to tell apart.
    [InlineData("1e-400", "1e400", double.PositiveInfinity)]
    [InlineData("1e-400", "-1", double.NegativeInfinity)]
    [InlineData("1e400", "1e-400", -1.0)]
    // The earlier value is a subnormal double, or the difference is one, or the difference becomes zero.
    [InlineData("7e-324", "21e-324", 2.0)]
    [InlineData("3e-308", "4e-308", 1.0 / 3)]
    [InlineData("1e-300", "1.0000000000000000000000000001e-300", 1e-28)]
    // Both values are inside the range, and only their difference overflows.
    [InlineData("-1.5e308", "1.5e308", -2.0)]
    public void RelativeChange_OutsideTheNormalRangeOfADouble_IsExact(string earlier, string later, double expected)
    {
        AssertRelativeChange<Decimal128>(earlier, later, expected);
        AssertRelativeChange<NaFloat<Decimal128>>(earlier, later, expected);
    }

    [Fact]
    public void RelativeChange_OfOtherTypesOutsideTheRangeOfADouble_IsExact()
    {
        AssertRelativeChange<Decimal64>("1e383", "9e383", 8);
        AssertRelativeChange<Decimal64>("-1e384", "2e384", -3);
        AssertRelativeChange<Decimal64>("1e-398", "3e-398", 2);
        AssertRelativeChange<NaFloat<Decimal64>>("1e383", "9e383", 8);

        AssertRelativeChange<BigInteger>("1e400", "3e400", 2);
        AssertRelativeChange<BigInteger>("3e400", "-1e400", -4.0 / 3);
        AssertRelativeChange<BigInteger>("-3e400", "-4e400", 1.0 / 3);
        AssertRelativeChange<BigInteger>("1e300", "1e310", 9_999_999_999);

        // Whole numbers of the caller's own type convert to BigInteger.
        var own = CreateCustom<OneWayNumber<BigInteger, BigInteger>>(
            new(BigInteger.Pow(10, 400)), new(3 * BigInteger.Pow(10, 400)));
        Assert.Equal([Missing, 2], own.RelativeChange<OneWayNumber<BigInteger, BigInteger>, double>(1).ToArray());
    }

    [Fact]
    public void RelativeChange_OfAFractionThatCannotBeReadExactly_NeedsTheRangeOfADouble()
    {
        // This stands for a caller's own type that does not convert to BigInteger.
        Assert.Equal(9, Change("1e299", "1e300"));
        Assert.Equal(double.PositiveInfinity, Change("0", "1e-400"));
        Assert.Equal(-1, Change("Infinity", "1e400"));
        Assert.Equal(Missing, Change("1e399", "1e400"));

        static double Change(string earlier, string later)
        {
            var series = CreateCustom<OneWayNumber<Decimal128, double>>(
                new(ParseNumber<Decimal128>(earlier)), new(ParseNumber<Decimal128>(later)));
            return series.RelativeChange<OneWayNumber<Decimal128, double>, double>(1)[1];
        }
    }

    [Theory]
    // Half counts in ones from 1024 to 2048, and a change that ends in .5 rounds to the even neighbor. The next two
    // are just above 1024.5 and just below 1025.5, by less than a double can show. In the last two, only the later value
    // is outside the range, and Half counts in steps of 2⁻¹⁰ from 1 to 2.
    [InlineData("1e400", "1.0265e403", 1026.0)]
    [InlineData("1e400", "1.0255e403", 1024.0)]
    [InlineData("-1e-400", "1.0245e-397", -1026.0)]
    [InlineData("1e400", "1.02550000000000000000000001e403", 1025.0)]
    [InlineData("1e-400", "1.02649999999999999999999999e-397", 1025.0)]
    [InlineData("1e308", "2.00048828125e308", 1.0)]
    [InlineData("1e308", "2.0004882812500000000000000001e308", 1.0009765625)]
    public void RelativeChange_OutsideTheRangeOfADoubleAndNextToAHalfwayPoint_RoundsOnce(
        string earlier, string later, double expected)
    {
        var series = CreateCustom(ParseNumber<Decimal128>(earlier), ParseNumber<Decimal128>(later));

        Assert.Equal((Half)expected, series.RelativeChange<Decimal128, Half>(1)[1]);
    }

    [Theory]
    // The change is 1 + 2⁻²⁴, which is halfway from 1 to the next float, or just above it.
    [InlineData("1e308", "2.000000059604644775390625e308", 1.0f)]
    [InlineData("1e308", "2.000000059604644775390625001e308", 1.00000012f)]
    [InlineData("1e400", "2.000000059604644775390625e400", 1.0f)]
    [InlineData("1e400", "2.000000059604644775390625001e400", 1.00000012f)]
    public void RelativeChange_OutsideTheRangeOfADoubleAndNextToAHalfwayPointOfFloat_RoundsOnce(
        string earlier, string later, float expected)
    {
        var series = CreateCustom(ParseNumber<Decimal128>(earlier), ParseNumber<Decimal128>(later));

        Assert.Equal(expected, series.RelativeChange<Decimal128, float>(1)[1]);
    }

    [Fact]
    public void RelativeChange_NextToAHalfwayPointOfASubnormalDouble_RoundsOnce()
    {
        // From 2ⁿ, a change of one is 2⁻ⁿ. The smallest double is 2⁻¹⁰⁷⁴, and half of it rounds to the even zero.
        Check(BigInteger.One << 1075, 1, 0);
        Check((BigInteger.One << 1075) - 1, 1, double.Epsilon);
        Check((BigInteger.One << 1075) - 1, -1, -double.Epsilon);
        Check((BigInteger.One << 1075) + 1, 1, 0);
        Check(BigInteger.One << 1075, 3, 2 * double.Epsilon);
        Check((BigInteger.One << 1075) + 1, 3, double.Epsilon);
        Check(BigInteger.One << 3000, 1, 0);

        // The smallest normal double is 2⁻¹⁰²². The changes are halfway from it to the double below, and just less.
        const double SmallestNormal = 2.2250738585072014e-308;
        Check(BigInteger.One << 1075, (BigInteger.One << 53) - 1, SmallestNormal);
        Check((BigInteger.One << 1075) + 1, (BigInteger.One << 53) - 1, double.BitDecrement(SmallestNormal));

        static void Check(BigInteger earlier, BigInteger difference, double expected)
        {
            Assert.Equal(expected, CreateCustom(earlier, earlier + difference).RelativeChange<BigInteger, double>(1)[1]);
            Assert.Equal(-expected, CreateCustom(-earlier, difference - earlier).RelativeChange<BigInteger, double>(1)[1]);
        }
    }

    [Theory]
    [InlineData("0", "1e-400", double.PositiveInfinity)]
    [InlineData("0", "-1e-400", double.NegativeInfinity)]
    [InlineData("0", "1e400", double.PositiveInfinity)]
    [InlineData("0", "0", Missing)]
    [InlineData("Infinity", "1e400", -1.0)]
    [InlineData("-Infinity", "1e400", -1.0)]
    [InlineData("Infinity", "1e-400", -1.0)]
    [InlineData("1e400", "Infinity", double.PositiveInfinity)]
    [InlineData("1e400", "-Infinity", double.NegativeInfinity)]
    [InlineData("-1e400", "Infinity", double.NegativeInfinity)]
    [InlineData("-1e-400", "Infinity", double.NegativeInfinity)]
    [InlineData("Infinity", "Infinity", Missing)]
    [InlineData("Infinity", "-Infinity", Missing)]
    [InlineData("1e400", "NaN", Missing)]
    [InlineData("NaN", "1e-400", Missing)]
    public void RelativeChange_BetweenAZeroInfiniteOrMissingValueAndOneOutsideTheRangeOfADouble_FollowsTheDefinition(
        string earlier, string later, double expected)
    {
        AssertRelativeChange<Decimal128>(earlier, later, expected);
        AssertRelativeChange<NaFloat<Decimal128>>(earlier, later, expected);
    }

    private static void AssertRelativeChange<T>(string earlier, string later, double expected)
        where T : struct, INumberBase<T>
    {
        var series = CreateCustom(ParseNumber<T>(earlier), ParseNumber<T>(later));

        Assert.Equal([Missing, expected], series.RelativeChange<T, double>(1).ToArray());
        Assert.Equal([float.NaN, (float)expected], series.RelativeChange<T, float>(1).ToArray());
        Assert.Equal([Half.NaN, (Half)expected], series.RelativeChange<T, Half>(1).ToArray());
    }

    [Fact]
    public void RelativeChange_FromADecimalZeroWithAHiddenSign_HasTheSignOfTheChange()
    {
        // A refund and then the same charge. The compiler would give a constant sum no sign.
        decimal[] amounts = [-10.50m, 10.50m];
        var zero = amounts.Sum();
        Assert.True(decimal.IsNegative(zero));

        var change = Series.Create([zero, 5m, zero, -5m, zero, 0m]).RelativeChange<decimal, double>(1);

        Assert.Equal(
            [Missing, double.PositiveInfinity, -1, double.NegativeInfinity, -1, Missing], change.ToArray());
    }

    [Fact]
    public void Changes_WithoutAChange_HaveNoMinusSign()
    {
        AssertPositiveZero(Series.Create([-5.0, -5]).RelativeChange(1)[1]);
        AssertPositiveZero(Series.Create([-5, -5]).RelativeChange<int, double>(1)[1]);
        AssertPositiveZero(Series.Create([-5m, -5m]).Difference<decimal, double>(1)[1]);
        AssertPositiveZero(Series.Create([5.0m, 5.00m]).Difference<decimal, double>(1)[1]);
        AssertPositiveZero(Series.Create([5.0m, 5.00m]).RelativeChange<decimal, double>(1)[1]);

        // The change is too small for Half, so it becomes zero in the last step.
        AssertPositiveZero((double)Series.Create([1, 1 - 1e-9]).RelativeChange<double, Half>(1)[1]);

        static void AssertPositiveZero(double value)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(0.0), BitConverter.DoubleToInt64Bits(value));
        }
    }

    [Fact]
    public void Changes_InvolvingANarrowType_RoundOnce()
    {
        // The values are more than a factor of two apart, or differ in sign, so a subtraction in the narrow type rounds.
        Assert.Equal([float.NaN, 6], Series.Create([0.1f, 0.7f]).RelativeChange(1).ToArray());
        Assert.Equal((Half)(-8), Series.Create([(Half)(-0.1), (Half)0.7]).RelativeChange(1)[1]);
        Assert.Equal(99_999_999, Series.Create([1f, 1e8f]).Difference<float, double>(1)[1]);
        Assert.Equal(4095, Series.Create([(Half)1, (Half)4096]).Difference<Half, double>(1)[1]);
        Assert.Equal(16_777_218, Series.Create([-1, 16_777_217]).Difference<int, float>(1)[1]);
        Assert.Equal(1, Series.Create([16_777_216, 16_777_217]).Difference<int, float>(1)[1]);
    }

    [Fact]
    public void Changes_InTheCallersOwnSeriesOfDecimal32_RoundOnlyToADouble()
    {
        // The first two are close together, and the type itself cannot hold the difference between the last two.
        var values = new[] { (1_000_001, -7), (1_000_004, -7), (1_000_001, 0) };
        Check<Decimal32>();
        Check<NaFloat<Decimal32>>();

        void Check<T>()
            where T : struct, INumberBase<T>
        {
            var series = CreateCustom(Array.ConvertAll(values, v => ParseDecimal<T>(v.Item1, v.Item2)));
            Assert.Equal([Missing, 3e-7, 1_000_000.8999996], series.Difference<T, double>(1).ToArray());
        }
    }

    [Fact]
    public void Changes_InTheCallersOwnSeriesOfDecimalFloatingPoint_RoundOnceToANarrowType()
    {
        Check<Decimal32>();
        Check<Decimal64>();
        Check<Decimal128>();
        Check<NaFloat<Decimal32>>();
        Check<NaFloat<Decimal64>>();
        Check<NaFloat<Decimal128>>();

        static void Check<T>()
            where T : struct, INumberBase<T>
        {
            // Half holds only the whole numbers here, and rounds halfway to the even one.
            CheckDifference<T>((5_232_628, -1), (5_242_883, -1), 1026);
            CheckDifference<T>((0, 0), (10_255, -1), 1026);
            CheckDifference<T>((0, 0), (-10_265, -1), -1026);
            CheckRatio<T>((2, -30), (2_053, -30), 1026);
            CheckRatio<T>((-2, 30), (-2_055, 30), 1026);
        }

        static void CheckDifference<T>((int Digits, int Exponent) earlier, (int Digits, int Exponent) later, int expected)
            where T : struct, INumberBase<T>
        {
            Assert.Equal((Half)expected, CreatePair<T>(earlier, later).Difference<T, Half>(1)[1]);
        }

        static void CheckRatio<T>((int Digits, int Exponent) earlier, (int Digits, int Exponent) later, int expected)
            where T : struct, INumberBase<T>
        {
            Assert.Equal((Half)expected, CreatePair<T>(earlier, later).RelativeChange<T, Half>(1)[1]);
        }

        static IReadOnlySeries<T> CreatePair<T>((int Digits, int Exponent) earlier, (int Digits, int Exponent) later)
            where T : struct, INumberBase<T>
        {
            return CreateCustom(
                ParseDecimal<T>(earlier.Digits, earlier.Exponent), ParseDecimal<T>(later.Digits, later.Exponent));
        }
    }

    [Theory]
    // Half of Half.Epsilon is 2⁻²⁵, and 65520 is halfway from Half.MaxValue to the next power of two.
    [InlineData("1", "1.0000000298023223876953125001", 5.9604644775390625e-8)]
    [InlineData("1", "1.0000000298023223876953125", 0.0)]
    [InlineData("1", "1.0000000298023223876953124999", 0.0)]
    [InlineData("1", "65520.999999999999", 65504.0)]
    [InlineData("1", "65521", double.PositiveInfinity)]
    [InlineData("1", "-65518.999999999999", -65504.0)]
    [InlineData("-1", "0.00048828125000000000001", 1.0009765625)]
    [InlineData("-1", "0.00048828125", 1.0)]
    public void Changes_NextToAHalfwayPoint_RoundTheExactChangeOnce(string earlier, string later, double expected)
    {
        Check<decimal>(values => Series.Create(values));
        Check<Decimal128>(CreateCustom);
        Check<NaFloat<Decimal128>>(CreateCustom);

        void Check<T>(Func<T[], IReadOnlySeries<T>> create)
            where T : struct, INumberBase<T>
        {
            var series = create(
                Array.ConvertAll([earlier, later], v => T.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture)));
            var sign = double.CreateChecked(series[0]);

            // The earlier value is 1 or -1, so the relative change is the difference or its negative.
            Assert.Equal((Half)expected, series.Difference<T, Half>(1)[1]);
            Assert.Equal((Half)(expected * sign), series.RelativeChange<T, Half>(1)[1]);
            Assert.Equal((Half)expected, (Half)series.Difference<T, NaFloat<Half>>(1)[1]);
        }
    }

    [Fact]
    public void Changes_OfLargeIntegersNextToAHalfwayPoint_RoundOnce()
    {
        // Floats near 2⁶¹ are 2³⁸ apart. One more than halfway between two of them rounds up.
        const long Halfway = (1L << 61) + (1L << 37);
        const float Above = (1L << 61) + (1L << 38);

        Assert.Equal(Above, Series.Create([0L, Halfway + 1]).Difference<long, float>(1)[1]);
        Assert.Equal(1L << 61, Series.Create([0L, Halfway]).Difference<long, float>(1)[1]);
        Assert.Equal(Above, Series.Create([-1L, Halfway]).Difference<long, float>(1)[1]);
        Assert.Equal(-Above, Series.Create([Halfway, -1L]).Difference<long, float>(1)[1]);
        Assert.Equal(Above, Series.Create([1L, Halfway + 2]).RelativeChange<long, float>(1)[1]);
        Assert.Equal(-Above, Series.Create(new NaInt<Int128>[] { (Int128)Halfway + 1, Int128.Zero }).Difference<NaInt<Int128>, float>(1)[1]);
    }

    [Fact]
    public void RelativeChange_OfDoublesNextToAHalfwayPoint_RoundsOnce()
    {
        // The change is 1 + 2⁻²⁴ + 2⁻⁷⁰, which a double rounds to halfway between two floats.
        var series = Series.Create([-1.0, Math.ScaleB(1, -24) + Math.ScaleB(1, -70)]);

        Assert.Equal(float.BitIncrement(1), series.Difference<double, float>(1)[1]);
        Assert.Equal(-float.BitIncrement(1), series.RelativeChange<double, float>(1)[1]);
    }

    [Theory]
    // Half counts in ones from 1024 to 2048. A change that ends in .5 rounds to the even neighbor.
    [InlineData("1", "1025.5", 1024.0, 1024.0)]
    [InlineData("-1", "1025.5", 1026.0, -1026.0)]
    // A double holds none of these fractions.
    [InlineData("0.1", "1025.6", 1026.0, 10256.0)]
    [InlineData("-0.1", "1025.4", 1026.0, -10256.0)]
    [InlineData("0.4", "410.6", 410.25, 1026.0)]
    // Just below 1025.5 and just above 1024.5, by less than a double can show.
    [InlineData("1e-90", "1025.5", 1025.0, double.PositiveInfinity)]
    [InlineData("-1e-90", "1024.5", 1025.0, double.NegativeInfinity)]
    // The values are close, so rounding them to double moves the relative change, 2051 / 2²², away from halfway.
    [InlineData("41.94304", "41.96355", 0.0205078125, 2052.0 / (1 << 22))]
    public void Changes_OfDecimalFloatingPointValuesNextToAHalfwayPoint_RoundOnce(
        string earlier, string later, double difference, double relativeChange)
    {
        Check<Decimal32>();
        Check<Decimal64>();
        Check<Decimal128>();
        Check<NaFloat<Decimal32>>();
        Check<NaFloat<Decimal64>>();
        Check<NaFloat<Decimal128>>();

        void Check<T>()
            where T : struct, INumberBase<T>
        {
            var series = CreateCustom(ParseNumber<T>(earlier), ParseNumber<T>(later));

            Assert.Equal([Half.NaN, (Half)difference], series.Difference<T, Half>(1).ToArray());
            Assert.Equal((Half)difference, (Half)series.Difference<T, NaFloat<Half>>(1)[1]);
            Assert.Equal([Half.NaN, (Half)relativeChange], series.RelativeChange<T, Half>(1).ToArray());
        }
    }

    [Fact]
    public void Changes_OfDecimalFloatingPointValues_RoundOnceToFloat()
    {
        // Floats near 2²⁶ are 8 apart, and 67108900 is halfway between two of them. The lower one is even.
        const float Below = 67_108_896;
        const float Above = 67_108_904;

        CheckDifference<Decimal32>("0", "67108900", Below);
        CheckDifference<NaFloat<Decimal32>>("0", "67108900", Below);
        CheckDifference<Decimal32>("-1e-90", "67108900", Above);
        CheckDifference<NaFloat<Decimal32>>("-1e-90", "67108900", Above);

        CheckBoth<Decimal64>("67108901", Below);
        CheckBoth<NaFloat<Decimal64>>("67108901", Below);
        CheckBoth<Decimal64>("67108901.00000001", Above);
        CheckBoth<NaFloat<Decimal64>>("67108901.00000001", Above);
        CheckBoth<Decimal128>("67108901.00000000000000000000000001", Above);
        CheckBoth<NaFloat<Decimal128>>("67108901.00000000000000000000000001", Above);
        CheckBoth<Decimal128>("67108900.99999999999999999999999999", Below);

        static void CheckDifference<T>(string earlier, string later, float expected)
            where T : struct, INumberBase<T>
        {
            var series = CreateCustom(ParseNumber<T>(earlier), ParseNumber<T>(later));
            Assert.Equal(expected, series.Difference<T, float>(1)[1]);
            Assert.Equal(expected, (float)series.Difference<T, NaFloat<float>>(1)[1]);
        }

        // From one, the relative change is the difference.
        static void CheckBoth<T>(string later, float expected)
            where T : struct, INumberBase<T>
        {
            CheckDifference<T>("1", later, expected);
            Assert.Equal(expected, CreateCustom(T.One, ParseNumber<T>(later)).RelativeChange<T, float>(1)[1]);
        }
    }

    [Fact]
    public void RelativeChange_WithADifferenceTooSmallForADouble_KeepsItsDigits()
    {
        // The values are normal doubles, but the smallest double is about 4.9e-324. It cannot hold the first difference,
        // 4e-325, and holds one digit of the second, 4e-323.
        Check<Decimal128>("4e-308", "4.00000000000000004e-308", 1e-17f);
        Check<NaFloat<Decimal128>>("4e-308", "4.00000000000000004e-308", 1e-17f);
        Check<Decimal64>("4e-308", "4.000000000000004e-308", 1e-15f);
        Check<NaFloat<Decimal64>>("4e-308", "4.000000000000004e-308", 1e-15f);

        static void Check<T>(string low, string high, float expected)
            where T : struct, INumberBase<T>
        {
            var (from, to) = (ParseNumber<T>(low), ParseNumber<T>(high));
            var series = CreateCustom(from, to, from, from, -to, -from);

            // The higher value is so close to the lower one that dividing by it gives the same float.
            Assert.Equal(
                [float.NaN, expected, -expected, 0, -2, -expected], series.RelativeChange<T, float>(1).ToArray());
        }
    }

    [Fact]
    public void Changes_OfAnotherBinaryType_RoundOnce()
    {
        // This is small enough that a double cannot show it beside 1025.5, and a 32-bit NFloat holds it.
        const double Tiny = 1.0 / (1L << 60);

        Check<NFloat>((NFloat)Tiny, (NFloat)1025.5);
        Check<NaFloat<NFloat>>((NFloat)Tiny, (NFloat)1025.5);
        Check<Complex>(Tiny, 1025.5);
        Check<Complex>(new(Tiny, 1), new(1025.5, 1));
        Check<OneWayNumber<double, double>>(new(Tiny), new(1025.5));

        static void Check<T>(T earlier, T later)
            where T : struct, INumberBase<T>
        {
            // Just below halfway, although the nearest double is the halfway point.
            Assert.Equal((Half)1025, CreateCustom(earlier, later).Difference<T, Half>(1)[1]);
        }

        // The change is just above halfway, as for doubles above.
        var above = Math.ScaleB(1, -24) + Math.ScaleB(1, -70);
        CheckRatio<Complex>(-1, above);
        CheckRatio<OneWayNumber<double, double>>(new(-1), new(above));

        static void CheckRatio<T>(T earlier, T later)
            where T : struct, INumberBase<T>
        {
            Assert.Equal(-float.BitIncrement(1), CreateCustom(earlier, later).RelativeChange<T, float>(1)[1]);
        }
    }

    [Fact]
    public void Changes_OfDecimalFractionsInTheCallersOwnType_RoundToDoubleFirst()
    {
        // The first type does not convert to BigInteger, and the conversion of the second drops the fraction.
        Check(v => new OneWayNumber<decimal, double>(v));
        Check(v => new OneWayNumber<decimal, BigInteger>(v));

        static void Check<T>(Func<decimal, T> create)
            where T : struct, INumberBase<T>
        {
            CheckDifference(0m, 1025.5m, 1026);

            // Between the nearest doubles of the two values, the difference is slightly below 1025.5.
            CheckDifference(0.1m, 1025.6m, 1026);

            // Both values have the same nearest double.
            CheckDifference(1e20m, 1e20m + 1025.5m, 1026);

            // The exact difference rounds to 1025, but its nearest double is the halfway point.
            CheckDifference(0m, 1024.5000000000000000001m, 1024);

            Assert.Equal((Half)(-1026), CreateCustom(create(-1m), create(1025.5m)).RelativeChange<T, Half>(1)[1]);

            void CheckDifference(decimal earlier, decimal later, int expected)
            {
                Assert.Equal((Half)expected, CreateCustom(create(earlier), create(later)).Difference<T, Half>(1)[1]);
            }
        }
    }

    [Fact]
    public void Changes_OfWholeNumbersInTheCallersOwnType_RoundOnceIfTheyConvertToBigInteger()
    {
        // One more than halfway between two floats, as for large integers above.
        const long Halfway = (1L << 61) + (1L << 37);
        const float Above = (1L << 61) + (1L << 38);

        var integers = CreateCustom<OneWayNumber<BigInteger, BigInteger>>(new(-1), new(Halfway));
        var decimals = CreateCustom<OneWayNumber<decimal, BigInteger>>(new(-1), new(Halfway));

        Assert.Equal(Above, integers.Difference<OneWayNumber<BigInteger, BigInteger>, float>(1)[1]);
        Assert.Equal(-Above, integers.RelativeChange<OneWayNumber<BigInteger, BigInteger>, float>(1)[1]);
        Assert.Equal(Above, decimals.Difference<OneWayNumber<decimal, BigInteger>, float>(1)[1]);
        Assert.Equal(-Above, decimals.RelativeChange<OneWayNumber<decimal, BigInteger>, float>(1)[1]);

        // Without that conversion, a value is rounded to double first. That gives the halfway point, and then the even
        // float below it.
        var rounded = CreateCustom<OneWayNumber<BigInteger, double>>(new(0), new(Halfway + 1));
        Assert.Equal(1L << 61, rounded.Difference<OneWayNumber<BigInteger, double>, float>(1)[1]);

        // Here both values have the same nearest double. The difference is halfway between 2048 and 2050.
        var large = BigInteger.One << 100;
        var close = CreateCustom<OneWayNumber<BigInteger, double>>(new(large), new(large + 2049));
        Assert.Equal((Half)2048, close.Difference<OneWayNumber<BigInteger, double>, Half>(1)[1]);
    }

    [Fact]
    public void Changes_ToATypeWithoutAMissingValue_ThrowBeforeAllocatingTheResult()
    {
        var series = Series.Create(new decimal[100_000]);

        // The result would take 1.6 MB. The exception and its message take far less.
        AssertAllocatesLittle(() => series.Lag(1));
        AssertAllocatesLittle(() => series.Difference(1));

        static void AssertAllocatesLittle(Func<object> change)
        {
            _ = Assert.Throws<OverflowException>(change);
            var start = AllocationCounter.Start();
            _ = Assert.Throws<OverflowException>(change);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 200_000);
        }
    }

    [Fact]
    public void Changes_BetweenLargeValuesOfOppositeSign_DoNotWrap()
    {
        var integers = Series.Create([-2_000_000_000, 2_000_000_000, -2_000_000_000]);
        var longs = Series.Create([-(1L << 62), 1L << 62]);
        var decimals = Series.Create([decimal.MinValue, decimal.MaxValue]);

        Assert.Equal([Missing, 4e9, -4e9], integers.Difference<int, double>(1).ToArray());
        Assert.Equal([Missing, -2, -2], integers.RelativeChange<int, double>(1).ToArray());
        Assert.Equal([Missing, Math.ScaleB(1, 63)], longs.Difference<long, double>(1).ToArray());
        Assert.Equal([Missing, -2], decimals.RelativeChange<decimal, double>(1).ToArray());
    }

    [Fact]
    public void Changes_ToAnIntegerType_DropTheFractionOfEachValueFirst()
    {
        var series = Series.Create([10.95m, 11.05m]);

        Assert.Equal([NaInt<int>.Na, 10], series.Lag<decimal, NaInt<int>>(1).ToArray());
        Assert.Equal([NaInt<int>.Na, 1], series.Difference<decimal, NaInt<int>>(1).ToArray());
    }

    [Fact]
    public void Changes_OutsideTheRangeOfAFloatingPointResult_AreInfinite()
    {
        var series = Series.Create([1e300, 1.0]);

        Assert.Equal([float.NaN, float.PositiveInfinity], series.Lag<double, float>(1).ToArray());
        Assert.Equal([float.NaN, float.NegativeInfinity], series.Difference<double, float>(1).ToArray());
        _ = Assert.Throws<OverflowException>(() => series.Lag<double, NaInt<int>>(1));
    }

    [Fact]
    public void ResultType_ThatASeriesCannotHold_ThrowsArgumentException()
    {
        var x = Series.Create([1.0, 2]);

        // Without an early check, the first three would report a missing value that the type cannot hold.
        _ = Assert.Throws<ArgumentException>(() => x.Lag<double, BigInteger>(1));
        _ = Assert.Throws<ArgumentException>(() => x.Difference<double, BigInteger>(1));
        _ = Assert.Throws<ArgumentException>(() => x.RelativeChange<double, Decimal128>(1));
        _ = Assert.Throws<ArgumentException>(() => x.RollingVariance<double, NFloat>(2));
        _ = Assert.Throws<ArgumentException>(() => x.RollingCorrelation<double, double, NFloat>(x, 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Changes_WithoutAPositiveNumberOfRows_Throw(int rows)
    {
        var series = Series.Create([1.0, 2]);

        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(rows), () => series.Lag(rows));
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(rows), () => series.Difference(rows));
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(rows), () => series.RelativeChange(rows));
    }

    // -------- Rolling statistics --------

    [Fact]
    public void Rolling_KeepsTheLengthAndName()
    {
        var x = Series.Create([1.0, 2, 4, 8], "x");
        var y = Series.Create([-1.0, -2, -4, -8], "y");

        var variance = x.RollingVariance(2);
        var correlation = x.RollingCorrelation(y, 2);

        Assert.Equal("x", variance.Name);
        Assert.Equal("x", correlation.Name);
        Assert.Equal([Missing, 0.5, 2, 8], variance.ToArray());
        Assert.Equal([Missing, -1, -1, -1], correlation.ToArray());
        Assert.All(x.RollingVariance(5).ToArray(), v => Assert.True(double.IsNaN(v)));
        Assert.All(x.RollingCorrelation(y, int.MaxValue).ToArray(), v => Assert.True(double.IsNaN(v)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(40)]
    public void Rolling_EqualsTheStatisticOfEachWindow(int window)
    {
        double[] x = [.. Enumerable.Range(0, 40).Select(i => 100 + (10 * Math.Sin(i)))];
        double[] y = [.. Enumerable.Range(0, 40).Select(i => i + (5 * Math.Cos(3 * i)))];

        var variance = Series.Create(x).RollingVariance(window);
        var correlation = Series.Create(x).RollingCorrelation(Series.Create(y), window);

        for (var row = window - 1; row < x.Length; row++)
        {
            var rows = (row - window + 1)..(row + 1);
            Assert.Equal(SpanPrimitives.Variance<double>(x.AsSpan(rows)), variance[row]);
            Assert.Equal(SpanPrimitives.PearsonCorrelation<double>(x.AsSpan(rows), y.AsSpan(rows)), correlation[row]);
        }
    }

    [Fact]
    public void Rolling_AfterALargeValueLeaves_HasNoErrorLeft()
    {
        var x = Series.Create([1e17, 1, 2, 3, 4]);

        Assert.Equal([1, 1], x.RollingVariance(3).ToArray()[3..]);
        Assert.Equal([1.0, 1.0], x.RollingCorrelation(x, 3).ToArray()[3..]);
    }

    [Fact]
    public void Rolling_WithAMissingInfiniteOrConstantWindow_FollowsTheWholeSampleRules()
    {
        var x = Series.Create([1, Missing, 2, 2, 5, double.PositiveInfinity, 1, 3]);
        var y = Series.Create([1.0, 2, 3, 4, 5, 6, 7, 8]);

        Assert.Equal([Missing, Missing, Missing, 0, 4.5, Missing, Missing, 2], x.RollingVariance(2).ToArray());
        Assert.Equal([Missing, Missing, Missing, Missing, 1, Missing, Missing, 1], x.RollingCorrelation(y, 2).ToArray());
    }

    [Fact]
    public void Rolling_OfOtherTypes_TakesAResultType()
    {
        var decimals = Series.Create([1m, 2m, 4m]);
        var integers = Series.Create(new NaInt<int>[] { 3, 2, NaInt<int>.Na });

        Assert.Equal([Missing, 0.5, 2], decimals.RollingVariance<decimal, double>(2).ToArray());
        Assert.Equal([Missing, 0.5, Missing], integers.RollingVariance<NaInt<int>, double>(2).ToArray());
        Assert.Equal(
            [Missing, -1, Missing], decimals.RollingCorrelation<decimal, NaInt<int>, double>(integers, 2).ToArray());
    }

    [Fact]
    public void Rolling_WithInvalidArguments_Throws()
    {
        var x = Series.Create([1.0, 2, 3]);

        _ = Assert.Throws<ArgumentOutOfRangeException>("window", () => x.RollingVariance(1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("window", () => x.RollingCorrelation(x, 0));
        _ = Assert.Throws<NumericsArgumentException>(() => x.RollingCorrelation(Series.Create([1.0, 2]), 2));
        _ = Assert.Throws<ArgumentNullException>("series", () => ((Series<double>)null!).Lag(1));
        _ = Assert.Throws<ArgumentNullException>("series", () => ((Series<double>)null!).RollingVariance(2));
        _ = Assert.Throws<ArgumentNullException>("y", () => x.RollingCorrelation(null!, 2));
    }

    [Fact]
    public void Rolling_IntoASpan_WritesOnlyItsResults()
    {
        double[] x = [1, 3, 7, 4];
        int[] y = [2, 1, 1, 5];
        var single = new float[5];
        single[^1] = 9;

        SpanPrimitives.RollingVariance(x, 2, single);
        Assert.Equal([float.NaN, 2, 8, 4.5f, 9], single);
        SpanPrimitives.RollingCorrelation(x, y, 2, single);
        Assert.Equal([float.NaN, -1, float.NaN, -1, 9], single);
        SpanPrimitives.RollingVariance(x, 9, single);
        Assert.Equal([float.NaN, float.NaN, float.NaN, float.NaN, 9], single);
        SpanPrimitives.RollingVariance(ReadOnlySpan<double>.Empty, 2, Span<double>.Empty);
    }

    [Fact]
    public void Rolling_InPlace_ReadsEveryWindowFirst()
    {
        double[] x = [1, 3, 7, 4, 4.5, -2];
        double[] y = [2, 1, 1, 5, 0, 3];
        var correlation = new double[x.Length];
        SpanPrimitives.RollingCorrelation(x, y, 3, correlation);

        var (first, second) = ((double[])x.Clone(), (double[])y.Clone());
        SpanPrimitives.RollingCorrelation(first, y, 3, first);
        SpanPrimitives.RollingCorrelation(x, second, 3, second);
        Assert.Equal(correlation, first);
        Assert.Equal(correlation, second);

        var variance = Series.Create(x).RollingVariance(3).ToArray();
        SpanPrimitives.RollingVariance(x, 3, x);
        Assert.Equal(variance, x);
    }

    [Fact]
    public void Rolling_IntoAShortOrOverlappingSpan_ThrowsAndWritesNothing()
    {
        double[] x = [1, 3, 7, 4, 9];
        var original = (double[])x.Clone();

        AssertRejected(() => SpanPrimitives.RollingVariance(x, 2, new double[4]));
        AssertRejected(() => SpanPrimitives.RollingVariance(x.AsSpan(0, 4), 2, x.AsSpan(1)));
        AssertRejected(() => SpanPrimitives.RollingVariance(x.AsSpan(1), 2, x));
        AssertRejected(() => SpanPrimitives.RollingCorrelation(new int[4], x.AsSpan(1), 2, x));
        AssertRejected(() => SpanPrimitives.RollingCorrelation(x.AsSpan(1), new int[4], 2, x));
        AssertRejected(() => SpanPrimitives.RollingVariance(SpanViews.As<double, long>(x), 2, x));
        Assert.Equal(original, x);

        // The results may start where the values end, or end before the values start.
        SpanPrimitives.RollingVariance(x.AsSpan(0, 2), 2, x.AsSpan(2));
        Assert.Equal([1, 3, Missing, 2, 9], x);
        SpanPrimitives.RollingVariance(x.AsSpan(3), 2, x);
        Assert.Equal([Missing, 24.5, Missing, 2, 9], x);

        _ = Assert.Throws<ArgumentOutOfRangeException>("window",
            () => SpanPrimitives.RollingVariance(x, 1, x));
        _ = Assert.Throws<ArgumentOutOfRangeException>("window",
            () => SpanPrimitives.RollingCorrelation(x, x, 1, x));
        _ = Assert.Throws<NumericsArgumentException>(
            () => SpanPrimitives.RollingCorrelation(x, x.AsSpan(1), 2, new double[5]));

        static void AssertRejected(Action write) => _ = Assert.Throws<NumericsArgumentException>("destination", write);
    }

    [Fact]
    public void Rolling_IntoASpan_DoesNotAllocate()
    {
        double[] x = [.. Enumerable.Range(0, 100).Select(i => 100 + (10 * Math.Sin(i)))];
        var result = new double[x.Length];
        Write();
        var start = AllocationCounter.Start();
        Write();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);

        void Write()
        {
            SpanPrimitives.RollingVariance(x, 20, result);
            SpanPrimitives.RollingCorrelation(x, result, 20, result);
        }
    }

    // Series does not support every number type, but the caller's own series can hold any.
    private static CoverageJsonCustomSeries<T> CreateCustom<T>(params T[] values)
        where T : struct, INumberBase<T>
    {
        return new(SeriesDataType.NaFloat64, isNumeric: true, isNullable: true, values);
    }

    private static T ParseNumber<T>(string text)
        where T : struct, INumberBase<T>
    {
        return T.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
