// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using static Axiotypic.Numerics.DecimalNumbers;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the statistics of the hypothesis tests with exact answers, on samples of every size of number.
/// </summary>
public sealed class HypothesisTestExactTests
{
    private const int Samples = 100;
    private const double Step = 1.0 / (1L << 53);

    // A few times the largest error seen.
    private const double StatisticLimit = 64 * Step;

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Kinds))]
    public void OneSample_MatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var values = GeneratedSamples.Create(kind, seed);

            // Test a value near the mean, where the subtraction cancels, and one that is not.
            foreach (var mean in new[] { Stats.Mean<double>(values), values[0], 0.0 })
            {
                var result = TTest.OneSample(values, mean);
                CheckOneSample(Fractions(values), mean, result, 1L, $"{kind} {seed}, mean {mean:R}");
            }
        }
    }

    [Fact]
    public void OneSample_OfManySortedValues_KeepsItsDigits()
    {
        // The total is large halfway through and then returns to zero, so a plain sum would lose digits.
        double[] values = [.. Enumerable.Range(0, 4_000)
            .SelectMany(seed => GeneratedSamples.Create(SampleKind.Ordinary, seed))
            .Order()];
        var exact = new ExactSample(Fractions(values));
        var error = ExactFraction.Sqrt(exact.Variance / (long)values.Length);

        Assert.Equal((exact.Mean / error).ToDouble(), TTest.OneSample(values, 0.0).Statistic, 2e-14);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Paired_IsTheOneSampleTestOfTheDifferences(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(kind, seed);
            var count = Math.Min(x.Length, y.Length);
            var result = TTest.Paired(x.AsSpan(0, count), y.AsSpan(0, count), 1.0);
            CheckPaired(Fractions(x[..count]), Fractions(y[..count]), 1.0, result, $"{kind} {seed}");
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Kinds))]
    public void TwoSample_MatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(kind, seed);
            var (exactX, exactY) = (Fractions(x), Fractions(y));

            CheckTwoSample(exactX, exactY, 0.0, TTest.TwoSample(x, y), $"{kind} {seed}");
            CheckTwoSample(exactY, exactX, 0.0, TTest.TwoSample(y, x), $"{kind} {seed}, exchanged");
            CheckTwoSample(
                exactX,
                exactY,
                0.0,
                TTest.TwoSample(x, y, equalVariances: true),
                $"{kind} {seed}, equal variances",
                equalVariances: true);
        }
    }

    [Fact]
    public void TwoSample_OfADifferenceThatCancelsALargeGap_MatchesTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var (x, y) = CreatePair(SampleKind.Ordinary, seed);
            var gap = double.ScaleB(1.0, seed % 50);
            var far = Array.ConvertAll(x, v => v + gap);

            CheckTwoSample(Fractions(far), Fractions(y), gap, TTest.TwoSample(far, y, gap), $"Seed {seed}");
            CheckTwoSample(Fractions(y), Fractions(far), -gap, TTest.TwoSample(y, far, -gap), $"Seed {seed}");
        }
    }

    [Fact]
    public void TwoSample_OfAGapAsLargeAsTheDifference_KeepsTheSmallPart()
    {
        double[] x = [1e16, 1e16 + 2.0, 1e16 + 2.0];
        double[] y = [0.0, 0.0, 0.0];
        var result = TTest.TwoSample(x, y, 1e16);

        Assert.Equal(2.0, result.Statistic, 1e-14);
        Assert.Equal(2.0, result.DegreesOfFreedom, 1e-14);
        Assert.Equal(1.0 - Math.Sqrt(2.0 / 3.0), result.PValue, 1e-14);
    }

    [Fact]
    public void TTests_OfWholeNumbers_MatchTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            // Samples that differ by a multiple of four are of the same kind.
            var (x, y) = (GeneratedSamples.CreateIntegers(seed), GeneratedSamples.CreateIntegers(seed + Samples));

            if (seed % 4 == 2)
            {
                // Bring these together, because each has an origin of its own.
                var origin = x[0];
                y = Array.ConvertAll(y, v => origin + (v % 100));
            }

            Check(x, y, v => v, $"Seed {seed}");
            Check(x, Array.ConvertAll(y, v => (Int128)v), v => (ExactFraction)(long)v, $"Seed {seed}, two types");

            if (seed % 4 != 1)
            {
                // Unsigned values cannot be subtracted in either order.
                var (unsignedX, unsignedY) = (Array.ConvertAll(x, Unsign), Array.ConvertAll(y, Unsign));
                Check(unsignedX, unsignedY, v => new ExactFraction(v, 1), $"Seed {seed}, unsigned");
            }
        }

        static ulong Unsign(long value)
        {
            return (ulong)value ^ (1UL << 63);
        }

        static void Check<TX, TY>(TX[] x, TY[] y, Func<TY, ExactFraction> convert, string name)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            var exactX = Array.ConvertAll(x, v => convert(TY.CreateChecked(v)));
            var exactY = Array.ConvertAll(y, v => convert(v));
            var mean = double.CreateChecked(x[0]);
            var count = Math.Min(x.Length, y.Length);

            CheckOneSample(exactX, mean, TTest.OneSample(x, mean), 1L, name);
            CheckTwoSample(exactX, exactY, 1.0, TTest.TwoSample(x, y, 1.0), name);
            CheckTwoSample(exactY, exactX, 1.0, TTest.TwoSample(y, x, 1.0), name);
            CheckPaired(
                exactX[..count], exactY[..count], 1.0, TTest.Paired(x.AsSpan(0, count), y.AsSpan(0, count), 1.0), name);
            CheckPaired(
                exactY[..count], exactX[..count], 1.0, TTest.Paired(y.AsSpan(0, count), x.AsSpan(0, count), 1.0), name);
        }
    }

    [Fact]
    public void TTests_OfCloseIntegersTooLongForADouble_MatchTheExactAnswer()
    {
        // The mean lies about 2⁶⁶ from the nearest double, so its remainder has too many digits for another one.
        var origin = (BigInteger.One << 120) + ((BigInteger.One << 66) / 3);
        Check<Int128>(origin);
        Check<Int128>(-origin);
        Check<Int128>((BigInteger)Int128.MaxValue - 1_000);
        Check<Int128>((BigInteger)Int128.MinValue + 1_000);
        Check<UInt128>((BigInteger)UInt128.MaxValue - 1_000);
        Check<NaInt<Int128>>(origin);
        Check<BigInteger>(origin);
        Check<BigInteger>(-(origin << 800));
        Check(BigInteger.Pow(10, 33) + 123_456_789, v => (Decimal128)(Int128)v);

        // These are too large for a double. The last ones lie on both sides of the limit.
        Check<BigInteger>(BigInteger.One << 1100);
        Check<BigInteger>(-(BigInteger.One << 1100));
        Check<BigInteger>((BigInteger.One << 1024) - (BigInteger.One << 970) - 500);

        static void Check<T>(BigInteger origin, Func<BigInteger, T>? convert = null)
            where T : struct, INumber<T>
        {
            convert ??= T.CreateChecked;

            for (var seed = 0; seed < Samples / 4; seed++)
            {
                var name = $"{typeof(T).Name}, origin of {origin.GetBitLength()} bits, seed {seed}";
                var limit = seed % 2 == 0 ? 10 : 1_000;
                var x = CreateNear(origin, 2 * seed, 3 + (seed % 7), limit);
                var y = CreateNear(origin, (2 * seed) + 1, 3 + (seed % 5), limit);
                var (exactX, exactY) = (Array.ConvertAll(x, Exact), Array.ConvertAll(y, Exact));
                var (valuesX, valuesY) = (Array.ConvertAll(x, v => convert(v)), Array.ConvertAll(y, v => convert(v)));
                var count = Math.Min(x.Length, y.Length);

                foreach (var difference in new[] { 0.0, 1.0, -2.5 })
                {
                    CheckTwoSample(exactX, exactY, difference, TTest.TwoSample(valuesX, valuesY, difference), name);
                    CheckTwoSample(exactY, exactX, difference, TTest.TwoSample(valuesY, valuesX, difference), name);
                    CheckTwoSample(
                        exactX,
                        exactY,
                        difference,
                        TTest.TwoSample(valuesX, valuesY, difference, equalVariances: true),
                        name,
                        equalVariances: true);
                    CheckPaired(
                        exactX[..count],
                        exactY[..count],
                        difference,
                        TTest.Paired(valuesX.AsSpan(0, count), valuesY.AsSpan(0, count), difference),
                        name);
                    CheckPaired(
                        exactY[..count],
                        exactX[..count],
                        difference,
                        TTest.Paired(valuesY.AsSpan(0, count), valuesX.AsSpan(0, count), difference),
                        name);
                }
            }
        }
    }

    [Fact]
    public void TwoSample_OfADifferenceThatCancelsTheGapBetweenLongIntegers_MatchesTheExactAnswer()
    {
        var gap = BigInteger.One << 120;
        var rest = (BigInteger.One << 66) / 3;
        var difference = (double)gap;

        for (var seed = 0; seed < Samples; seed++)
        {
            var x = CreateNear(gap + rest, 2 * seed, 5, 10);
            var y = CreateNear(rest, (2 * seed) + 1, 4, 10);
            var (exactX, exactY) = (Array.ConvertAll(x, Exact), Array.ConvertAll(y, Exact));
            var (longX, longY) = (Array.ConvertAll(x, v => (UInt128)v), Array.ConvertAll(y, v => (UInt128)v));

            CheckTwoSample(exactX, exactY, difference, TTest.TwoSample(longX, longY, difference), $"Seed {seed}");
            CheckTwoSample(exactY, exactX, -difference, TTest.TwoSample(longY, longX, -difference), $"Seed {seed}");
        }

        // The gap between values of opposite sign can be too large for their type.
        foreach (var power in new[] { 120, 126 })
        {
            var half = BigInteger.One << power;

            for (var seed = 0; seed < Samples; seed++)
            {
                var x = CreateNear(half + rest, 2 * seed, 5, 10);
                var y = CreateNear(rest - half, (2 * seed) + 1, 4, 10);
                var (exactX, exactY) = (Array.ConvertAll(x, Exact), Array.ConvertAll(y, Exact));
                var (longX, longY) = (Array.ConvertAll(x, v => (Int128)v), Array.ConvertAll(y, v => (Int128)v));
                var tested = 2.0 * (double)half;
                var name = $"2^{power}, seed {seed}";

                CheckTwoSample(exactX, exactY, tested, TTest.TwoSample(longX, longY, tested), name);
                CheckTwoSample(exactY, exactX, -tested, TTest.TwoSample(longY, longX, -tested), name);
            }
        }
    }

    [Fact]
    public void TwoSample_OfADifferenceThatADecimalTypeRounds_MatchesTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            // A Decimal64 has 16 digits. It holds these values and must round the difference tested.
            var tested = 1.4e18 + (256 * seed);
            var x = Array.ConvertAll(
                GeneratedSamples.CreateChoices(2 * seed, 5, 20), v => 1_400_000_000_000_000_000 + (1_000L * v));
            var y = Array.ConvertAll(GeneratedSamples.CreateChoices((2 * seed) + 1, 4, 20), v => 1_000L * v);
            var (exactX, exactY) = (Array.ConvertAll(x, v => (ExactFraction)v), Array.ConvertAll(y, v => (ExactFraction)v));
            var (decimalX, decimalY) = (Array.ConvertAll(x, v => (Decimal64)v), Array.ConvertAll(y, v => (Decimal64)v));

            CheckTwoSample(exactX, exactY, tested, TTest.TwoSample(decimalX, decimalY, tested), $"Seed {seed}");
        }
    }

    [Fact]
    public void TwoSample_OfDecimalsCloseTogether_MatchesTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            // A double holds these differences well, but converting a decimal of this size to one can round it badly.
            var origin = 1_000_000_000m * (seed + 1) / (Samples + 1);
            var x = Array.ConvertAll(GeneratedSamples.CreateChoices(2 * seed, 5, 100), v => origin + (v * 1e-8m));
            var y = Array.ConvertAll(GeneratedSamples.CreateChoices((2 * seed) + 1, 4, 100), v => origin + (v * 1e-8m));
            var exactX = Array.ConvertAll(x, v => (ExactFraction)v);
            var exactY = Array.ConvertAll(y, v => (ExactFraction)v);

            CheckTwoSample(exactX, exactY, 0.0, TTest.TwoSample(x, y), $"Seed {seed}");
            CheckTwoSample(exactX, exactY, 1e-7, TTest.TwoSample(x, y, 1e-7), $"Seed {seed}, other difference");
        }
    }

    [Fact]
    public void TTests_OfDecimalsThatRoundToTheSameDouble_KeepTheirDifferences()
    {
        Check(1_234_567_890_123_456.7m, 0.01m);

        // These differ only in the last digit that a decimal has.
        Check(1m / 3m, 1e-28m);
        Check(-1.234567890123456789012345678m, 1e-27m);
        Check(79_228_162_514_264_337_593_543_950_000m, 1m);

        static void Check(decimal origin, decimal unit)
        {
            decimal[] x = [origin + unit, origin + (2 * unit), origin + (4 * unit)];
            decimal[] y = [origin + (6 * unit), origin + (7 * unit), origin + (5 * unit)];
            var exactX = Array.ConvertAll(x, v => (ExactFraction)v);
            var exactY = Array.ConvertAll(y, v => (ExactFraction)v);

            CheckTwoSample(exactX, exactY, 0.0, TTest.TwoSample(x, y), $"Two samples near {origin}");
            CheckPaired(exactX, exactY, 0.0, TTest.Paired(x, y), $"Pairs near {origin}");
        }
    }

    [Theory]
    // The digits and the power of ten from which each sample starts.
    [InlineData(1_000_000, -7, 1_000_000, -7)]
    [InlineData(-9_998_000, 90, -9_998_000, 90)]
    // Seven digits cannot hold the gap between these.
    [InlineData(1_000_001, 0, 5_500_000, -7)]
    [InlineData(1_000_000, -7, -2_345_678, -6)]
    [InlineData(1, -101, 30, -101)]
    public void TTests_OfDecimal32_MatchTheExactAnswer(int startX, int exponentX, int startY, int exponentY)
    {
        Check<Decimal32>();
        Check<NaFloat<Decimal32>>();

        void Check<T>()
            where T : struct, INumber<T>
        {
            for (var seed = 0; seed < Samples / 4; seed++)
            {
                var name = $"{typeof(T).Name}, seed {seed}";
                var limit = seed % 2 == 0 ? 10 : 1_000;
                var digitsX = CreateNear(startX, 2 * seed, 3 + (seed % 7), limit);
                var digitsY = CreateNear(startY, (2 * seed) + 1, 3 + (seed % 5), limit);
                var x = Array.ConvertAll(digitsX, v => ParseDecimal<T>(v, exponentX));
                var y = Array.ConvertAll(digitsY, v => ParseDecimal<T>(v, exponentY));
                var exactX = Array.ConvertAll(digitsX, v => Exact(v) * PowerOfTen(exponentX));
                var exactY = Array.ConvertAll(digitsY, v => Exact(v) * PowerOfTen(exponentY));
                var gap = (exactX[0] - exactY[0]).ToDouble();

                foreach (var mean in new[] { Stats.Mean<T, double>(x), exactX[0].ToDouble(), 0.0 })
                {
                    CheckOneSample(exactX, mean, TTest.OneSample(x, mean), 1L, name);
                }

                foreach (var difference in new[] { 0.0, gap })
                {
                    CheckBoth(x, exactX, y, exactY, difference, name);
                    CheckBoth(y, exactY, x, exactX, -difference, name);
                }

                // The other type can hold values that this one cannot.
                var doubles = Array.ConvertAll(exactY, v => v.ToDouble());
                CheckBoth(x, exactX, doubles, Fractions(doubles), gap, name);
                CheckBoth(doubles, Fractions(doubles), x, exactX, -gap, name);
                var wide = Array.ConvertAll(digitsY, v => ParseDecimal<Decimal64>(v, exponentY));
                CheckPairs(x, exactX, wide, exactY, gap, name);
                CheckPairs(wide, exactY, x, exactX, -gap, name);
            }
        }

        static void CheckBoth<TX, TY>(
            TX[] x, ExactFraction[] exactX, TY[] y, ExactFraction[] exactY, double difference, string name)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            CheckPairs(x, exactX, y, exactY, difference, name);
            name += $", {typeof(TX).Name} and {typeof(TY).Name}";
            CheckTwoSample(exactX, exactY, difference, TTest.TwoSample(x, y, difference), name);
            CheckTwoSample(
                exactX,
                exactY,
                difference,
                TTest.TwoSample(x, y, difference, equalVariances: true),
                name,
                equalVariances: true);
        }

        static void CheckPairs<TX, TY>(
            TX[] x, ExactFraction[] exactX, TY[] y, ExactFraction[] exactY, double difference, string name)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            var count = Math.Min(x.Length, y.Length);
            CheckPaired(
                exactX[..count],
                exactY[..count],
                difference,
                TTest.Paired(x.AsSpan(0, count), y.AsSpan(0, count), difference),
                $"{name}, pairs of {typeof(TX).Name} and {typeof(TY).Name}");
        }
    }

    [Fact]
    public void TTests_OfCloseDecimal32Values_MatchTheExactAnswer()
    {
        // Converting these to double first would lose half of the digits of the statistics.
        var x = Array.ConvertAll([1_000_001, 1_000_002, 1_000_004], v => ParseDecimal<Decimal32>(v, -7));
        var y = Array.ConvertAll([1_000_005, 1_000_006, 1_000_009], v => ParseDecimal<Decimal32>(v, -7));

        Assert.Equal(-13.0, TTest.Paired(x, y).Statistic, 1e-13);
        Assert.Equal(-13.0 / Math.Sqrt(20.0), TTest.TwoSample(x, y).Statistic, 1e-14);
    }

    [Fact]
    public void Paired_OfDecimal32WithTheSameDifferences_HasNoSpread()
    {
        // Rounding a value before its subtraction, or the difference more than once, would change some of these.
        Check<Decimal32, Decimal32>();
        Check<NaFloat<Decimal32>, NaFloat<Decimal32>>();
        Check<Decimal32, NaFloat<Decimal32>>();
        Check<Decimal32, Decimal64>();
        Check<Decimal64, Decimal32>();
        Check<Decimal128, NaFloat<Decimal32>>();

        static void Check<TX, TY>()
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            int[] digits = [1, 2, 3, 4, 5, 6, 7, 8, 9];
            var x = Array.ConvertAll(digits, v => ParseDecimal<TX>(v + 2, -1));
            var y = Array.ConvertAll(digits, v => ParseDecimal<TY>(v, -1));
            var result = TTest.Paired(x, y);

            Assert.Equal((0.2, 0.0), (result.Estimate, result.StandardError));
            Assert.Equal(double.PositiveInfinity, result.Statistic);
        }
    }

    [Fact]
    public void TTests_OfDecimal32_FindNoDistanceWhereThereIsNone()
    {
        // Zero divided by zero is undefined. Any rounding left over would give a p-value of zero instead.
        Check<Decimal32>();
        Check<NaFloat<Decimal32>>();

        static void Check<T>()
            where T : struct, INumber<T>
        {
            // The same value in both samples, which most types cannot convert to a double without rounding.
            CheckConstants<T, T>((1, -13), (1, -13), 0.0);
            CheckConstants<T, decimal>((1, -13), (1, -13), 0.0);
            CheckConstants<T, Decimal64>((2_844_185, -8), (2_844_185, -8), 0.0);
            CheckConstants<T, Decimal128>((2_844_185, -8), (2_844_185, -8), 0.0);
            CheckConstants<T, ulong>((1_234_567, 13), (1_234_567, 13), 0.0);
            CheckConstants<T, Int128>((1_234_567, 30), (1_234_567, 30), 0.0);
            CheckConstants<T, BigInteger>((1_657_926, 44), (1_657_926, 44), 0.0);

            // The means round to doubles by different amounts.
            CheckConstants<T, T>((1_502, -3), (502, -3), 1.0);
            CheckConstants<T, NaFloat<Decimal32>>((83, -1), (13, -1), 7.0);
            CheckConstants<T, decimal>((762, -1), (742, -1), 2.0);
            CheckConstants<T, Decimal64>((762, -1), (742, -1), 2.0);
            CheckConstants<T, Decimal128>((83, -1), (13, -1), 7.0);

            // The binary type holds only its own side exactly.
            CheckPairs<T, double>([(40, -3), (165, -3)], [(125, -3), (250, -3)], -0.085);
            CheckPairs<T, NaFloat<double>>([(40, -3), (165, -3)], [(125, -3), (250, -3)], -0.085);
            CheckPairs<T, int>([(11, -1), (31, -1), (71, -1)], [(1, 0), (3, 0), (7, 0)], 0.1);
            CheckPairs<T, long>([(11, -1), (31, -1), (71, -1)], [(1, 0), (3, 0), (7, 0)], 0.1);
            CheckPairs<T, decimal>([(8_687, -4), (1_433, -4), (132, -4)], [(8_555, -4), (1_301, -4), (0, 0)], 0.0132);
        }

        static void CheckConstants<TX, TY>((int Digits, int Exponent) x, (int Digits, int Exponent) y, double difference)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            var first = Enumerable.Repeat(ParseDecimal<TX>(x.Digits, x.Exponent), 2).ToArray();
            var second = Enumerable.Repeat(ParseDecimal<TY>(y.Digits, y.Exponent), 2).ToArray();

            foreach (var pooled in new[] { false, true })
            {
                CheckUndefined(TTest.TwoSample(first, second, difference, equalVariances: pooled), difference);
                CheckUndefined(TTest.TwoSample(second, first, -difference, equalVariances: pooled), -difference);
            }

            CheckPairs<TX, TY>([x, x], [y, y], difference);
        }

        static void CheckPairs<TX, TY>(
            (int Digits, int Exponent)[] x, (int Digits, int Exponent)[] y, double difference)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            var first = Array.ConvertAll(x, v => ParseDecimal<TX>(v.Digits, v.Exponent));
            var second = Array.ConvertAll(y, v => ParseDecimal<TY>(v.Digits, v.Exponent));
            CheckUndefined(TTest.Paired(first, second, difference), difference);
            CheckUndefined(TTest.Paired(second, first, -difference), -difference);
        }
    }

    [Fact]
    public void Paired_OfDecimal32AndAnInfiniteValue_HasAnInfiniteEstimate()
    {
        Decimal32[] finite = [(Decimal32)1, (Decimal32)2];
        Decimal32[] infinite = [(Decimal32)1, Decimal32.PositiveInfinity];

        Check<double>(infinite, [1, 2], double.PositiveInfinity);
        Check<decimal>(infinite, [1, 2], double.PositiveInfinity);
        Check<Int128>(infinite, [1, 2], double.PositiveInfinity);
        Check<double>(finite, [1, double.PositiveInfinity], double.NegativeInfinity);
        Check<Decimal128>(finite, [Decimal128.One, Decimal128.PositiveInfinity], double.NegativeInfinity);

        static void Check<T>(Decimal32[] x, T[] y, double expected)
            where T : struct, INumber<T>
        {
            Assert.Equal(expected, TTest.Paired(x, y).Estimate);
            Assert.Equal(-expected, TTest.Paired(y, x).Estimate);
            Assert.Equal(double.NaN, TTest.Paired(x, y).Statistic);
        }
    }

    [Fact]
    public void TTests_OfDecimal32AndDoublesBeyondItsRange_KeepTheirEstimates()
    {
        Decimal32[] x = [(Decimal32)1, (Decimal32)2, (Decimal32)3];
        double[] y = [1e200, 2e200, 6e200];

        Assert.Equal(-3e200, TTest.Paired(x, y).Estimate, 1e185);
        Assert.Equal(3e200, TTest.Paired(y, x).Estimate, 1e185);
        Assert.Equal(-3e200, TTest.TwoSample(x, y).Estimate, 1e185);
        Assert.Equal(-1e200 * Math.Sqrt(3.0), TTest.OneSample(x, 1e200).Statistic, 1e185);
    }

    [Theory]
    // The digits and the power of ten from which both samples start.
    [InlineData(1_000_000, -7)]
    [InlineData(1_234_567_890_123_450, -15)]
    [InlineData(-9_999_999_999_998_000, 20)]
    // These are near the largest double.
    [InlineData(1_700_000_000_000_000, 293)]
    public void TTests_OfDecimal64AndAnotherType_MatchTheExactAnswer(long start, int exponent)
    {
        Check<Decimal64, NaFloat<Decimal64>>();
        Check<NaFloat<Decimal64>, Decimal64>();

        void Check<T, TOther>()
            where T : struct, INumber<T>
            where TOther : struct, INumber<TOther>
        {
            for (var seed = 0; seed < Samples / 10; seed++)
            {
                var name = $"{typeof(T).Name}, seed {seed}";
                var limit = seed % 2 == 0 ? 10 : 1_000;
                var digitsX = CreateNear(start, 2 * seed, 3 + (seed % 7), limit);
                var digitsY = CreateNear(start, (2 * seed) + 1, 3 + (seed % 5), limit);
                var x = Array.ConvertAll(digitsX, v => ParseDecimal<T>(v, exponent));
                var exactX = Array.ConvertAll(digitsX, v => Exact(v) * PowerOfTen(exponent));
                var exactY = Array.ConvertAll(digitsY, v => Exact(v) * PowerOfTen(exponent));

                // Most of these doubles need 17 digits, and a Decimal64 has 16.
                var mean = new ExactSample(exactX).Mean.ToDouble();

                foreach (var tested in new[] { mean, Math.BitIncrement(mean), exactX[0].ToDouble() })
                {
                    CheckOneSample(exactX, tested, TTest.OneSample(x, tested), 1L, $"{name}, mean {tested:R}");
                }

                var doubles = Array.ConvertAll(exactY, v => v.ToDouble());
                CheckBoth(doubles, Fractions(doubles));
                CheckBoth(ParseY<TOther>(), exactY);
                CheckBoth(ParseY<Decimal128>(), exactY);

                // The other samples are outside the range of a decimal, and too long for a Decimal32.
                if (exponent < 0)
                {
                    CheckBoth(ParseY<decimal>(), exactY);
                }

                if (start == 1_000_000)
                {
                    CheckBoth(ParseY<Decimal32>(), exactY);
                }

                TY[] ParseY<TY>()
                    where TY : struct, INumber<TY>
                {
                    return Array.ConvertAll(digitsY, v => ParseDecimal<TY>(v, exponent));
                }

                void CheckBoth<TY>(TY[] y, ExactFraction[] fractions)
                    where TY : struct, INumber<TY>
                {
                    var pair = $"{name}, with {typeof(TY).Name}";
                    var gap = (exactX[0] - fractions[0]).ToDouble();

                    foreach (var difference in new[] { 0.0, gap })
                    {
                        foreach (var equal in new[] { false, true })
                        {
                            var forward = TTest.TwoSample(x, y, difference, equalVariances: equal);
                            CheckTwoSample(exactX, fractions, difference, forward, pair, equal);
                            var backward = TTest.TwoSample(y, x, -difference, equalVariances: equal);
                            CheckTwoSample(fractions, exactX, -difference, backward, $"{pair}, exchanged", equal);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void TTests_OfDecimal64NearBothEndsOfTheRangeOfADouble_MatchTheExactAnswer()
    {
        // The distance from the mean to the lowest value of x is too large for a double.
        BigInteger[] digits = [-1_700_000_000_000_001, 1_600_000_000_000_003, 1_700_000_000_000_007];
        var x = Array.ConvertAll(digits, v => ParseDecimal<Decimal64>(v, 293));
        var exactX = Array.ConvertAll(digits, v => Exact(v) * PowerOfTen(293));
        double[] y = [1e307, 2e307, 4e307];

        CheckOneSample(exactX, 1e307, TTest.OneSample(x, 1e307), 1L, "One sample");
        CheckTwoSample(exactX, Fractions(y), 0.0, TTest.TwoSample(x, y), "Two samples");
    }

    [Theory]
    // The digits and the power of ten from which each sample starts.
    [InlineData(1_000_000, -7, 1_000_000, -7)]
    [InlineData(1_234_567_890_123_450, -15, 1_234_567_890_123_450, -15)]
    [InlineData(1_234_567_890_123_450, -15, -2_345_678_901_234_560, -15)]
    // These are whole, and too long for a double.
    [InlineData(-9_134_567_890_123_450, 3, -9_134_567_890_123_450, 3)]
    [InlineData(1_234_567_890_123_450, 20, 1_234_567_890_123_450, 20)]
    // The last digit is worth less than 10⁻²² in these, and more than 10²² in the others.
    [InlineData(1_234_567_890_123_450, -45, 1_234_567_890_123_450, -45)]
    [InlineData(1_700_000_000_000_000, 293, 1_700_000_000_000_000, 293)]
    // The differences are too large for a double.
    [InlineData(1_700_000_000_000_000, 293, -1_700_000_000_000_000, 293)]
    public void Paired_OfDecimal64AndAnotherType_MatchesTheExactAnswer(
        long startX, int exponentX, long startY, int exponentY)
    {
        Check<Decimal64>();
        Check<NaFloat<Decimal64>>();

        void Check<T>()
            where T : struct, INumber<T>
        {
            for (var seed = 0; seed < Samples / 5; seed++)
            {
                var limit = seed % 2 == 0 ? 10 : 1_000;
                var count = 3 + (seed % 7);
                var digitsX = CreateNear(startX, 2 * seed, count, limit);
                var digitsY = CreateNear(startY, (2 * seed) + 1, count, limit);
                var x = Array.ConvertAll(digitsX, v => ParseDecimal<T>(v, exponentX));
                var exactX = Array.ConvertAll(digitsX, v => Exact(v) * PowerOfTen(exponentX));
                var exactY = Array.ConvertAll(digitsY, v => Exact(v) * PowerOfTen(exponentY));

                var doubles = Array.ConvertAll(exactY, v => v.ToDouble());
                CheckBoth(doubles, Fractions(doubles));
                CheckBoth(Array.ConvertAll(doubles, v => (NaFloat<double>)v), Fractions(doubles));
                CheckBoth(ParseY<Decimal64>(), exactY);
                CheckBoth(ParseY<NaFloat<Decimal64>>(), exactY);
                CheckBoth(ParseY<Decimal128>(), exactY);
                CheckBoth(ParseY<NaFloat<Decimal128>>(), exactY);

                if (exponentY is > -28 and < 10)
                {
                    CheckBoth(ParseY<decimal>(), exactY);
                }

                if (exponentY is >= 0 and < 10)
                {
                    CheckBoth(ParseY<long>(), exactY);
                    CheckBoth(ParseY<NaInt<long>>(), exactY);
                }

                if (exponentY is >= 0 and < 22)
                {
                    CheckBoth(ParseY<Int128>(), exactY);
                    CheckBoth(ParseY<NaInt<Int128>>(), exactY);
                    CheckBoth(ParseY<BigInteger>(), exactY);
                }

                TY[] ParseY<TY>()
                    where TY : struct, INumber<TY>
                {
                    return Array.ConvertAll(digitsY, v => ParseDecimal<TY>(v, exponentY));
                }

                void CheckBoth<TY>(TY[] y, ExactFraction[] fractions)
                    where TY : struct, INumber<TY>
                {
                    var name = $"{typeof(T).Name} and {typeof(TY).Name}, seed {seed}";
                    var gap = (exactX[0] - fractions[0]).ToDouble();

                    foreach (var difference in double.IsFinite(gap) ? [0.0, gap] : new[] { 0.0 })
                    {
                        CheckPaired(exactX, fractions, difference, TTest.Paired(x, y, difference), name);
                        CheckPaired(
                            fractions, exactX, -difference, TTest.Paired(y, x, -difference), $"{name}, exchanged");
                    }
                }
            }
        }
    }

    [Fact]
    public void Paired_OfDecimalsTooLargeForADouble_MatchesTheExactAnswer()
    {
        // The differences between these still fit.
        var digitsX = CreateNear(1_800_000_000_000_000, 1, 6, 1_000);
        var digitsY = CreateNear(1_800_000_000_000_000, 2, 6, 1_000);
        var x = Array.ConvertAll(digitsX, v => ParseDecimal<Decimal64>(v, 294));
        var y = Array.ConvertAll(digitsY, v => ParseDecimal<Decimal128>(v, 294));
        var exactX = Array.ConvertAll(digitsX, v => Exact(v) * PowerOfTen(294));
        var exactY = Array.ConvertAll(digitsY, v => Exact(v) * PowerOfTen(294));

        CheckPaired(exactX, exactY, 0.0, TTest.Paired(x, y), "Decimal64 and Decimal128");
        CheckPaired(exactY, exactX, 0.0, TTest.Paired(y, x), "Decimal128 and Decimal64");
    }

    [Fact]
    public void Paired_OfDecimal64WithTheSameDifferences_HasNoSpread()
    {
        // The difference is 0.3 in each pair of decimals, and rounds the same way only if it rounds once.
        int[] digits = [-31, -12, -2, -1, 1, 5, 18, 27, 44];
        CheckSameDifferences<Decimal64, Decimal64>(digits, -1, 0.3);
        CheckSameDifferences<Decimal64, NaFloat<Decimal64>>(digits, -1, 0.3);
        CheckSameDifferences<Decimal64, Decimal128>(digits, -1, 0.3);
        CheckSameDifferences<Decimal64, decimal>(digits, -1, 0.3);
        CheckSameDifferences<NaFloat<Decimal64>, decimal>(digits, -1, 0.3);

        // A double holds these multiples of a quarter exactly, and an int the whole numbers.
        int[] quarters = [-775, -300, -75, -25, 25, 125, 450, 675, 1_100];
        CheckSameDifferences<Decimal64, double>(quarters, -2, 0.03);
        CheckSameDifferences<NaFloat<Decimal64>, float>(quarters, -2, 0.03);
        CheckSameDifferences<Decimal64, int>(quarters, 0, 3.0);

        // A double would round some of these.
        CheckSameDifferences<Decimal64, long>(quarters, 14, 3e14);
        CheckSameDifferences<Decimal64, NaInt<long>>(quarters, 14, 3e14);
        CheckSameDifferences<Decimal64, Int128>(quarters, 31, 3e31);
        CheckSameDifferences<Decimal64, BigInteger>(quarters, 31, 3e31);
    }

    // In each of the next four tests, the exact difference is the same in both pairs, and a double has to round it or is
    // too short for the values. The two pairs take different ways through the code, which must give the same double.
    [Fact]
    public void Paired_OfDecimal64WithEqualDifferencesAndDifferentSigns_HasNoSpread()
    {
        const double Difference = 10_000_000_000_000_002.0;

        Decimal64[] x =
        [
            ParseDecimal<Decimal64>(10_000_000_000_000_010, 0),
            ParseDecimal<Decimal64>(9_999_999_999_999_997, 0),
        ];
        Decimal64[] y = [ParseDecimal<Decimal64>(8, 0), ParseDecimal<Decimal64>(-5, 0)];

        CheckOneDifference(x, y, Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (NaFloat<Decimal64>)v), Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (double)v), Difference);
    }

    [Fact]
    public void Paired_OfDecimal64AndIntegersOnBothSidesOfTheLimitOfDecimal128_HasNoSpread()
    {
        // The difference is just above the middle of two doubles.
        var difference = ((Int128)1 << 64) + 2_049;
        var large = (Int128)BigInteger.Pow(10, 34);
        Decimal64[] x = [Decimal64.Zero, ParseDecimal<Decimal64>(1, 34)];
        Int128[] y = [-difference, large - difference];

        CheckOneDifference(x, y, (double)difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (NaInt<Int128>)v), (double)difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (BigInteger)v), (double)difference);
    }

    [Fact]
    public void Paired_OfOneDecimal64WithAndWithoutTheZerosAtItsEnd_HasNoSpread()
    {
        Decimal64[] x = [ParseDecimal<Decimal64>(3, -10), ParseDecimal<Decimal64>(3_000_000_000_000_000, -25)];
        var difference = ((new ExactFraction(3, 1) * PowerOfTen(-10)) - 3e-10).ToDouble();

        CheckOneDifference(x, [3e-10, 3e-10], difference);
        CheckOneDifference(x, new NaFloat<double>[] { 3e-10, 3e-10 }, difference);
    }

    [Fact]
    public void Paired_OfDecimal64WithEqualDifferencesInTheMiddleOfTwoDoubles_HasNoSpread()
    {
        // The nearest doubles end in 832 and 834. The first is even in its last bit.
        const double Difference = 9_145_410_029_999_832.0;

        Decimal64[] x =
        [
            ParseDecimal<Decimal64>(9_145_410_029_999_833, 0),
            ParseDecimal<Decimal64>(3_000_000_000, -9),
        ];
        long[] y = [0, -9_145_410_029_999_830];
        CheckOneDifference(x, y, Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (NaInt<long>)v), Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (Int128)v), Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (decimal)v), Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (Decimal128)v), Difference);
        CheckOneDifference(x, Array.ConvertAll(y, v => (Decimal64)v), Difference);
    }

    [Fact]
    public void Paired_OfDecimal64_TreatsSpecialValuesLikeDoubles()
    {
        Check<double>();
        Check<NaFloat<double>>();
        Check<Decimal64>();
        Check<NaFloat<Decimal64>>();
        Check<Decimal128>();

        static void Check<TY>()
            where TY : struct, INumber<TY>
        {
            Assert.All(
                [1.0, 0.0, double.PositiveInfinity, double.NegativeInfinity, double.NaN],
                first => Assert.All(
                    [1.0, double.PositiveInfinity, double.NegativeInfinity, double.NaN],
                    second =>
                    {
                        double[] x = [first, 2.0, 5.0];
                        double[] y = [second, 2.0, 3.0];
                        var expected = TTest.Paired(x, y);
                        var actual = TTest.Paired(
                            Array.ConvertAll(x, Decimal64.CreateChecked), Array.ConvertAll(y, TY.CreateChecked));
                        var exchanged = TTest.Paired(
                            Array.ConvertAll(y, TY.CreateChecked), Array.ConvertAll(x, Decimal64.CreateChecked));

                        Assert.Equal(expected.Estimate, actual.Estimate);
                        Assert.Equal(expected.Statistic, actual.Statistic);
                        Assert.Equal(-expected.Estimate, exchanged.Estimate);
                        Assert.Equal(-expected.Statistic, exchanged.Statistic);
                    }));
        }
    }

    [Fact]
    public void TTests_OfCloseValuesOfTwoTypes_MatchTheExactAnswer()
    {
        // A double keeps about 17 of these digits, and the samples differ only in the last few.
        var digits = (BigInteger)1_234_567_890_123_456_789_012_345_678m;
        Check<decimal, Decimal128>(digits, -18);
        Check<decimal, NaFloat<Decimal128>>(-digits, -27);
        Check<Decimal128, NaFloat<Decimal128>>(digits * 1_000_000, -50);
        Check<decimal, Int128>(digits, 0);
        Check<decimal, BigInteger>(-digits, 0);
        Check<Decimal128, Int128>(digits * 1_000_000, 0);
        Check<Decimal128, NaInt<Int128>>(-digits * 1_000_000, 0);

        // The mean lies about 2⁶⁶ from the nearest double, so its remainder has too many digits for another one.
        var origin = (BigInteger.One << 120) + ((BigInteger.One << 66) / 3);
        Check<Int128, BigInteger>(origin, 0);
        Check<Int128, UInt128>(origin, 0);
        Check<Int128, NaInt<Int128>>(-origin, 0);
        Check<UInt128, BigInteger>((BigInteger)UInt128.MaxValue - 1_000, 0);
        Check<long, ulong>((BigInteger)long.MaxValue - 1_000, 0);
        Check<long, Int128>((BigInteger)long.MinValue + 1_000, 0);

        // These are too large for a double, but the differences between them are not.
        Check<Decimal128, BigInteger>(digits * 1_000_000, 290);

        static void Check<TX, TY>(BigInteger start, int exponent)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            for (var seed = 0; seed < Samples / 5; seed++)
            {
                var limit = seed % 2 == 0 ? 10 : 1_000;
                var digitsX = CreateNear(start, 2 * seed, 3 + (seed % 7), limit);
                var digitsY = CreateNear(start, (2 * seed) + 1, 3 + (seed % 5), limit);

                CheckBothOrders(
                    Array.ConvertAll(digitsX, v => ParseDecimal<TX>(v, exponent)),
                    Array.ConvertAll(digitsY, v => ParseDecimal<TY>(v, exponent)),
                    Array.ConvertAll(digitsX, v => Exact(v) * PowerOfTen(exponent)),
                    Array.ConvertAll(digitsY, v => Exact(v) * PowerOfTen(exponent)),
                    $"{typeof(TX).Name} and {typeof(TY).Name}, seed {seed}");
            }
        }
    }

    [Fact]
    public void TTests_OfDecimalsAndTheNearestDoubles_MatchTheExactAnswer()
    {
        Check<decimal>(-23);
        Check<Decimal128>(-23);
        Check<NaFloat<Decimal128>>(-23);

        // A decimal has 28 places, so it keeps only 17 digits of these doubles.
        Check<decimal>(-28);

        static void Check<T>(int exponent)
            where T : struct, INumber<T>
        {
            for (var seed = 0; seed < Samples; seed++)
            {
                var start = new BigInteger(123_456_789_012_345_678) + (987_654_321_987L * seed);
                var digits = CreateNear(start, seed, 3 + (seed % 7), 1_000);
                var x = Array.ConvertAll(digits, v => ParseDecimal<T>(v, exponent));
                var exactX = Array.ConvertAll(digits, v => Exact(v) * PowerOfTen(exponent));
                var y = Array.ConvertAll(exactX, v => v.ToDouble());

                CheckBothOrders(x, y, exactX, Fractions(y), $"{typeof(T).Name}, seed {seed}");
            }
        }
    }

    [Fact]
    public void Paired_OfTwoTypesWithTheSameDifferences_HasNoSpread()
    {
        // The difference is 0.3 in each pair of decimals, and rounds the same way only if it rounds once.
        int[] digits = [-31, -12, -2, -1, 1, 5, 18, 27, 44, 77_109];
        CheckSameDifferences<decimal, Decimal128>(digits, -1, 0.3);
        CheckSameDifferences<decimal, NaFloat<Decimal128>>(digits, -1, 0.3);
        CheckSameDifferences<Decimal128, NaFloat<Decimal128>>(digits, -1, 0.3);

        // A double holds these multiples of a quarter exactly, and an integer type the whole numbers.
        int[] quarters = [-775, -300, -75, -25, 25, 125, 450, 675, 1_100];
        CheckSameDifferences<decimal, double>(quarters, -2, 0.03);
        CheckSameDifferences<Decimal128, NaFloat<double>>(quarters, -2, 0.03);
        CheckSameDifferences<Decimal128, Int128>(quarters, 31, 3e31);
        CheckSameDifferences<Int128, BigInteger>(quarters, 34, 3e34);

        CheckGap<decimal, int>(-34.3m);
        CheckGap<decimal, long>(8.3108259m);
        CheckGap<Decimal128, int>(-34.3m);
        CheckGap<Decimal128, Int128>(8.3108259m);

        // Each of these doubles has 44 binary places, and a decimal rounds it to 28 places or fewer.
        int[] whole = [0, 1, 37, 255];
        var part = double.ScaleB(0xB33_3333_3333, -44);
        var doubles = Array.ConvertAll(whole, v => v + part);

        for (var places = 1; places <= 25; places++)
        {
            var above = Math.Round((decimal)part, places) + (places % 2 == 0 ? 1e-12m : 0m);
            var x = Array.ConvertAll(whole, v => v + above);
            CheckNoSpread(TTest.Paired(x, doubles));
            CheckNoSpread(TTest.Paired(doubles, x));
            CheckNoSpread(TTest.Paired(Array.ConvertAll(x, v => (Decimal128)v), doubles));
        }

        static void CheckGap<TX, TY>(decimal gap)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            int[] y = [-40, -9, -1, 0, 1, 2, 25, 30, 1_000];
            var x = Array.ConvertAll(y, v => TX.CreateChecked(v + gap));
            var other = Array.ConvertAll(y, TY.CreateChecked);
            CheckNoSpread(TTest.Paired(x, other));
            CheckNoSpread(TTest.Paired(other, x));
            Assert.Equal((double)gap, TTest.Paired(x, other).Estimate);
        }

        static void CheckNoSpread(TTestResult result)
        {
            Assert.NotEqual(0.0, result.Estimate);
            Assert.Equal(0.0, result.StandardError);
            Assert.True(double.IsInfinity(result.Statistic));
        }
    }

    [Fact]
    public void Paired_OfOneTypeWithTheSameDifferences_HasNoSpread()
    {
        // The signs differ in only some of the pairs, and those used to round twice.
        CheckDecimals<decimal>();
        CheckDecimals<Decimal128>();
        CheckDecimals<NaFloat<Decimal128>>();

        CheckIntegers<long>();
        CheckIntegers<Int128>();
        CheckIntegers<BigInteger>();
        CheckIntegers<NaInt<long>>();

        if (Environment.Is64BitProcess)
        {
            CheckIntegers<nint>();
        }

        static void CheckDecimals<T>()
            where T : struct, INumber<T>
        {
            T[] x = [Parse<T>("-1.0"), Parse<T>("-0.1"), Parse<T>("0.7"), Parse<T>("249.3")];
            T[] y = [Parse<T>("-0.2"), Parse<T>("0.7"), Parse<T>("1.5"), Parse<T>("250.1")];
            CheckOneDifference(x, y, -0.8);
        }

        static void CheckIntegers<T>()
            where T : struct, INumber<T>
        {
            const long Difference = 97_710_067_410_471_578;

            long[] values = [97_426_821_665_023_493, 93_854_017_638_818_610, 146_202_807_019_633_564];
            var x = Array.ConvertAll(values, T.CreateChecked);
            var y = Array.ConvertAll(values, v => T.CreateChecked(v - Difference));
            CheckOneDifference(x, y, Difference);
        }
    }

    [Fact]
    public void Paired_OfDecimalsWithExtraZeros_HasNoSpread()
    {
        // Each difference is exactly between two doubles. The conversion that .NET provides can round it either way,
        // depending on the zeros after the decimal point.
        Decimal128[] x = [Parse<Decimal128>("91454885554682792"), Parse<Decimal128>("91454885554682792.0000")];
        Decimal128[] zeros = [Parse<Decimal128>("0"), Parse<Decimal128>("0")];
        Assert.Equal(0.0, TTest.Paired(x, zeros).StandardError);
        Assert.Equal(0.0, TTest.Paired(x, new decimal[2]).StandardError);

        Decimal32[] large = [Parse<Decimal32>("9.1E15"), Parse<Decimal32>("9.1E15")];
        Decimal32[] small = [Parse<Decimal32>("3"), Parse<Decimal32>("3.0000")];
        Assert.Equal(0.0, TTest.Paired(large, small).StandardError);
    }

    [Fact]
    public void ExactUnits_Subtract_GivesTheNearestDouble()
    {
        // 1 + 2⁻⁵³ lies halfway between two doubles. The first decimal is just above it and the second just below.
        var one = BigInteger.Pow(10, 33);
        var above = ParseDecimal<Decimal128>(one + 111_022_302_462_515_655, -33);
        var below = ParseDecimal<Decimal128>(one + 111_022_302_462_515_654, -33);

        Assert.Equal(Math.BitIncrement(1.0), ExactUnits.Subtract(above, 0.0, 1.0));
        Assert.Equal(-Math.BitIncrement(1.0), ExactUnits.Subtract(0.0, above, 1.0));
        Assert.Equal(1.0, ExactUnits.Subtract(below, 0.0, 1.0));
        Assert.Equal(-0.5, ExactUnits.Subtract(0.0, below, 0.5));

        // The smallest double is 2⁻¹⁰⁷⁴. These lie just above and just below half of it.
        above = ParseDecimal<Decimal128>(24_703_282_292_062_328, -340);
        below = ParseDecimal<Decimal128>(24_703_282_292_062_327, -340);

        Assert.Equal(double.Epsilon, ExactUnits.Subtract(above, 0.0, 1.0));
        Assert.Equal(-double.Epsilon, ExactUnits.Subtract(0.0, above, 1.0));
        Assert.Equal(0.0, ExactUnits.Subtract(below, 0.0, 1.0));
        Assert.Equal(double.Epsilon, ExactUnits.Subtract(below, 0.0, 2.0));
        Assert.Equal(0.0, ExactUnits.Subtract(above, 0.0, 0.5));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ExactUnits_Divide_RoundsOnce(int sign)
    {
        // These lie halfway between two doubles. The first tie goes to the double below it, and the second to the one
        // above it. A quotient just beside a tie must not follow it.
        var first = ((BigInteger.One << 53) + 1) * 4096;
        var second = ((BigInteger.One << 53) + 3) * 4096;

        Check(9007199254740992, first - 1);
        Check(9007199254740992, first);
        Check(9007199254740994, first + 1);
        Check(9007199254740994, second - 1);
        Check(9007199254740996, second);
        Check(9007199254740996, second + 1);

        void Check(double expected, BigInteger numerator)
        {
            Assert.Equal(sign * expected, ExactUnits.Divide(sign * numerator, 4096));

            // The distance of a whole number from zero is that number, 4096 times the quotient.
            var (value, exponent) = ExactUnits.GetDistance((Int128)(sign * numerator), 0.0, 0.0);
            Assert.Equal(sign * expected * 4096, Math.ScaleB(value, exponent));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ExactUnits_Divide_BelowTheNormalRange_RoundsOnce(int sign)
    {
        // The smallest double is 2⁻¹⁰⁷⁴. These are 5/2 of it and a little more, and 3/2 of it and a little less.
        var denominator = BigInteger.One << (60 + 1074);

        Assert.Equal(sign * 3 * double.Epsilon, ExactUnits.Divide(sign * ((new BigInteger(5) << 59) + 1), denominator));
        Assert.Equal(sign * double.Epsilon, ExactUnits.Divide(sign * ((new BigInteger(3) << 59) - 1), denominator));
    }

    [Fact]
    public void Paired_OfTwoTypes_KeepsTheSmallestDifference()
    {
        // The first difference is just over half of the smallest double, or just under, or far less. The other is zero. A
        // double would hold only the first, rounded up.
        foreach (var exponent in new[] { -340, -341, -400, -6170 })
        {
            foreach (var digits in new[] { 24_703_282_292_062_328, 24_703_282_292_062_327 })
            {
                Decimal128[] x = [ParseDecimal<Decimal128>(digits, exponent), 1];
                double[] y = [0.0, 1.0];

                Assert.Equal(1.0, TTest.Paired(x, y).Statistic, 1e-15);
                Assert.Equal(-1.0, TTest.Paired(y, x).Statistic, 1e-15);
            }
        }
    }

    [Theory]
    // The digits and the power of ten from which each sample starts. A double holds fewer digits below about 1e-308, and
    // nothing below about 5e-324.
    [InlineData(0, -285, 0, -285)]
    [InlineData(0, -292, 0, -292)]
    [InlineData(0, -308, 0, -308)]
    [InlineData(0, -321, 12, -321)]
    [InlineData(-4, -324, 3, -324)]
    [InlineData(0, -326, 0, -326)]
    [InlineData(0, -398, 5, -398)]
    // The values themselves are larger, but not the distances between them.
    [InlineData(1_234_567_890_123_450, -330, 1_234_567_890_123_470, -330)]
    [InlineData(1_234_567_890_123_450, -330, -2_345_678_901_234_560, -330)]
    [InlineData(1_234_567_890_123_450, -398, 1_234_567_890_123_450, -398)]
    // The samples differ in size.
    [InlineData(0, -330, 0, -310)]
    [InlineData(0, -390, 5_000, -295)]
    public void TTests_OfDecimalsTooSmallForADouble_MatchTheExactAnswer(
        long startX, int exponentX, long startY, int exponentY)
    {
        Check<Decimal64, Decimal64>();
        Check<Decimal128, Decimal128>();
        Check<NaFloat<Decimal64>, NaFloat<Decimal64>>();
        Check<NaFloat<Decimal128>, NaFloat<Decimal128>>();
        Check<Decimal64, Decimal128>();
        Check<Decimal64, double>();
        Check<double, Decimal128>();

        void Check<TX, TY>()
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            for (var seed = 0; seed < 8; seed++)
            {
                var limit = seed % 2 == 0 ? 10 : 1_000;
                var (x, exactX) = Create<TX>(startX, exponentX, 2 * seed, 3 + (seed % 4), limit);
                var (y, exactY) = Create<TY>(startY, exponentY, (2 * seed) + 1, 5, limit);
                CheckSmall(x, y, exactX, exactY, $"{typeof(TX).Name} and {typeof(TY).Name}, seed {seed}");
            }
        }
    }

    [Theory]
    [InlineData(0, 7, -700)]
    [InlineData(0, 7, -6_170)]
    [InlineData(-1_234_567_890_123_450, 1_234_567_890_123_450, -6_170)]
    public void TTests_OfTheSmallestDecimal128Values_MatchTheExactAnswer(long startX, long startY, int exponent)
    {
        for (var seed = 0; seed < 4; seed++)
        {
            var (x, exactX) = Create<Decimal128>(startX, exponent, 2 * seed, 3 + seed, 10);
            var (y, exactY) = Create<Decimal128>(startY, exponent, (2 * seed) + 1, 5, 10);
            CheckSmall(x, y, exactX, exactY, $"Seed {seed}");
        }
    }

    [Fact]
    public void TTests_OfSmallDecimalsAndIntegers_MatchTheExactAnswer()
    {
        // Only the decimals have any spread.
        var (x, exactX) = Create<Decimal64>(4, -330, 1, 5, 10);
        var zeros = Fractions(new double[4]);
        CheckSmall(x, new int[4], exactX, zeros, "Decimal64 and int");
        CheckSmall(x, new BigInteger[4], exactX, zeros, "Decimal64 and BigInteger");
    }

    [Fact]
    public void TTests_OfEqualDecimalsTooSmallForADouble_FindTheirDistance()
    {
        Check<Decimal64>(-330);
        Check<Decimal64>(-398);
        Check<Decimal128>(-330);
        Check<Decimal128>(-6_176);

        static void Check<T>(int exponent)
            where T : struct, INumber<T>
        {
            var one = ParseDecimal<T>(1, exponent);
            T[] x = [one, one, one];
            T[] y = [one + one, one + one, one + one];
            T[] zeros = new T[3];

            Assert.Equal((double.PositiveInfinity, 0.0), GetResult(TTest.OneSample<T>(x, 0.0)));
            Assert.Equal((double.NegativeInfinity, 0.0), GetResult(TTest.OneSample<T>(Array.ConvertAll(x, v => -v), 0.0)));
            Assert.Equal((double.NaN, double.NaN), GetResult(TTest.OneSample<T>(zeros, 0.0)));
            Assert.Equal((double.PositiveInfinity, 0.0), GetResult(TTest.Paired(y, x)));
            Assert.Equal((double.NegativeInfinity, 0.0), GetResult(TTest.Paired(x, y)));
            Assert.Equal((double.NaN, double.NaN), GetResult(TTest.Paired(x, x)));
            Assert.Equal((double.PositiveInfinity, 0.0), GetResult(TTest.TwoSample(y, x)));
            Assert.Equal((double.NaN, double.NaN), GetResult(TTest.TwoSample(x, x)));
        }

        static (double Statistic, double PValue) GetResult(TTestResult result) => (result.Statistic, result.PValue);
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-322)]
    [InlineData(-330)]
    [InlineData(-390)]
    public void TwoSample_OfSmallDecimalsAndNativeNumbers_KeepsTheirDistance(int exponent)
    {
        int[] whole = [6, 9, 7, 12];
        var expected = TTest.TwoSample(whole, new int[4]);

        Check<Decimal64>();
        Check<Decimal128>();

        void Check<T>()
            where T : struct, INumber<T>
        {
            var small = Array.ConvertAll(whole, v => ParseDecimal<T>(v, exponent));
            var zeros = new NFloat[4];

            var test = TTest.TwoSample(small, zeros);
            Assert.Equal(expected.Statistic, test.Statistic, 1e-13);
            Assert.Equal(expected.PValue, test.PValue, 1e-14);

            test = TTest.TwoSample(zeros, small);
            Assert.Equal(-expected.Statistic, test.Statistic, 1e-13);
            Assert.Equal(expected.PValue, test.PValue, 1e-14);
        }
    }

    [Theory]
    [InlineData("0.3")]
    [InlineData("3e-300")]
    [InlineData("3e-310")]
    [InlineData("3e-320")]
    [InlineData("3e-323")]
    public void Paired_OfDecimalsThatAllDifferByTheValueTested_FindsNoDistance(string difference)
    {
        Check<Decimal64>();
        Check<Decimal128>();

        void Check<T>()
            where T : struct, INumber<T>
        {
            var step = T.Parse(difference, System.Globalization.CultureInfo.InvariantCulture);
            T[] x = [step, step + step, step + step + step];
            T[] y = [T.Zero, step, step + step];
            var tested = double.Parse(difference, System.Globalization.CultureInfo.InvariantCulture);

            Assert.Equal(double.NaN, TTest.Paired(x, y, tested).Statistic);
            Assert.Equal(double.NaN, TTest.Paired(y, x, -tested).PValue);
            Assert.Equal(double.PositiveInfinity, TTest.Paired(x, y, double.BitDecrement(tested)).Statistic);
            Assert.Equal(double.NegativeInfinity, TTest.Paired(x, y, double.BitIncrement(tested)).Statistic);
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    [InlineData(0.5)]
    [InlineData(1e100)]
    [InlineData(1e-300)]
    public void Paired_OfDifferencesThatVaryAfterTheDigitsOfADouble_MatchesOneSample(double tested)
    {
        // The differences are one, two and three units from the value tested, so t is 2√3, and with two degrees of freedom
        // the p-value is 1 - √(12 / 14).
        var start = (Decimal128)tested;
        var unit = Decimal128.Abs(start) * ParseDecimal<Decimal128>(1, -18);
        Decimal128[] x = [start + unit, start + (2 * unit), start + (3 * unit)];

        Check(TTest.OneSample<Decimal128>(x, tested));
        Check(TTest.Paired(x, new Decimal128[3], tested));

        // The second values differ too.
        Decimal128[] y = [start, 3 * start, 2 * start];
        Check(TTest.Paired([.. x.Zip(y, (a, b) => a + b)], y, tested));

        void Check(TTestResult test)
        {
            Assert.Equal(Math.Sqrt(12.0), test.Statistic, 1e-14);
            Assert.Equal(1.0 - Math.Sqrt(12.0 / 14.0), test.PValue, 1e-14);
            Assert.Equal(1.0, test.Estimate / tested, 1e-15);
            Assert.Equal(1.0, test.StandardError / (Math.Abs(tested) * 1e-18 / Math.Sqrt(3.0)), 1e-5);
        }
    }

    [Theory]
    // The power of ten of the last digit, and the difference that every pair is near, in those units.
    [InlineData(0, "1234567890123456789")]
    [InlineData(0, "-9007199254740993")]
    [InlineData(0, "40000000")]
    [InlineData(-20, "300000000000000000000")]
    [InlineData(-20, "-123456789012345678901")]
    [InlineData(-340, "300000000000000000000")]
    [InlineData(-6_170, "-123456789012345678901")]
    [InlineData(285, "300000000000000000000")]
    public void Paired_OfDifferencesCloseTogetherForTheirSize_MatchesTheExactAnswer(int exponent, string near)
    {
        var start = BigInteger.Parse(near, CultureInfo.InvariantCulture);

        Check<Decimal128, Decimal128>();
        Check<NaFloat<Decimal128>, Decimal128>();

        if (exponent is 0 or -20)
        {
            Check<decimal, decimal>();
            Check<decimal, Decimal128>();
        }

        if (exponent == 0)
        {
            Check<long, long>();
            Check<Int128, BigInteger>();
            Check<Decimal128, long>();
            Check<BigInteger, double>();
        }

        void Check<TX, TY>()
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var count = 3 + (seed % 5);
                var second = CreateNear(0, 2 * seed, count, 1_000);
                var first = CreateNear(start, (2 * seed) + 1, count, 10).Zip(second, (a, b) => a + b).ToArray();
                var x = Array.ConvertAll(first, v => ParseDecimal<TX>(v, exponent));
                var y = Array.ConvertAll(second, v => ParseDecimal<TY>(v, exponent));
                ExactFraction[] exact = [.. first.Zip(second, (a, b) => Exact(a - b) * PowerOfTen(exponent))];
                ExactFraction[] negative = Array.ConvertAll(exact, v => 0L - v);
                var name = $"{typeof(TX).Name} and {typeof(TY).Name}, seed {seed}";

                foreach (var tested in new[] { 0.0, exact[0].ToDouble() })
                {
                    CheckOneSample(exact, tested, TTest.Paired(x, y, tested), 1L, name);
                    CheckOneSample(negative, -tested, TTest.Paired(y, x, -tested), 1L, $"{name}, exchanged");
                }
            }
        }
    }

    [Fact]
    public void Paired_OfDecimal64DifferencesWithMoreDigitsThanADouble_MatchesTheExactAnswer()
    {
        // Each value has at most 16 digits, and the differences have 19. A double this large holds only even numbers.
        var large = Parse<Decimal64>("9007199254740993");
        Decimal64[] x = [large, large + 1, large + 3];
        Decimal64[] y = [Parse<Decimal64>("0.004"), Parse<Decimal64>("0.001"), Parse<Decimal64>("0.002")];
        ExactFraction[] exact = [.. new[] { -4L, 999L, 2_998L }
            .Select(v => Exact(9_007_199_254_740_993) + (Exact(v) * PowerOfTen(-3)))];

        foreach (var tested in new[] { 0.0, 9_007_199_254_740_992.0 })
        {
            CheckOneSample(exact, tested, TTest.Paired(x, y, tested), 1L, $"Tested {tested:R}");
        }
    }

    [Fact]
    public void Paired_OfCloseDifferencesTooLargeForADouble_MatchesTheExactAnswer()
    {
        // Each value fits in a double, but 2e308 does not.
        var large = ParseDecimal<Decimal128>(1, 308);
        var unit = ParseDecimal<Decimal128>(1, 288);
        Decimal128[] x = [large + unit, large + (5 * unit), large + (3 * unit)];
        Decimal128[] y = [-large - unit, -large + unit, -large + (2 * unit)];
        ExactFraction[] exact = [GetExact(2), GetExact(4), GetExact(1)];

        var test = TTest.Paired(x, y);
        CheckOneSample(exact, 0.0, test, 1L, "Large");
        Assert.Equal(double.PositiveInfinity, test.Estimate);

        static ExactFraction GetExact(int units) =>
            (Exact(2) * PowerOfTen(308)) + (Exact(units) * PowerOfTen(288));
    }

    [Fact]
    public void Paired_OfDifferencesThatOnlyRoundingCanSeparate_HasNoSpread()
    {
        CheckThirds<decimal>(0);
        CheckThirds<Decimal128>(0);
        CheckThirds<NaFloat<Decimal128>>(0);
        CheckThirds<Decimal128>(200);
        CheckThirds<Decimal128>(-310);

        // The doubles nearest to these decimals differ from them by less than a double near 100 can show.
        CheckNoSpread(
            [Parse<Decimal128>("100.1"), Parse<Decimal128>("100.2"), Parse<Decimal128>("100.7")],
            [0.1, 0.2, 0.7],
            100.0);
        CheckNoSpread([100.1m, 100.2m, 100.7m], [0.1, 0.2, 0.7], 100.0);
        CheckNoSpread(
            [Parse<Decimal128>("100000000.1"), Parse<Decimal128>("100000000.2")], [0.1f, 0.2f], 1e8);

        static void CheckThirds<T>(int exponent)
            where T : struct, INumber<T>
        {
            // Each value has a different number of places for its third.
            var unit = ParseDecimal<T>(1, exponent);
            T[] y = [T.Zero, unit, unit * T.CreateChecked(33), -unit, unit * T.CreateChecked(1_234)];
            var x = Array.ConvertAll(y, v => ((v * T.CreateChecked(3)) + unit) / T.CreateChecked(3));
            CheckNoSpread(x, y, (PowerOfTen(exponent) / 3L).ToDouble());
        }

        static void CheckNoSpread<TX, TY>(TX[] x, TY[] y, double shared)
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            CheckOneDifference(x, y, shared);
            Assert.Equal(double.PositiveInfinity, TTest.Paired(x, y, shared - Math.Abs(shared)).Statistic);
            Assert.Equal(double.NegativeInfinity, TTest.Paired(x, y, 2.0 * shared).Statistic);
        }
    }

    [Fact]
    public void Paired_OfRoundedDifferencesOnBothSidesOfTheMiddleOfTwoDoubles_HasNoSpread()
    {
        // The difference is 1 + 2⁻⁵³, exactly in the middle. The last value has the fewest places for it, and rounds up.
        const string Places = "000000000000000111022302462515654";
        Decimal128[] x = [Parse<Decimal128>("1." + Places), Parse<Decimal128>("11." + Places[..32]),
            Parse<Decimal128>("101.0000000000000001110223024625157")];
        Decimal128[] y = [0, 10, 100];

        // Either double could be the difference, so neither has any distance from it.
        foreach (var tested in new[] { 1.0, double.BitIncrement(1.0) })
        {
            Assert.Equal((double.NaN, 0.0), Get(TTest.Paired(x, y, tested)));
            Assert.Equal((double.NaN, 0.0), Get(TTest.Paired(y, x, -tested)));
        }

        Assert.Equal((double.PositiveInfinity, 0.0), Get(TTest.Paired(x, y, double.BitDecrement(1.0))));
        Assert.Equal((double.NegativeInfinity, 0.0), Get(TTest.Paired(x, y, 1.0 + 1e-15)));

        static (double Statistic, double StandardError) Get(TTestResult test) => (test.Statistic, test.StandardError);
    }

    [Fact]
    public void Paired_OfDifferencesFurtherApartThanRounding_KeepsTheirSpread()
    {
        // Each value can have rounded by half of 1e-28, so two differences can be up to 2e-28 apart without a spread.
        const decimal Unit = 1e-28m;
        decimal[] y = [0.1m, 0.2m, 0.7m];

        Assert.Equal(double.PositiveInfinity, TTest.Paired(Create(0, 1, 1), y).Statistic);
        Check([0, 2, 4]);
        Check([0, 2, 1]);

        void Check(int[] units)
        {
            var origin = (ExactFraction)(1m / 3m);
            var exact = Array.ConvertAll(units, v => origin + (v * (ExactFraction)Unit));
            CheckOneSample(exact, 1.0 / 3.0, TTest.Paired(Create(units), y, 1.0 / 3.0), 1L, string.Join(", ", units));
        }

        decimal[] Create(params int[] units) => [.. y.Zip(units, (v, unit) => v + (1m / 3m) + (unit * Unit))];
    }

    [Fact]
    public void Paired_OfAFarAndTwoClosePairs_FindsTheSameSpreadInEitherOrder()
    {
        // The last two differences are 2e-33 apart, and rounding moves each by at most half of 1e-33. Both are so far from
        // the first that their distances from it are the same double. Of three distances -1, 0 and 0, t is half the first
        // from the middle value, so testing 1 gives t = 1.
        Decimal128[] x = [Parse<Decimal128>("2.5000000000000001"), 1, 1 + ParseDecimal<Decimal128>(2, -33)];
        double[] y = [1.5, 0.0, 0.0];

        for (var order = 0; order < 2; order++)
        {
            var test = TTest.Paired(x, y, 1.0);
            Assert.Equal(1.0, test.Statistic, 1e-14);
            Assert.Equal(1.0 - Math.Sqrt(1.0 / 3.0), test.PValue, 1e-14);
            Array.Reverse(x);
            Array.Reverse(y);
        }
    }

    [Fact]
    public void Paired_OfDifferencesThatOnlyRoundingCanSeparate_HasOneEstimateForEveryTestedValue()
    {
        // The differences are 8e-16 and 10e-16 above 10, and the middle between 10 and the next double is at 8.9e-16. Their
        // mean is just above it.
        var next = double.BitIncrement(10.0);
        decimal[] x = [11.5000000000000008m, 12.500000000000001m];
        double[] y = [1.5, 2.5];

        for (var order = 0; order < 2; order++)
        {
            foreach (var (tested, statistic) in new[]
            {
                (0.0, double.PositiveInfinity),
                (double.BitDecrement(10.0), double.PositiveInfinity),
                (10.0, double.NaN),
                (next, double.NaN),
                (double.BitIncrement(next), double.NegativeInfinity),
            })
            {
                var test = TTest.Paired(x, y, tested);
                Assert.Equal((statistic, next, 0.0), (test.Statistic, test.Estimate, test.StandardError));
            }

            Array.Reverse(x);
            Array.Reverse(y);
        }
    }

    [Fact]
    public void Paired_NearAPowerOfTheBase_AllowsForTheCloserValuesBelowIt()
    {
        // A number that rounds to the double 0.5 can be 2⁻⁵⁵ below it, and 2⁻⁵⁴ above. To share a difference, the numbers
        // behind 0.5 and 0.25 would have to move toward each other by 7.5e-17, and they can move by 5.6e-17.
        decimal[] x = [3.0000000000000002m, 2.750000000000000275m];
        double[] y = [0.5, 0.25];
        Assert.Equal(19.0 / 3.0, TTest.Paired(x, y, 2.5).Statistic, 1e-13);
        Assert.Equal(-19.0 / 3.0, TTest.Paired(y, x, -2.5).Statistic, 1e-13);

        // Moving them apart instead leaves room for 2⁻⁵⁴ + 2⁻⁵⁶, or 6.9e-17.
        Assert.Equal(double.PositiveInfinity, TTest.Paired([3.0000000000000002675m, 2.7500000000000002m], y).Statistic);
        Assert.True(double.IsFinite(TTest.Paired([3.000000000000000275m, 2.7500000000000002m], y).Statistic));

        // A number that rounds to the Decimal64 0.1 can be 0.5e-17 below it, and 5e-17 above. One that rounds to 0.3 can be
        // 5e-17 away on both sides.
        Decimal64[] first = [Parse<Decimal64>("0.1"), Parse<Decimal64>("0.3")];
        Assert.Equal(double.PositiveInfinity, TTest.Paired(first, Create("-0.69999999999999995")).Statistic);
        Assert.True(double.IsFinite(TTest.Paired(first, Create("-0.69999999999999994")).Statistic));
        Assert.Equal(double.PositiveInfinity, TTest.Paired(first, Create("-0.70000000000000009")).Statistic);

        static Decimal128[] Create(string last) => [Parse<Decimal128>("-0.9"), Parse<Decimal128>(last)];
    }

    [Fact]
    public void PairRounding_OfRangesThatOnlyTouch_DoesNotExplainTheSpread()
    {
        // The double 2⁵³ + 2 stands for the numbers between 2⁵³ + 1 and 2⁵³ + 3, but not for those two. The double 3 is exact.
        const long Large = 1L << 53;
        const double Rounded = Large + 2.0;

        // The first difference is 2. The second is between 2 and 4, then between 0 and 2, then between 1 and 3.
        Assert.False(PairRounding.CanExplainSpread<long, double>([5, Large + 5], [3, Rounded]));
        Assert.False(PairRounding.CanExplainSpread<long, double>([Large + 5, 5], [Rounded, 3]));
        Assert.False(PairRounding.CanExplainSpread<long, double>([5, Large + 3], [3, Rounded]));
        Assert.False(PairRounding.CanExplainSpread<long, double>([Large + 3, 5], [Rounded, 3]));
        Assert.True(PairRounding.CanExplainSpread<long, double>([5, Large + 4], [3, Rounded]));

        // One difference is between 0 and 2, and the other between 2 and 4. The next double is 2⁵³ + 4.
        Assert.False(PairRounding.CanExplainSpread<long, double>([Large + 3, Large + 7], [Rounded, Large + 4.0]));
        Assert.True(PairRounding.CanExplainSpread<long, double>([Large + 3, Large + 6], [Rounded, Large + 4.0]));
    }

    [Fact]
    public void Paired_WithWholeNumbers_CountsThemAsExact()
    {
        // The differences are one, two and three units from the value tested, as in the test against one sample.
        var unit = ParseDecimal<Decimal128>(1, -18);
        Decimal128[] x = [2 + unit, 3 + (2 * unit), 1 + (3 * unit)];

        Check<double>();
        Check<float>();
        Check<Half>();
        Check<Decimal64>();
        Check<Decimal32>();

        void Check<T>()
            where T : struct, INumber<T>
        {
            T[] y = [T.One, T.One + T.One, T.Zero];
            Assert.Equal(Math.Sqrt(12.0), TTest.Paired(x, y, 1.0).Statistic, 1e-14);
            Assert.Equal(-Math.Sqrt(12.0), TTest.Paired(y, x, -1.0).Statistic, 1e-14);
        }
    }

    [Fact]
    public void Paired_WithWholeNumbersTooLargeForThousandths_AllowsForTheirRounding()
    {
        // From 2⁴³ a double is at least 2⁻⁹ from the next one. Below that the gap is 2⁻¹⁰. A Decimal64 has 16 digits.
        Assert.True(double.IsFinite(GetStatistic([(1L << 43) - 1.0, (1L << 43) - 2.0])));
        Assert.Equal(double.PositiveInfinity, GetStatistic([(1L << 43) + 0.0, (1L << 43) + 1.0]));
        Assert.True(double.IsFinite(GetStatistic([Parse<Decimal64>("9999999999999"), Parse<Decimal64>("9999999999998")])));
        Assert.Equal(double.PositiveInfinity, GetStatistic([Parse<Decimal64>("10000000000001"), Parse<Decimal64>("10000000000002")]));

        static double GetStatistic<T>(T[] y)
            where T : struct, INumber<T>
        {
            // The differences are 1e17 and 0.0001 more.
            var large = ParseDecimal<Decimal128>(1, 17);
            Decimal128[] x = [Decimal128.CreateChecked(y[0]) + large, Decimal128.CreateChecked(y[1]) + large];
            x[1] += ParseDecimal<Decimal128>(1, -4);
            return TTest.Paired(x, y).Statistic;
        }
    }

    [Fact]
    public void PairRounding_OfOneDifferenceBeforeRounding_ExplainsTheSpread()
    {
        Check<Decimal128, Decimal128>();
        Check<decimal, decimal>();
        Check<Decimal64, Decimal128>();
        Check<Decimal32, decimal>();
        Check<decimal, double>();
        Check<Decimal128, float>();
        Check<NaFloat<Half>, Decimal64>();
        Check<double, double>();

        static void Check<TX, TY>()
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            var count = 0;

            for (var trial = 0; trial < 500; trial++)
            {
                // Every number has 40 places. Some are just below or above a power of ten or two.
                var shared = Create(5 * trial);
                BigInteger[] second = [.. Enumerable.Range((5 * trial) + 1, 4).Select(Create)];
                var y = Array.ConvertAll(second, v => ParseDecimal<TY>(v, -40));
                var x = Array.ConvertAll(second, v => ParseDecimal<TX>(v + shared, -40));

                // The rule counts these as exact, and they are not.
                if (x.Any(TX.IsInteger) || y.Any(TY.IsInteger))
                {
                    continue;
                }

                count++;
                Assert.True(
                    PairRounding.CanExplainSpread<TX, TY>(x, y)
                        || x.Distinct().Count() == 1
                        || y.Distinct().Count() == 1,
                    $"{typeof(TX).Name} and {typeof(TY).Name}, trial {trial}");

                // The values are below 20, so none of these types rounds them by as much as a half.
                x[0] += TX.One;
                Assert.False(PairRounding.CanExplainSpread<TX, TY>(x, y));
            }

            Assert.InRange(count, 250, 500);

            static BigInteger Create(int seed)
            {
                var choices = GeneratedSamples.CreateChoices(seed, 8, 1_000);
                var start = (choices[0] % 3) switch
                {
                    0 => BigInteger.Pow(10, 40) >> (1 + (choices[1] % 4)),
                    1 => BigInteger.Pow(10, 36 + (choices[1] % 4)),
                    _ => (BigInteger)decimal.MaxValue * BigInteger.Pow(10, 12),
                };

                // The first digits are at a place from the 19th to the 40th.
                var digits = choices[2..7].Aggregate(BigInteger.Zero, (sum, v) => (1_000 * sum) + v)
                    * BigInteger.Pow(10, choices[7] % 22);
                return (choices[1] < 500 ? 1 : -1) * (start + (choices[7] < 500 ? digits : -digits));
            }
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    public void Paired_OfIntegersNearTheLargestDouble_RoundsTheEstimateOnce(double sign)
    {
        // The offsets from the largest double add up to zero. Rounding the first value on its own would take the sum past it.
        var largest = new BigInteger(sign * double.MaxValue);
        var unit = new BigInteger(sign) << 968;
        BigInteger[] x = [largest - (12 * unit), .. Enumerable.Repeat(largest + (3 * unit), 4)];

        for (var order = 0; order < 2; order++)
        {
            var test = TTest.Paired(x, new BigInteger[5], sign * double.MaxValue);
            Assert.Equal((0.0, sign * double.MaxValue), (test.Statistic, test.Estimate));
            Array.Reverse(x);
        }
    }

    [Fact]
    public void Paired_WithOneConstantSample_KeepsEverySpread()
    {
        // The double 0.1 is further from the decimal than these values are from each other. It moves all the differences by
        // the same amount, so it cannot be the reason that they vary.
        int[] units = [1, 2, 3, 5];
        var x = Array.ConvertAll(units, v => Parse<Decimal128>("100.1") + ParseDecimal<Decimal128>(v, -18));
        var exact = Array.ConvertAll(units, v => (Exact(1_001) * PowerOfTen(-1)) + (Exact(v) * PowerOfTen(-18)) - 0.1);

        double[] y = [0.1, 0.1, 0.1, 0.1];

        foreach (var tested in new[] { 0.0, 100.0 })
        {
            CheckOneSample(exact, tested, TTest.Paired(x, y, tested), 1L, $"Tested {tested:R}");
        }
    }

    [Fact]
    public void TTests_OfSmallDecimalsAgainstALargeValue_KeepAStatisticThatFitsInADouble()
    {
        // The mean is zero and the standard error 1.5e-308, so t is -2.5 / 1.5e-308. With one degree of freedom the
        // p-value is 2 / (π|t|) this far out.
        var unit = ParseDecimal<Decimal128>(15, -309);
        Decimal128[] x = [-unit, unit];
        Decimal128[] zeros = [0, 0];
        var expected = -(2.5 / 1.5) * 1e308;

        foreach (var sign in new[] { 1, -1 })
        {
            Check(TTest.OneSample<Decimal128>(x, sign * 2.5), sign);
            Check(TTest.Paired(x, zeros, sign * 2.5), sign);
            Check(TTest.TwoSample(x, zeros, sign * 2.5, equalVariances: false), sign);
        }

        // Ten times as far is too large.
        Assert.Equal((double.NegativeInfinity, 0.0, 0.0), Get(TTest.Paired(x, zeros, 25.0)));

        void Check(TTestResult test, int sign)
        {
            Assert.Equal(1.0, test.Statistic / (sign * expected), 1e-14);
            Assert.Equal(1.0, test.PValue * Math.PI * (Math.Abs(expected) / 2.0), 1e-12);
            Assert.Equal(0.0, test.Estimate);
            Assert.Equal(1.5e-308, test.StandardError, 1e-322);
        }

        static (double Statistic, double PValue, double Estimate) Get(TTestResult test) =>
            (test.Statistic, test.PValue, test.Estimate);
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void TTests_OfSmallDecimalsAgainstAValueThatIsNotFinite_MatchThoseOfDoubles(double tested)
    {
        double[] x = [3, 1, 8];
        double[] y = [2, 5, 1];
        var unit = ParseDecimal<Decimal64>(1, -330);
        var smallX = Array.ConvertAll(x, v => (Decimal64)v * unit);
        var smallY = Array.ConvertAll(y, v => (Decimal64)v * unit);

        Assert.Equal(TTest.OneSample(x, tested).Statistic, TTest.OneSample(smallX, tested).Statistic);
        Assert.Equal(TTest.Paired(x, y, tested).Statistic, TTest.Paired(smallX, smallY, tested).Statistic);
        Assert.Equal(TTest.TwoSample(x, y, tested).Statistic, TTest.TwoSample(smallX, smallY, tested).Statistic);
    }

    [Fact]
    public void TwoSample_OfTwoTypes_KeepsATinyMeanWhenAConstantCancelsTheDifference()
    {
        Check<decimal>();
        Check<Decimal128>();
        Check<Decimal64>();
        Check<Decimal32>();

        static void Check<T>()
            where T : struct, INumber<T>
        {
            // The distance is minus half of the smallest double, and the standard error is half of it.
            T[] x = [T.One, T.One];
            double[] y = [0.0, double.Epsilon];

            foreach (var equal in new[] { false, true })
            {
                Assert.Equal(-1.0, TTest.TwoSample(x, y, 1.0, equalVariances: equal).Statistic, 1e-15);
                Assert.Equal(1.0, TTest.TwoSample(y, x, -1.0, equalVariances: equal).Statistic, 1e-15);
            }
        }
    }

    [Fact]
    public void TTests_OfTwoTypes_FindNoDistanceWhereThereIsNone()
    {
        // Zero divided by zero is undefined. Any rounding left over would give a p-value of zero instead.
        CheckConstants<decimal, Decimal128>((1, -1), (1, -1), 0.0);
        CheckConstants<decimal, Decimal128>((771_094, -2), (771_094, -2), 0.0);
        CheckConstants<decimal, Decimal128>((1_234_567_890_123_456_789, -9), (1_234_567_890_123_456_789, -9), 0.0);
        CheckConstants<decimal, NaFloat<Decimal128>>((771_094, -2), (771_094, -2), 0.0);
        CheckConstants<Decimal128, Int128>((1_234_567_890_123_456_789, 15), (1_234_567_890_123_456_789, 15), 0.0);
        CheckConstants<Int128, BigInteger>((1_234_567_890_123_456_789, 19), (1_234_567_890_123_456_789, 19), 0.0);

        // The means round to doubles by different amounts.
        CheckConstants<decimal, Decimal128>((7, -1), (2, -1), 0.5);
        CheckConstants<decimal, Decimal128>((762, -1), (742, -1), 2.0);
        CheckConstants<Decimal128, NaFloat<Decimal128>>((59, -2), (9, -2), 0.5);
        CheckConstants<long, ulong>((9_007_199_254_740_995, 0), (9_007_199_254_740_988, 0), 7.0);
        CheckConstants<long, Int128>((1_152_921_504_606_847_083, 0), (1_152_921_504_606_846_976, 0), 107.0);
    }

    [Fact]
    public void Paired_OfTwoTypes_TreatsSpecialValuesLikeDoubles()
    {
        Check<double, Decimal128>();
        Check<Decimal128, NaFloat<Decimal128>>();
        Check<NaFloat<double>, Decimal128>();

        static void Check<TX, TY>()
            where TX : struct, INumber<TX>
            where TY : struct, INumber<TY>
        {
            Assert.All(
                [1.0, 0.0, double.PositiveInfinity, double.NegativeInfinity, double.NaN],
                first => Assert.All(
                    [1.0, double.PositiveInfinity, double.NegativeInfinity, double.NaN],
                    second =>
                    {
                        double[] x = [first, 2.0, 5.0];
                        double[] y = [second, 2.0, 3.0];
                        var expected = TTest.Paired(x, y);
                        var actual = TTest.Paired(
                            Array.ConvertAll(x, TX.CreateChecked), Array.ConvertAll(y, TY.CreateChecked));

                        Assert.Equal(expected.Estimate, actual.Estimate);
                        Assert.Equal(expected.Statistic, actual.Statistic);
                    }));
        }

        // An integer or a decimal cannot be infinite, but the other value of the pair can.
        Decimal128[] infinite = [Decimal128.PositiveInfinity, 2, 3];
        Assert.Equal(double.NegativeInfinity, TTest.Paired(new[] { 1.5m, 2m, 5m }, infinite).Estimate);
        Assert.Equal(double.PositiveInfinity, TTest.Paired(infinite, new BigInteger[] { 1, 2, 5 }).Estimate);
    }

    [Fact]
    public void Paired_OfEqualValues_HasAPositiveZeroEstimate()
    {
        double[] x = [0.5, 1.0, -2.0];
        var y = Array.ConvertAll(x, v => (Decimal64)v);

        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(TTest.Paired(x, y).Estimate));
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(TTest.Paired(y, x).Estimate));
    }

    [Fact]
    public void TwoSample_OfDecimal64AndALongerDecimal_KeepsTheLastDigitsOfBoth()
    {
        // The second sample differs only in the last digit of its type, far below the last digit of a Decimal64.
        Check<Decimal128>(-34);
        Check<NaFloat<Decimal128>>(-34);
        Check<decimal>(-28);

        static void Check<T>(int exponent)
            where T : struct, INumber<T>
        {
            var tenth = BigInteger.Pow(10, -exponent - 1);
            Decimal64[] x = [ParseDecimal<Decimal64>(1, -1), ParseDecimal<Decimal64>(1, -1)];
            ExactFraction[] exactX = [0.1m, 0.1m];

            foreach (var last in new BigInteger[] { 1, 4 })
            {
                BigInteger[] digits = [tenth - 1, tenth, tenth + last];
                var y = Array.ConvertAll(digits, v => ParseDecimal<T>(v, exponent));
                var exactY = Array.ConvertAll(digits, v => Exact(v) * PowerOfTen(exponent));
                var name = $"{typeof(T).Name}, {last}";

                CheckTwoSample(exactX, exactY, 0.0, TTest.TwoSample(x, y), name);
                CheckTwoSample(exactY, exactX, 0.0, TTest.TwoSample(y, x), $"{name}, exchanged");
            }
        }
    }

    [Fact]
    public void TwoSample_OfTheSmallestNormalDoubles_KeepsWhatTheirMeanLost()
    {
        // The double nearest to 5e-308 is 4.5e-324 away from it, which is less than the smallest double.
        const double Value = 5e-308;
        Decimal64[] x = [ParseDecimal<Decimal64>(5, -308), ParseDecimal<Decimal64>(5, -308)];
        double[] y = [Value, Math.BitIncrement(Value)];
        var exactX = Array.ConvertAll(x, _ => Exact(5) * PowerOfTen(-308));
        var result = TTest.TwoSample(x, y);

        CheckTwoSample(exactX, Fractions(y), 0.0, result, "Small");
        Assert.Equal(-result.Statistic, TTest.TwoSample(y, x).Statistic);

        // A power of two changes nothing but the size. These doubles have room for every digit.
        const double Scale = 1L << 48;
        var large = Array.ConvertAll(x, v => v * (Decimal64)(1L << 48));
        Assert.Equal(TTest.TwoSample(large, Array.ConvertAll(y, v => v * Scale)).Statistic, result.Statistic, 1e-14);
    }

    [Fact]
    public void TTests_OfDecimal64_FindNoDistanceWhereThereIsNone()
    {
        // Zero divided by zero is undefined. Any rounding left over would give a p-value of zero instead.
        Check<Decimal64>();
        Check<NaFloat<Decimal64>>();

        static void Check<T>()
            where T : struct, INumber<T>
        {
            // The same value in both samples. A decimal has too few places for what the mean of the first lost.
            CheckConstants<T, decimal>((1, -12), (1, -12), 0.0);
            CheckConstants<T, decimal>((1, -1), (1, -1), 0.0);
            CheckConstants<T, Decimal32>((2_844_185, -8), (2_844_185, -8), 0.0);
            CheckConstants<T, Decimal64>((1_234_567_890_123_457, -9), (1_234_567_890_123_457, -9), 0.0);
            CheckConstants<T, Decimal128>((1_234_567_890_123_457, -9), (1_234_567_890_123_457, -9), 0.0);
            CheckConstants<T, long>((1_234_567_890_123_457, 3), (1_234_567_890_123_457, 3), 0.0);
            CheckConstants<T, NaInt<long>>((1_234_567_890_123_457, 3), (1_234_567_890_123_457, 3), 0.0);
            CheckConstants<T, Int128>((1_234_567_890_123_457, 10), (1_234_567_890_123_457, 10), 0.0);
            CheckConstants<T, Int128>((1_234_567_890_123_457, 20), (1_234_567_890_123_457, 20), 0.0);
            CheckConstants<T, BigInteger>((1_234_567_890_123_457, 44), (1_234_567_890_123_457, 44), 0.0);

            // The means round to doubles by different amounts.
            CheckConstants<T, NaFloat<Decimal64>>((1_600_007, -5), (7, -5), 16.0);
            CheckConstants<T, Decimal64>((7, -1), (2, -1), 0.5);
            CheckConstants<T, Decimal128>((7, -1), (2, -1), 0.5);
            CheckConstants<T, decimal>((762, -1), (742, -1), 2.0);
        }
    }

    [Fact]
    public void TwoSample_OfConstantsOfTwoTypes_ComparesTheirExactValues()
    {
        // The double nearest to 0.1 is 0.1000000000000000055511151231257827...
        Decimal64[] x = [ParseDecimal<Decimal64>(1, -1), ParseDecimal<Decimal64>(1, -1)];
        var result = TTest.TwoSample(x, new[] { 0.1, 0.1 });
        Assert.Equal(-5.5511151231257827e-18, result.Estimate, 1e-32);
        Assert.Equal((double.NegativeInfinity, 0.0), (result.Statistic, result.PValue));
    }

    [Fact]
    public void GoodnessOfFit_MatchesTheExactAnswer()
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var counts = GetCounts(seed, seed % 7 == 0 ? 30 : 5);
            var total = new ExactFraction(counts.Aggregate(BigInteger.Zero, (s, c) => s + c), 1);
            var expected = total / (long)counts.Length;
            var exact = ExactFraction.Zero;

            foreach (var count in counts)
            {
                var distance = (ExactFraction)count - expected;
                exact += distance * distance / expected;
            }

            AssertClose(exact, ChiSquaredTest.GoodnessOfFit(counts).Statistic, exact, $"Seed {seed}");
        }
    }

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(2, 2, true)]
    [InlineData(3, 4, true)]
    public void Independence_MatchesTheExactAnswer(int rowCount, int columnCount, bool continuityCorrection)
    {
        for (var seed = 0; seed < Samples; seed++)
        {
            var counts = GetCounts(seed, rowCount * columnCount);
            var rows = Enumerable.Range(0, rowCount)
                .Select(r => (ExactFraction)Enumerable.Range(0, columnCount).Sum(c => counts[(r * columnCount) + c]))
                .ToArray();
            var columns = Enumerable.Range(0, columnCount)
                .Select(c => (ExactFraction)Enumerable.Range(0, rowCount).Sum(r => counts[(r * columnCount) + c]))
                .ToArray();
            var total = rows.Aggregate((a, b) => a + b);
            var exact = ExactFraction.Zero;

            for (var i = 0; i < counts.Length; i++)
            {
                var expected = rows[i / columnCount] * columns[i % columnCount] / total;
                var distance = ExactFraction.Abs(counts[i] - expected);

                if (continuityCorrection && counts.Length == 4)
                {
                    distance = ExactFraction.Max(distance - 0.5, 0L);
                }

                exact += distance * distance / expected;
            }

            var table = new NumericMatrix<long>(counts, rowCount, columnCount);
            var actual = ChiSquaredTest.Independence(table, continuityCorrection).Statistic;

            // The correction subtracts a half, so what is left can be smaller than its rounding.
            var scale = continuityCorrection ? ExactFraction.Max(exact, 1L) : exact;
            AssertClose(exact, actual, scale, $"Seed {seed}");
        }
    }

    /// <summary>Checks pairs whose first value is three units more than the second.</summary>
    private static void CheckSameDifferences<TX, TY>(int[] digits, int exponent, double difference)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
    {
        var x = Array.ConvertAll(digits, v => ParseDecimal<TX>(v + 3, exponent));
        var y = Array.ConvertAll(digits, v => ParseDecimal<TY>(v, exponent));
        var forward = TTest.Paired(x, y);
        var backward = TTest.Paired(y, x);

        Assert.Equal((difference, 0.0), (forward.Estimate, forward.StandardError));
        Assert.Equal((-difference, 0.0), (backward.Estimate, backward.StandardError));
        Assert.Equal(double.PositiveInfinity, forward.Statistic);
        Assert.Equal(double.NegativeInfinity, backward.Statistic);
    }

    /// <summary>Checks constant samples whose distance from the difference tested is exactly zero.</summary>
    private static void CheckConstants<TX, TY>(
        (long Digits, int Exponent) x, (long Digits, int Exponent) y, double difference)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
    {
        var first = Enumerable.Repeat(ParseDecimal<TX>(x.Digits, x.Exponent), 2).ToArray();
        var second = Enumerable.Repeat(ParseDecimal<TY>(y.Digits, y.Exponent), 3).ToArray();

        foreach (var pooled in new[] { false, true })
        {
            CheckUndefined(TTest.TwoSample(first, second, difference, equalVariances: pooled), difference);
            CheckUndefined(TTest.TwoSample(second, first, -difference, equalVariances: pooled), -difference);
        }

        CheckUndefined(TTest.Paired<TX, TY>(first, second.AsSpan(0, 2), difference), difference);
        CheckUndefined(TTest.Paired<TY, TX>(second.AsSpan(0, 2), first, -difference), -difference);
    }

    private static void CheckUndefined(TTestResult result, double difference)
    {
        Assert.Equal((difference, 0.0), (result.Estimate, result.StandardError));
        Assert.Equal((double.NaN, double.NaN), (result.Statistic, result.PValue));
    }

    /// <summary>Checks both t-tests of two samples against exact answers, with either sample first.</summary>
    private static void CheckBothOrders<TX, TY>(
        TX[] x, TY[] y, ExactFraction[] exactX, ExactFraction[] exactY, string name)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
    {
        var count = Math.Min(x.Length, y.Length);

        foreach (var difference in new[] { 0.0, (exactX[0] - exactY[0]).ToDouble() })
        {
            foreach (var equal in new[] { false, true })
            {
                var forward = TTest.TwoSample(x, y, difference, equalVariances: equal);
                CheckTwoSample(exactX, exactY, difference, forward, name, equal);
                var backward = TTest.TwoSample(y, x, -difference, equalVariances: equal);
                CheckTwoSample(exactY, exactX, -difference, backward, $"{name}, exchanged", equal);
            }

            CheckPaired(
                exactX[..count],
                exactY[..count],
                difference,
                TTest.Paired<TX, TY>(x.AsSpan(0, count), y.AsSpan(0, count), difference),
                name);
            CheckPaired(
                exactY[..count],
                exactX[..count],
                -difference,
                TTest.Paired<TY, TX>(y.AsSpan(0, count), x.AsSpan(0, count), -difference),
                $"{name}, exchanged");
        }
    }

    /// <summary>Checks every t-test, against values that a double can hold.</summary>
    private static void CheckSmall<TX, TY>(
        TX[] x, TY[] y, ExactFraction[] exactX, ExactFraction[] exactY, string name)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
    {
        foreach (var mean in new[] { 0.0, exactX[0].ToDouble(), 1e-300 })
        {
            CheckOneSample(exactX, mean, TTest.OneSample<TX>(x, mean), 1L, $"{name}, mean {mean:R}");
        }

        CheckBothOrders(x, y, exactX, exactY, name);
    }

    /// <summary>Makes decimals near a starting point. A double gets the value nearest to each.</summary>
    private static (T[] Values, ExactFraction[] Exact) Create<T>(
        BigInteger start, int exponent, int seed, int count, int limit)
        where T : struct, INumber<T>
    {
        var digits = CreateNear(start, seed, count, limit);
        var values = Array.ConvertAll(digits, v => ParseDecimal<T>(v, exponent));
        return (values, typeof(T) == typeof(double)
            ? Array.ConvertAll(values, v => (ExactFraction)double.CreateChecked(v))
            : Array.ConvertAll(digits, v => Exact(v) * PowerOfTen(exponent)));
    }

    private static T Parse<T>(string text)
        where T : struct, INumber<T>
    {
        return T.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static void CheckOneDifference<TX, TY>(TX[] x, TY[] y, double difference)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
    {
        var forward = TTest.Paired(x, y, difference);
        var backward = TTest.Paired(y, x, -difference);

        Assert.Equal((difference, 0.0), (forward.Estimate, forward.StandardError));
        Assert.Equal((-difference, 0.0), (backward.Estimate, backward.StandardError));
        Assert.Equal((double.NaN, double.NaN), (forward.Statistic, backward.Statistic));
    }

    private static void CheckOneSample(
        ExactFraction[] values, double mean, TTestResult result, ExactFraction rounding, string name)
    {
        var sample = new ExactSample(values);
        Assert.Equal(values.Length - 1, result.DegreesOfFreedom);

        if (!sample.IsConstant)
        {
            CheckStatistic(
                sample.Mean - mean,
                sample.Variance / (long)values.Length,
                GetDistance(values, mean),
                result,
                name,
                rounding);
        }
    }

    private static void CheckPaired(
        ExactFraction[] x, ExactFraction[] y, double difference, TTestResult result, string name)
    {
        ExactFraction[] differences = [.. x.Zip(y, (a, b) => a - b)];

        // Each difference rounds once, which matters more when they are large for their spread.
        var deviation = ExactFraction.Sqrt(new ExactSample(differences).Variance);
        var largest = differences.Select(ExactFraction.Abs).Aggregate(ExactFraction.Max);
        var rounding = deviation.Numerator.IsZero ? 1L : (largest / deviation) + 1L;

        CheckOneSample(differences, difference, result, rounding, name);
    }

    private static void CheckTwoSample(
        ExactFraction[] x,
        ExactFraction[] y,
        double difference,
        TTestResult result,
        string name,
        bool equalVariances = false)
    {
        var (sampleX, sampleY) = (new ExactSample(x), new ExactSample(y));
        var (freedomX, freedomY) = (x.Length - 1L, y.Length - 1L);
        var partX = sampleX.Variance / (long)x.Length;
        var partY = sampleY.Variance / (long)y.Length;
        var variance = partX + partY;

        if (variance.Numerator.IsZero)
        {
            return;
        }

        if (equalVariances)
        {
            variance = ((sampleX.Variance * freedomX) + (sampleY.Variance * freedomY)) / (freedomX + freedomY)
                * (new ExactFraction(1, x.Length) + new ExactFraction(1, y.Length));
            Assert.Equal(freedomX + freedomY, result.DegreesOfFreedom);
        }
        else
        {
            var freedom = variance * variance / ((partX * partX / freedomX) + (partY * partY / freedomY));
            AssertClose(freedom, result.DegreesOfFreedom, freedom, name);
        }

        // Rounding grows with the spread of each sample, and not with the means.
        var size = GetDistance(x, sampleX.Mean) + GetDistance(y, sampleY.Mean);
        var estimate = sampleX.Mean - sampleY.Mean;
        CheckStatistic(estimate - difference, variance, size, result, name);
        AssertClose(estimate, result.Estimate, ExactFraction.Max(ExactFraction.Abs(estimate), size), name);
    }

    private static void CheckStatistic(
        ExactFraction distance,
        ExactFraction variance,
        ExactFraction size,
        TTestResult result,
        string name,
        ExactFraction? rounding = null)
    {
        var steps = rounding ?? 1L;
        var error = ExactFraction.Sqrt(variance);
        var exact = distance / error;
        var scale = ExactFraction.Max(ExactFraction.Abs(exact), size / error);
        AssertClose(exact, result.Statistic, scale * steps, name);
        AssertClose(error, result.StandardError, error * steps, name);
    }

    /// <summary>Gets the mean distance of the values from an origin.</summary>
    private static ExactFraction GetDistance(IEnumerable<ExactFraction> values, ExactFraction origin)
    {
        return new ExactSample(values.Select(v => ExactFraction.Abs(v - origin))).Mean;
    }

    private static ExactFraction[] Fractions(double[] values)
    {
        return Array.ConvertAll(values, v => (ExactFraction)v);
    }

    private static (double[] X, double[] Y) CreatePair(SampleKind kind, int seed)
    {
        return (GeneratedSamples.Create(kind, seed), GeneratedSamples.Create(kind, seed + Samples));
    }

    /// <summary>Makes whole numbers from <paramref name="origin"/> up to a limit away from it.</summary>
    private static BigInteger[] CreateNear(BigInteger origin, int seed, int count, int limit)
    {
        return Array.ConvertAll(GeneratedSamples.CreateChoices(seed, count, limit), v => origin + v);
    }

    private static ExactFraction Exact(BigInteger value)
    {
        return new(value, 1);
    }

    /// <summary>Makes counts that are small, or large and close together.</summary>
    private static long[] GetCounts(int seed, int length)
    {
        var values = Enumerable.Range(0, length)
            .SelectMany(i => GeneratedSamples.CreateIntegers((4 * ((seed * 50) + i)) + 1).Take(1));
        var origin = seed % 2 == 0 ? 1 : 1_000_000_000;
        return [.. values.Select(v => origin + (long)((ulong)v % 100))];
    }

    private static void AssertClose(ExactFraction expected, double actual, ExactFraction scale, string name)
    {
        var nearest = expected.ToDouble();

        if (double.IsInfinity(nearest))
        {
            Assert.True(actual == nearest, $"{name}: expected {nearest}, got {actual:R}.");
            return;
        }

        Assert.True(double.IsFinite(actual), $"{name}: expected {nearest:R}, got {actual}.");
        var allowed = (scale * StatisticLimit) + double.Epsilon;
        var error = ExactFraction.Abs(actual - expected);
        Assert.False(error > allowed, $"{name}: expected {nearest:R}, got {actual:R}. Off by {error}.");
    }
}
