// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Plot.Tests;

public class ExactNumberTests
{
    // Values where a conversion is most likely to go wrong: zero, neighbors, subnormals, powers of two and the ends.
    private static readonly double[] _doubles =
    [
        0, 1, -1, 0.1, -2.5, 1.0 / 3, 1e23, Math.PI, 1L << 53, (1L << 53) - 1, 4.35,
        double.Epsilon, 3 * double.Epsilon, -double.Epsilon,
        BitConverter.Int64BitsToDouble(0x000F_FFFF_FFFF_FFFF), BitConverter.Int64BitsToDouble(0x0010_0000_0000_0000),
        BitConverter.Int64BitsToDouble(0x0010_0000_0000_0001), Math.BitDecrement(1), Math.BitIncrement(1),
        double.MaxValue, double.MinValue, Math.BitDecrement(double.MaxValue),
    ];

    [Fact]
    public void EveryDoubleComesBackUnchanged()
    {
        Assert.All(_doubles, value => Assert.Equal(value, ExactNumber.FromDouble(value).ToDouble()));

        // Random bits cover every exponent.
        var random = new Philox(122);
        for (var i = 0; i < 2000; i++)
        {
            var value = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            if (double.IsFinite(value))
            {
                Assert.Equal(value, ExactNumber.FromDouble(value).ToDouble());
            }
        }
    }

    [Fact]
    public void InterpolatedRootsMeetExactlyAtPowersOfTwo()
    {
        var reference = ExactNumber.FromInteger(7) / ExactNumber.FromInteger(3);
        var two = ExactNumber.FromInteger(2);
        foreach (var exponent in new[] { -800, -53, -1, 0, 1, 53, 800 })
        {
            // The squares at both extremes are outside the normal range of a double.
            var root = ExactNumber.FromDouble(Math.ScaleB(1, exponent));
            var below = ExactNumber.FromDouble(Math.BitDecrement(root.ToDouble()));
            var above = ExactNumber.FromDouble(Math.BitIncrement(root.ToDouble()));
            Check(below, root);
            Check(root, above);
        }

        void Check(ExactNumber first, ExactNumber last)
        {
            var start = reference * first * first;
            var end = reference * last * last;
            Assert.Equal(first, start.RootRatio(reference));
            Assert.Equal(last, end.RootRatio(reference));
            Assert.Equal((first + last) / two, ((start + end) / two).RootRatio(reference));
        }
    }

    [Fact]
    public void ToDoubleRoundsOnceWithTiesToEven()
    {
        // The parser of .NET rounds decimal text of any length correctly, so it is an independent check.
        var random = new Philox(122);
        for (var i = 0; i < 2000; i++)
        {
            var first = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            var second = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            if (!double.IsFinite(first) || !double.IsFinite(second))
            {
                continue;
            }

            var product = ExactNumber.FromDouble(first) * ExactNumber.FromDouble(second);
            Assert.Equal(double.Parse(product.ToString(), CultureInfo.InvariantCulture), product.ToDouble());
        }

        // 2⁵³ + 1 is halfway between two doubles, and so is 2⁵³ + 3.
        BigInteger limit = 1L << 53;
        Assert.Equal((double)(1L << 53), ExactNumber.FromInteger(limit + 1).ToDouble());
        Assert.Equal((1L << 53) + 4.0, ExactNumber.FromInteger(limit + 3).ToDouble());
        Assert.Equal((1L << 53) + 2.0, (ExactNumber.FromInteger(limit + 1) + ExactNumber.FromDouble(double.Epsilon)).ToDouble());

        // Half of the smallest subnormal is a tie with zero.
        var epsilon = ExactNumber.FromDouble(double.Epsilon);
        Assert.Equal(0.0, (epsilon * ExactNumber.FromDouble(0.5)).ToDouble());
        Assert.Equal(double.Epsilon, (epsilon * ExactNumber.FromDouble(0.75)).ToDouble());

        // A sum past the largest double.
        var largest = ExactNumber.FromDouble(double.MaxValue);
        Assert.Equal(double.PositiveInfinity, (largest + largest).ToDouble());
        Assert.Equal(double.NegativeInfinity, (ExactNumber.FromInteger(0) - largest - largest).ToDouble());
    }

    [Fact]
    public void ADecimalKeepsEveryDigit()
    {
        decimal[] values =
        [
            0, 1.50m, -0.1m, decimal.MaxValue, decimal.MinValue, 0.0000000000000000000000000001m, 1.0000000000000000000000000001m,
            4294967296.5m, 18446744073709551616.25m,
        ];

        Assert.All(values, value =>
            Assert.Equal(value.ToString("0.############################", CultureInfo.InvariantCulture), ExactNumber.FromDecimal(value).ToString()));
    }

    [Fact]
    public void EqualNumbersFromDifferentTypesAreEqual()
    {
        Assert.Equal(ExactNumber.FromInteger(5), ExactNumber.FromDecimal(5.00m));
        Assert.Equal(ExactNumber.FromDouble(0.5), ExactNumber.FromDecimal(0.5m));
        Assert.Equal(ExactNumber.FromInteger(0), ExactNumber.FromDouble(-0.0));

        // A double cannot hold a tenth. The nearest one is a little larger.
        Assert.Equal(1, ExactNumber.FromDouble(0.1).CompareTo(ExactNumber.FromDecimal(0.1m)));
        Assert.Equal("0.1000000000000000055511151231257827021181583404541015625", ExactNumber.FromDouble(0.1).ToString());
        Assert.Equal(-1, ExactNumber.FromDouble(1L << 53).CompareTo(ExactNumber.FromInteger((1L << 53) + 1)));
        Assert.Equal(-1, ExactNumber.FromInteger(-3).CompareTo(ExactNumber.FromInteger(-2)));
    }

    [Fact]
    public void DivisionKeepsAFractionWithNoLastDigit()
    {
        var third = ExactNumber.FromInteger(1) / ExactNumber.FromInteger(3);

        Assert.Equal(ExactNumber.FromInteger(1), third * ExactNumber.FromInteger(3));
        Assert.Equal(1.0 / 3, third.ToDouble());
        Assert.Equal("1/3", third.ToString());

        // The sign belongs to the numerator, or a comparison would go the wrong way.
        Assert.Equal(ExactNumber.FromDecimal(-0.5m), ExactNumber.FromInteger(1) / ExactNumber.FromInteger(-2));
        Assert.Equal(ExactNumber.FromDecimal(0.5m), ExactNumber.FromInteger(-1) / ExactNumber.FromInteger(-2));
        Assert.Throws<DivideByZeroException>(() => third / ExactNumber.FromInteger(0));
    }

    [Fact]
    public void FloorAndCeilingAreTheNearestIntegers()
    {
        AssertBetween(2, 3, 2.5m);
        AssertBetween(-3, -2, -2.5m);
        AssertBetween(0, 1, 0.0000000000000000000000000001m);
        AssertBetween(-1, 0, -0.0000000000000000000000000001m);
        AssertBetween(-4, -4, -4);
        AssertBetween(0, 0, 0);

        static void AssertBetween(int floor, int ceiling, decimal value)
        {
            Assert.Equal((floor, ceiling), (ExactNumber.FromDecimal(value).Floor(), ExactNumber.FromDecimal(value).Ceiling()));
        }
    }

    [Fact]
    public void APowerOfTenIsFoundByComparison()
    {
        var one = ExactNumber.FromInteger(1);
        for (var power = -330; power <= 330; power++)
        {
            var exact = ExactNumber.PowerOfTen(power);

            // Closer to one than any double is.
            var near = one + (ExactNumber.PowerOfTen(-400) * exact.TenthOfMagnitude());
            Assert.Equal(power, exact.FloorLog10());
            Assert.Equal(power, (exact * near).FloorLog10());
            Assert.Equal(power - 1, (exact / near).FloorLog10());
        }

        Assert.Equal("0.001", ExactNumber.PowerOfTen(-3).ToString());
        Assert.Equal("1000", ExactNumber.PowerOfTen(3).ToString());
    }

    [Fact]
    public void AShareHasTheSameBitsAsTheOperators()
    {
        var random = new Philox(123);
        for (var i = 0; i < 2000; i++)
        {
            var value = Next();
            var (start, end) = (Next(), Next());
            if (start.CompareTo(end) >= 0)
            {
                continue;
            }

            var expected = ((value - start) / (end - start)).ToDouble();
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(value.ToShare(start, end - start)));
        }

        ExactNumber Next()
        {
            var value = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            return random.NextDouble() < 0.5 || !double.IsFinite(value)
                ? ExactNumber.FromDecimal((decimal)random.NextDouble())
                : ExactNumber.FromDouble(value);
        }
    }

    [Fact]
    public void AnInfiniteNumberIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>("value", () => ExactNumber.FromDouble(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => ExactNumber.FromDouble(double.NaN));
    }

    [Fact]
    public void EveryNumberTypeIsReadExactly()
    {
        AssertReads("-128", sbyte.MinValue);
        AssertReads("255", byte.MaxValue);
        AssertReads("-32768", short.MinValue);
        AssertReads("65535", ushort.MaxValue);
        AssertReads("-2147483648", int.MinValue);
        AssertReads("4294967295", uint.MaxValue);
        AssertReads("9223372036854775807", long.MaxValue);
        AssertReads("18446744073709551615", ulong.MaxValue);
        AssertReads("-5", (nint)(-5));
        AssertReads("5", (nuint)5);
        AssertReads("170141183460469231731687303715884105727", Int128.MaxValue);
        AssertReads("340282366920938463463374607431768211455", UInt128.MaxValue);
        AssertReads("100000000000000000000000000000000000000000", BigInteger.Pow(10, 41));
        AssertReads("65504", Half.MaxValue);
        AssertReads("0.5", BFloat16.One / (BFloat16)2);
        AssertReads("0.100000001490116119384765625", 0.1f);
        AssertReads("0.25", 0.25);
        AssertReads("0.25", (System.Runtime.InteropServices.NFloat)0.25);
        AssertReads("0.1", 0.1m);
        AssertReads("9223372036854775806", NaInt<long>.MaxValue);
        AssertReads("0.25", new NaFloat<double>(0.25));

        // These support arithmetic but do not hold an amount.
        Assert.Null(NumberReader.Find<char>());
        Assert.Null(NumberReader.Find<DateTime64>());
        Assert.Null(NumberReader.Find<Complex>());

        static void AssertReads<T>(string expected, T value)
            where T : notnull
        {
            var reader = Assert.IsAssignableFrom<NumberReader<T>>(NumberReader.Find<T>());
            Assert.Equal(expected, reader.ToExact(value).ToString());
            Assert.True(reader.IsFinite(value));
        }
    }

    [Fact]
    public void AShortFormIsTheSameNumber()
    {
        AssertShort(true, true, 0);
        AssertShort(true, true, -1);
        AssertShort(true, true, (1L << 53) - 1);
        AssertShort(false, true, (1L << 53) + 1);
        AssertShort(false, true, long.MinValue);
        AssertShort(false, true, ulong.MaxValue);
        AssertShort(true, true, (Int128)12);
        AssertShort(false, false, Int128.MinValue);
        AssertShort(false, false, UInt128.MaxValue);
        AssertShort(true, true, new BigInteger(-12));
        AssertShort(false, false, BigInteger.Pow(10, 400));
        AssertShort(true, false, 0.1);
        AssertShort(true, false, -double.MaxValue);
        AssertShort(true, false, double.Epsilon);
        AssertShort(true, false, 0.1f);
        AssertShort(true, false, (Half)0.1);
        AssertShort(true, false, new NaFloat<double>(0.1));
        AssertShort(true, true, new NaInt<int>(7));
        AssertShort(false, true, 0.1m);
        AssertShort(false, true, -1.00m);
        AssertShort(false, true, -0.000000000001m);
        AssertShort(false, false, 0.0000000000001m);
        AssertShort(false, true, 0.0m);

        // These are the largest digits that a decimal holds, and one more, each without the decimal point.
        AssertShort(false, true, 79228162514264337.593543950335m);
        AssertShort(false, false, 79228162514264337.59354395034m);
        AssertShort(false, false, decimal.MinValue);

        static void AssertShort<T>(bool hasDouble, bool hasCount, T value)
            where T : notnull
        {
            var reader = NumberReader.Find<T>()!;
            AssertSame(hasDouble, hasCount, reader.ToExact(value), reader.ToShort(value));
        }
    }

    [Fact]
    public void AnExactNumberHasEachShortFormThatCanHoldIt()
    {
        AssertShort(true, true, ExactNumber.FromInteger(0));
        AssertShort(true, true, ExactNumber.FromDecimal(-0.5m));
        AssertShort(false, true, ExactNumber.FromDecimal(0.1m));
        AssertShort(true, false, ExactNumber.FromDouble(0.1));
        AssertShort(false, false, ExactNumber.FromInteger(1) / ExactNumber.FromInteger(3));
        AssertShort(true, false, ExactNumber.FromDouble(double.MaxValue));
        AssertShort(false, false, ExactNumber.FromDecimal(0.0000000000001m));

        // The largest count has 105 bits. The next number is one trillionth more.
        var trillion = ExactNumber.PowerOfTen(12);
        var largest = ExactNumber.FromInteger((BigInteger.One << 105) - 1) / trillion;
        AssertShort(false, true, largest);
        AssertShort(false, false, largest + (ExactNumber.FromInteger(1) / trillion));

        static void AssertShort(bool hasDouble, bool hasCount, ExactNumber value)
        {
            AssertSame(hasDouble, hasCount, value, value.ToShort());
        }
    }

    private static void AssertSame(bool hasDouble, bool hasCount, ExactNumber expected, ShortNumber actual)
    {
        Assert.Equal((hasDouble, hasCount), (actual.Double.HasValue, actual.Trillionths.HasValue));
        if (actual.Double is { } number)
        {
            Assert.Equal(expected, ExactNumber.FromDouble(number));
        }

        if (actual.Trillionths is { } count)
        {
            Assert.Equal(expected, ExactNumber.FromInteger(count) / ExactNumber.PowerOfTen(12));
        }
    }
}
