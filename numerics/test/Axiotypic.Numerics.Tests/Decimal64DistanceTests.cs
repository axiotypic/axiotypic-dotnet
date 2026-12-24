// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Numerics;

/// <summary>Compares the difference between a <see cref="Decimal64"/> and another number with the exact one.</summary>
public sealed class Decimal64DistanceTests
{
    private const long LargestDigits = 9_999_999_999_999_999;

    // Beyond an exponent of 22, and for differences near the middle of two doubles, the numbers take other ways through
    // the code. Pairs of values with the same difference can take different ways, so all must give the same double.
    [Fact]
    [Trait("Tier", "Slow")]
    public void TryGetNearestDifference_OfADouble_IsTheNearestToTheExactDifference()
    {
        for (var exponent = -60; exponent <= 60; exponent++)
        {
            var generated = CreateValues(exponent, 40);

            foreach (var (digits, i) in generated.Select((digits, i) => (digits, i)))
            {
                var nearest = (new ExactFraction(digits, 1) * PowerOfTen(exponent)).ToDouble();

                foreach (var origin in new[]
                {
                    nearest,
                    Math.BitIncrement(nearest),
                    nearest * (1.0 - (3.0 / (1L << 52))),
                    nearest * (1.0 + (1.0 / (1L << (10 + i)))),
                    nearest * (i / 10.0),
                    nearest * 1e20,
                    -nearest,
                    1.0,
                    0.0,
                })
                {
                    Check(digits, exponent, origin, origin);
                    Check(digits, exponent, (NaFloat<double>)origin, origin);

                    if (float.IsFinite((float)origin))
                    {
                        Check(digits, exponent, (float)origin, (float)origin);
                    }
                }
            }
        }

        // The origin times ten to the power of 22 is too large for a double here.
        Check(LargestDigits, -22, double.MaxValue, double.MaxValue);
        Check(LargestDigits, 22, double.MinValue, double.MinValue);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TryGetNearestDifference_OfADecimal64_IsTheNearestToTheExactDifference()
    {
        for (var exponent = -60; exponent <= 60; exponent++)
        {
            var x = CreateValues(exponent, 40);
            var y = CreateValues(1_000 + exponent, 40);

            for (var i = 0; i < x.Length; i++)
            {
                foreach (var shift in new[] { 0, 1, -1, 5, -9, 16, -17, 18, -19, 20, -40 })
                {
                    var other = ParseDecimal<Decimal64>(y[i], exponent + shift);
                    var exact = new ExactFraction(y[i], 1) * PowerOfTen(exponent + shift);
                    Check(x[i], exponent, other, exact);
                    Check(x[i], exponent, (NaFloat<Decimal64>)other, exact);
                }

                Check(x[i], exponent, ParseDecimal<Decimal64>(x[i], exponent), new ExactFraction(x[i], 1) * PowerOfTen(exponent));
            }
        }
    }

    [Fact]
    public void TryGetNearestDifference_OfAnInteger_IsTheNearestToTheExactDifference()
    {
        for (var exponent = -30; exponent <= 30; exponent++)
        {
            var generated = CreateValues(exponent, 40);

            for (var i = 0; i < generated.Length; i++)
            {
                // The whole part of the value, a number close to it, and one of any size.
                var exact = new ExactFraction(generated[i], 1) * PowerOfTen(exponent);
                var whole = exact.Numerator / exact.Denominator;
                var any = (generated[i] * BigInteger.Pow(2, 3 * i)) + i;

                foreach (var integer in new[] { whole, whole - i, any, BigInteger.Zero })
                {
                    ExactFraction other = new(integer, 1);
                    Check(generated[i], exponent, integer, other);

                    if (BigInteger.Abs(integer) <= (BigInteger)Int128.MaxValue)
                    {
                        Check(generated[i], exponent, (Int128)integer, other);
                        Check(generated[i], exponent, (NaInt<Int128>)(Int128)integer, other);
                    }

                    if (BigInteger.Abs(integer) <= long.MaxValue)
                    {
                        Check(generated[i], exponent, (long)integer, other);
                        Check(generated[i], exponent, (NaInt<long>)(long)integer, other);
                    }
                }
            }
        }
    }

    [Fact]
    public void TryGetNearestDifference_OfALongerDecimal_IsTheNearestToTheExactDifference()
    {
        for (var exponent = -60; exponent <= 60; exponent++)
        {
            var x = CreateValues(exponent, 40);
            var y = CreateValues(2_000 + exponent, 40);

            for (var i = 0; i < x.Length; i++)
            {
                // The difference has up to 34 digits, so that Decimal128 does not round it.
                foreach (var shift in new[] { 0, 1, -5, -17 })
                {
                    var otherDigits = (y[i] * BigInteger.Pow(10, Math.Max(0, -shift))) + i;
                    var otherExponent = exponent + shift;
                    var exact = new ExactFraction(otherDigits, 1) * PowerOfTen(otherExponent);
                    var other = ParseDecimal<Decimal128>(otherDigits, otherExponent);
                    Check(x[i], exponent, other, exact);
                    Check(x[i], exponent, (NaFloat<Decimal128>)other, exact);

                    if (otherExponent is >= -28 and <= 0 && BigInteger.Abs(otherDigits) < (BigInteger)decimal.MaxValue)
                    {
                        Check(x[i], exponent, ParseDecimal<decimal>(otherDigits, otherExponent), exact);
                    }
                }

                var narrow = x[i] % 10_000_000;
                Check(
                    y[i],
                    exponent,
                    ParseDecimal<Decimal32>(narrow, exponent + 3),
                    new ExactFraction(narrow, 1) * PowerOfTen(exponent + 3));
            }
        }
    }

    // .NET rounds some of these the wrong way when it converts them from a Decimal128 that ends in zeros.
    [Fact]
    public void TryGetNearestDifference_InTheMiddleOfTwoDoubles_IsTheEvenOne()
    {
        var generated = GeneratedSamples.CreateChoices(7, 200, 400_000_000);

        for (var i = 0; i < generated.Length; i++)
        {
            // An odd number of 54 bits is in the middle of two doubles.
            var middle = (1L << 53) + (2L * generated[i]) + 1;
            var small = i - 100;

            for (var zeros = 0; zeros < 12; zeros++)
            {
                var other = small * BigInteger.Pow(10, zeros);
                ExactFraction exact = small;
                Check(middle + small, 0, ParseDecimal<Decimal64>(other, -zeros), exact);
                Check(middle + small, 0, ParseDecimal<Decimal128>(other, -zeros), exact);
                Check(middle + small, 0, ParseDecimal<decimal>(other, -zeros), exact);

                // The same difference, from a small value and a large one.
                var digits = small * (long)Math.Pow(10.0, zeros);
                exact = new ExactFraction(small - middle, 1);
                Check(digits, -zeros, small - middle, exact);
                Check(digits, -zeros, (Int128)(small - middle), exact);
                Check(digits, -zeros, (BigInteger)(small - middle), exact);
                Check(digits, -zeros, ParseDecimal<Decimal64>(small - middle, 0), exact);
                Check(digits, -zeros, ParseDecimal<Decimal128>(small - middle, 0), exact);
                Check(digits, -zeros, ParseDecimal<decimal>(small - middle, 0), exact);
            }
        }
    }

    [Fact]
    public void TryGetNearestDifference_WithManyDigitsNearTheMiddleOfTwoDoubles_IsTheNearest()
    {
        var generated = GeneratedSamples.CreateChoices(8, 400, 400_000_000);

        // An odd number of 54 bits divided by a power of two is in the middle of two doubles. It has as many decimal places as
        // the power, and zeros can follow them. One more or less of the last place decides which double is nearest.
        foreach (var (power, zeros) in new[] { (0, 17), (3, 15), (9, 11), (15, 7), (18, 5), (19, 4), (23, 1), (25, 0) })
        {
            foreach (var choice in generated)
            {
                var middle = ((1L << 53) + (2L * choice) + 1) * BigInteger.Pow(5, power) * BigInteger.Pow(10, zeros);

                foreach (var digits in new[] { middle - 1, middle, middle + 1 })
                {
                    var other = ParseDecimal<Decimal128>(digits, -power - zeros);
                    Check(0, 0, other, new ExactFraction(digits, 1) * PowerOfTen(-power - zeros));
                }
            }
        }
    }

    [Fact]
    public void TryGetNearestDifference_LeavesOutWhatItCannotSubtract()
    {
        var one = Decimal64.One;
        Assert.All(
            [Decimal64.NaN, Decimal64.PositiveInfinity, Decimal64.NegativeInfinity],
            value =>
            {
                AssertLeftOut(value, 1.0);
                AssertLeftOut(value, 1L);
                AssertLeftOut(value, Int128.MaxValue);
                AssertLeftOut(value, one);
                AssertLeftOut(one, value);
                AssertLeftOut(one, (NaFloat<Decimal64>)value);
                AssertLeftOut(one, (double)value);
            });
        AssertLeftOut(one, NaFloat<double>.Na);
        AssertLeftOut(one, NaInt<long>.Na);

        AssertLeftOut(one, Decimal128.PositiveInfinity);
        AssertLeftOut(one, Decimal32.NaN);

        static void AssertLeftOut<T>(Decimal64 value, T other)
            where T : struct, INumber<T>
        {
            Assert.False(
                NumericsNumberHelper.TryGetNearestDifference(value, other, 1.0, out _), $"{value} and {other}");
        }
    }

    [Fact]
    public void TryGetNearestDifference_ReadsTooManyDigitsAsZero()
    {
        // The largest whole number that fits in the bits. It has too many digits, and so stands for zero.
        var tooLong = Decimal64.DecodeBinary((3UL << 61) | (398UL << 51) | ((1UL << 51) - 1));
        Assert.Equal(Decimal64.Zero, tooLong);
        Assert.True(NumericsNumberHelper.TryGetNearestDifference(tooLong, 0.1, 1.0, out var difference));
        Assert.Equal(-0.1, difference);
    }

    [Fact]
    public void TryGetNearestDifference_TooSmallForADouble_IsScaledBeforeItRounds()
    {
        const double Scale = 1L << 28;
        var value = ParseDecimal<Decimal64>(-397966090527464, -345);
        var other = ParseDecimal<Decimal64>(-9_999_999_999_999_999, -345);
        var expected = (new ExactFraction(9_602_033_909_472_535, 1) * PowerOfTen(-345) * new ExactFraction(1L << 28, 1)).ToDouble();

        Assert.True(NumericsNumberHelper.TryGetNearestDifference(value, other, 1.0, out var difference));
        Assert.Equal(0.0, difference);
        Assert.True(NumericsNumberHelper.TryGetNearestDifference(value, other, Scale, out difference));
        Assert.Equal(expected, difference);
        Assert.Equal(2.58e-321, difference);
    }

    [Fact]
    public void GetDistance_OfValuesNearBothEndsOfTheRangeOfADouble_ScalesThemFirst()
    {
        var value = ParseDecimal<Decimal64>(17, 307);
        Assert.Equal(double.PositiveInfinity, NumericsNumberHelper.GetDistance(value, -1.7e308, 1.0));
        Assert.Equal(1.7e308, NumericsNumberHelper.GetDistance(value, -1.7e308, 0.5));

        // This one is itself too large for a double.
        var larger = ParseDecimal<Decimal64>(2, 308);
        Assert.Equal(3e307, NumericsNumberHelper.GetDistance(larger, 1.7e308, 1.0), 1e293);
    }

    private static void Check<T>(long digits, int exponent, T other, ExactFraction exactOther)
        where T : struct, INumber<T>
    {
        const double Scale = 0.25;

        var value = ParseDecimal<Decimal64>(digits, exponent);
        var expected = ((new ExactFraction(digits, 1) * PowerOfTen(exponent)) - exactOther).ToDouble();

        Assert.True(NumericsNumberHelper.TryGetNearestDifference(value, other, 1.0, out var actual), $"{value} - {other}");
        Assert.True(expected == actual, $"{value} - {other}: expected {expected:R}, got {actual:R}.");
        Assert.True(NumericsNumberHelper.TryGetNearestDifference(value, other, Scale, out var scaled));
        Assert.Equal(expected * Scale, scaled);
    }

    /// <summary>Makes whole numbers of 1 to 16 digits. A quarter of them need 54 bits, one more than a double has.</summary>
    private static long[] CreateValues(int seed, int count)
    {
        const int Half = 100_000_000;
        var first = GeneratedSamples.CreateChoices(2 * (seed + 100), count, Half);
        var last = GeneratedSamples.CreateChoices((2 * (seed + 100)) + 1, count, Half);

        return
        [
            .. Enumerable.Range(0, count).Select(i =>
            {
                var digits = ((long)first[i] * Half) + last[i];
                digits = i % 4 == 0 ? LargestDigits - (digits / 10) : digits / (long)Math.Pow(10.0, i % 16);
                return i % 3 == 0 ? -digits : digits;
            }),
        ];
    }
}
