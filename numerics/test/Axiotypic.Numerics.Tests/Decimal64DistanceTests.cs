// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Numerics;

/// <summary>Compares the distance of a <see cref="Decimal64"/> from a <see cref="double"/> with the exact one.</summary>
public sealed class Decimal64DistanceTests
{
    private const long LargestDigits = 9_999_999_999_999_999;

    // Two roundings of the last bit, for a result that rounds once.
    private const double Limit = 1.0 / (1L << 52);

    [Fact]
    public void TryGetRoundingError_MatchesTheExactError()
    {
        var inexact = 0;

        for (var exponent = -22; exponent <= 22; exponent++)
        {
            var generated = CreateDigits(exponent, 100);

            for (var i = 0; i < generated.Length; i++)
            {
                // Most of the first kind have 54 bits, which is one more than a double holds. The others have 1 to 16 digits.
                var digits = i % 4 == 0
                    ? LargestDigits - (generated[i] / 10)
                    : generated[i] / (long)Math.Pow(10.0, i % 16);
                digits = i % 3 == 0 ? -digits : digits;
                var value = ParseDecimal<Decimal64>(digits, exponent);
                var rounded = (double)value;
                var expected = (new ExactFraction(digits, 1) * PowerOfTen(exponent)) - rounded;

                Assert.True(NumericsNumberHelper.TryGetRoundingError(value, rounded, out var error), $"{value}");
                AssertClose(expected, error, $"{value}");
                inexact += error == 0.0 ? 0 : 1;
            }
        }

        // The test means little if the conversions are exact.
        Assert.True(inexact > 2_000, $"Only {inexact} values rounded.");
    }

    [Fact]
    public void TryGetRoundingError_LeavesOutWhatItCannotRead()
    {
        // The largest whole number that fits in the bits. It has too many digits, and so stands for zero.
        var tooLong = Decimal64.DecodeBinary((3UL << 61) | (398UL << 51) | ((1UL << 51) - 1));
        Assert.Equal(Decimal64.Zero, tooLong);

        Assert.All(
            [
                ParseDecimal<Decimal64>(LargestDigits, -23),
                ParseDecimal<Decimal64>(LargestDigits, 23),
                ParseDecimal<Decimal64>(-1, -23),
                Decimal64.MaxValue,
                Decimal64.Epsilon,
                Decimal64.NaN,
                Decimal64.PositiveInfinity,
                Decimal64.NegativeInfinity,
                tooLong,
            ],
            value =>
            {
                Assert.False(NumericsNumberHelper.TryGetRoundingError(value, (double)value, out var error));
                Assert.Equal(0.0, error);
            });
    }

    [Fact]
    public void GetDistance_MatchesTheExactAnswer_ForEverySizeOfNumber()
    {
        // The exponents beyond 22 take another path through the code. It rounds the origin to the 34 digits of a
        // Decimal128, which matters if the origin is the double nearest to the value.
        for (var exponent = -60; exponent <= 60; exponent++)
        {
            var generated = CreateDigits(100 + exponent, 10);

            for (var i = 0; i < generated.Length; i++)
            {
                var digits = generated[i];
                var value = ParseDecimal<Decimal64>(digits, exponent);
                var exact = new ExactFraction(digits, 1) * PowerOfTen(exponent);
                var nearest = exact.ToDouble();

                foreach (var origin in new[]
                {
                    nearest,
                    Math.BitIncrement(nearest),
                    nearest * (1.0 - (100.0 * Limit)),
                    nearest * (i / 10.0),
                    nearest * 1e20,
                    -nearest,
                    0.0,
                })
                {
                    var name = $"{value} from {origin:R}";
                    var expected = exact - origin;
                    var rounding = Math.Abs(exponent) > 22 ? Math.Abs(origin) * 5e-34 : 0.0;
                    var distance = NumericsNumberHelper.GetDistance(value, origin, 1.0);
                    var half = NumericsNumberHelper.GetDistance((NaFloat<Decimal64>)value, origin, 0.5);
                    AssertClose(expected, distance, name, rounding);
                    AssertClose(expected * 0.5, half, name, rounding);
                }
            }
        }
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

    /// <summary>Makes whole numbers of up to 16 digits.</summary>
    private static long[] CreateDigits(int seed, int count)
    {
        const int Half = 100_000_000;
        var first = GeneratedSamples.CreateChoices(2 * seed, count, Half);
        var last = GeneratedSamples.CreateChoices((2 * seed) + 1, count, Half);
        return [.. first.Zip(last, (a, b) => ((long)a * Half) + b)];
    }

    private static void AssertClose(ExactFraction expected, double actual, string name, double rounding = 0.0)
    {
        var error = ExactFraction.Abs(actual - expected);
        var allowed = (ExactFraction.Abs(expected) * Limit) + rounding;
        Assert.False(error > allowed, $"{name}: expected {expected}, got {actual:R}, off by {error}.");
    }
}
