// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class KolmogorovSmirnovTestTests
{
    // Rounding adds up over at most 1,200 steps in the references.
    private const double Tolerance = 1e-12;

    private static readonly JsonElement s_reference = ReferenceFile.Load("kolmogorov_smirnov.json").GetProperty("cases");

    public static TheoryData<string, AlternativeHypothesis> References =>
        [.. from entry in s_reference.EnumerateArray()
            from alternative in Enum.GetValues<AlternativeHypothesis>()
            select (entry.GetProperty("name").GetString()!, alternative)];

    [Fact]
    public void SeparatedSamplesMatchTheCountByHand()
    {
        double[] x = [2, 1];
        double[] y = [4, 3];
        var test = KolmogorovSmirnovTest.TwoSample(x, y);
        Assert.Equal(1.0, test.Statistic);
        Assert.Equal(2.0, test.Location);
        Assert.Equal(1, test.Sign);

        // Two of the six ways to choose the first sample separate the two completely.
        Assert.Equal(1.0 / 3.0, test.PValue);
        Assert.Equal(AlternativeHypothesis.TwoSided, test.Alternative);
        Assert.Equal(PValueMethod.Exact, test.Method);
        Assert.False(test.HasTies);
        Assert.Equal([2, 1], x);
        Assert.Equal([4, 3], y);
    }

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name, AlternativeHypothesis alternative)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        var x = ReferenceFile.Doubles(entry.GetProperty("x"));
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));
        var expected = entry.GetProperty(alternative switch
        {
            AlternativeHypothesis.Greater => "greater",
            AlternativeHypothesis.Less => "less",
            _ => "twoSided",
        });

        var exact = KolmogorovSmirnovTest.TwoSample(x, y, alternative, PValueMethod.Exact);
        Assert.Equal(expected.GetProperty("statistic").GetDouble(), exact.Statistic);
        Assert.Equal(expected.GetProperty("sign").GetInt32(), exact.Sign);
        var location = expected.GetProperty("location");
        Assert.Equal(location.ValueKind == JsonValueKind.Null ? double.NaN : location.GetDouble(), exact.Location);
        Assert.Equal(entry.GetProperty("hasTies").GetBoolean(), exact.HasTies);
        Assert.Equal(alternative, exact.Alternative);
        Assert.Equal(PValueMethod.Exact, exact.Method);

        // Up to 28 values each, a double holds the number of ways, and the p-value is the nearest double.
        AssertClose(expected.GetProperty("exact").GetDouble(), exact.PValue, x.Length + y.Length <= 56 ? 0.0 : Tolerance);

        var approximate = KolmogorovSmirnovTest.TwoSample(x, y, alternative, PValueMethod.Approximate);
        AssertClose(expected.GetProperty("approximate").GetDouble(), approximate.PValue, Tolerance);
        Assert.Equal(PValueMethod.Approximate, approximate.Method);
        Assert.Equal(exact, approximate with { PValue = exact.PValue, Method = PValueMethod.Exact });
    }

    [Fact]
    public void AProbabilityAtACutoffIsNotRoundedAboveIt()
    {
        // One of the 20 ways to choose three values of six puts the lowest three in the first sample.
        int[] x = [1, 2, 3];
        int[] y = [4, 5, 6];
        Assert.Equal(0.05, KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater).PValue);
        Assert.Equal(0.1, KolmogorovSmirnovTest.TwoSample(x, y).PValue);
    }

    [Fact]
    public void ASmallProbabilityIsAddedUpBeforeItIsRounded()
    {
        // Two of the C(1081, 540) ways separate the samples. Their proportion is 0.644 times the smallest double and
        // rounds up to it. Each way alone is 0.322 times it and rounds to zero.
        var x = Enumerable.Range(0, 540).ToArray();
        var y = Enumerable.Range(540, 541).ToArray();
        Assert.Equal(double.Epsilon, KolmogorovSmirnovTest.TwoSample(x, y).PValue);
        Assert.Equal(0.0, KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater).PValue);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(1000)]
    public void ExchangingTheSamplesReversesTheDirection(int distinct)
    {
        var random = new Philox(1610);
        for (var trial = 0; trial < 300; trial++)
        {
            var x = new int[random.NextInt32(1, 45)];
            var y = new int[random.NextInt32(1, 45)];
            foreach (ref var value in x.AsSpan())
            {
                value = random.NextInt32(distinct);
            }

            foreach (ref var value in y.AsSpan())
            {
                value = random.NextInt32(distinct);
            }

            foreach (var (alternative, opposite) in new[]
            {
                (AlternativeHypothesis.TwoSided, AlternativeHypothesis.TwoSided),
                (AlternativeHypothesis.Greater, AlternativeHypothesis.Less),
                (AlternativeHypothesis.Less, AlternativeHypothesis.Greater),
            })
            {
                var test = KolmogorovSmirnovTest.TwoSample(x, y, alternative);
                var exchanged = KolmogorovSmirnovTest.TwoSample(y, x, opposite);
                Assert.Equal(test with { Sign = -test.Sign, Alternative = opposite }, exchanged with { PValue = test.PValue });
                AssertClose(test.PValue, exchanged.PValue, Tolerance);
            }
        }
    }

    [Fact]
    public void EqualMaximaGiveTheSmallestLocation()
    {
        // The gaps at 2 and at 6 are 1/2 and −1/2.
        int[] x = [1, 2, 7, 8];
        int[] y = [3, 4, 5, 6];
        var test = KolmogorovSmirnovTest.TwoSample(x, y);
        Assert.Equal((0.5, 2.0, 1), (test.Statistic, test.Location, test.Sign));
        var exchanged = KolmogorovSmirnovTest.TwoSample(y, x);
        Assert.Equal((0.5, 2.0, -1), (exchanged.Statistic, exchanged.Location, exchanged.Sign));

        // The gaps of 3/10 at 2, 5 and 13 differ in their last digits if the shares are rounded first.
        int[] longer = [0, 1, 2, 6, 7, 8, 9, 11, 12, 13];
        int[] shorter = [3, 4, 5, 10, 14];
        Assert.Equal(2.0, KolmogorovSmirnovTest.TwoSample(longer, shorter).Location);
        Assert.Equal(2.0, KolmogorovSmirnovTest.TwoSample(shorter, longer).Location);
    }

    [Fact]
    public void IdenticalSamplesHaveNoGap()
    {
        double[] sample = [3, 1, 2, 2];
        foreach (var method in Enum.GetValues<PValueMethod>())
        {
            var test = KolmogorovSmirnovTest.TwoSample(sample, sample, method: method);
            Assert.Equal((0.0, 0, 1.0), (test.Statistic, test.Sign, test.PValue));
            Assert.True(double.IsNaN(test.Location));
            Assert.True(test.HasTies);
        }
    }

    [Fact]
    public void ADirectionWithoutAGapGivesAProbabilityOfOne()
    {
        var test = KolmogorovSmirnovTest.TwoSample<double>([1, 2], [3, 4], AlternativeHypothesis.Less);
        Assert.Equal((0.0, 0, 1.0), (test.Statistic, test.Sign, test.PValue));
        Assert.True(double.IsNaN(test.Location));
    }

    [Fact]
    public void AutomaticIsExactUpToItsLimit()
    {
        // The products of the sizes are 100,000,000 and 100,010,000.
        var x = Enumerable.Range(0, 10_000).Select(i => 2 * i).ToArray();
        var shifted = Enumerable.Range(0, 10_001).Select(i => (2 * i) + 301).ToArray();
        var atLimit = KolmogorovSmirnovTest.TwoSample<int>(x, shifted.AsSpan(1));
        Assert.Equal(PValueMethod.Exact, atLimit.Method);
        Assert.Equal(KolmogorovSmirnovTest.TwoSample<int>(x, shifted.AsSpan(1), method: PValueMethod.Exact), atLimit);

        var above = KolmogorovSmirnovTest.TwoSample(x, shifted);
        Assert.Equal(PValueMethod.Approximate, above.Method);
        Assert.Equal(KolmogorovSmirnovTest.TwoSample(x, shifted, method: PValueMethod.Approximate), above);
    }

    [Fact]
    public void LargeSamplesOfEqualSizeMatchTheClosedForm()
    {
        const int N = 5_000;
        const int H = 150;
        var expected = GetEqualSizeTail(N, H);
        var x = Enumerable.Range(0, N).Select(i => 2 * i).ToArray();
        var y = Array.ConvertAll(x, v => v + (2 * H) - 1);
        var test = KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater);
        Assert.Equal((double)H / N, test.Statistic);

        // Rounding can add up over 10,000 steps.
        AssertClose(expected, test.PValue, 1e-11);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ExactHasNoLimit()
    {
        // The product of the sizes is 2.5 billion, which an int cannot hold.
        const int N = 50_000;
        const int H = 500;
        var expected = GetEqualSizeTail(N, H);
        var x = Enumerable.Range(0, N).Select(i => 2 * i).ToArray();
        var y = Array.ConvertAll(x, v => v + (2 * H) - 1);

        foreach (var test in new[]
        {
            KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater, PValueMethod.Exact),
            KolmogorovSmirnovTest.TwoSample(y, x, AlternativeHypothesis.Less, PValueMethod.Exact),
        })
        {
            Assert.Equal(PValueMethod.Exact, test.Method);
            Assert.Equal((double)H / N, test.Statistic);

            // Rounding can add up over 100,000 steps.
            AssertClose(expected, test.PValue, 1e-10);
        }

        // Smirnov's approximation differs by far more than that.
        var approximate = KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater);
        Assert.Equal(PValueMethod.Approximate, approximate.Method);
        Assert.True(Math.Abs(approximate.PValue - expected) > 1e-7 * expected);

        var separated = KolmogorovSmirnovTest.TwoSample(x, Array.ConvertAll(x, v => v + 200_000));
        Assert.Equal((1.0, 99_998.0, 1), (separated.Statistic, separated.Location, separated.Sign));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(700)]
    [InlineData(1000)]
    public void OneSidedTailsOfEveryDepthMatchTheClosedForm(int steps)
    {
        // The proportions along the way fall far below the smallest double, although the last one is between 1e-87 and 0.14.
        const int N = 5_000;
        var x = Enumerable.Range(0, N).Select(i => 2 * i).ToArray();
        var y = Array.ConvertAll(x, v => v + (2 * steps) - 1);
        var expected = GetEqualSizeTail(N, steps);
        AssertClose(expected, KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater).PValue, 1e-11);
        AssertClose(expected, KolmogorovSmirnovTest.TwoSample(y, x, AlternativeHypothesis.Less).PValue, 1e-11);

        // A small two-sided p-value is twice this, because a path that meets both gaps is far rarer still.
        if (steps > 100)
        {
            AssertClose(2.0 * expected, KolmogorovSmirnovTest.TwoSample(x, y).PValue, 1e-11);
        }
    }

    [Fact]
    public void ADifferenceInSpreadMakesBothDirectionsSmall()
    {
        // Both samples have a mean and a median of 20.5.
        int[] x = [.. Enumerable.Range(1, 10), .. Enumerable.Range(31, 10)];
        var y = Enumerable.Range(11, 20).ToArray();
        var greater = KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater);
        var less = KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Less);
        Assert.Equal((0.5, 10.0, 1), (greater.Statistic, greater.Location, greater.Sign));
        Assert.Equal((0.5, 30.0, -1), (less.Statistic, less.Location, less.Sign));

        // C(40, 10) out of C(40, 20) ways.
        Assert.Equal(847_660_528.0 / 137_846_528_820.0, greater.PValue);
        Assert.Equal(greater.PValue, less.PValue);
    }

    [Fact]
    public void TheApproximationIsDoubledBeforeItIsRounded()
    {
        // The statistic is 2,730/10,001, and 2 exp(−2 z²) is 0.921 times the smallest double.
        var x = Enumerable.Range(0, 10_001).Select(i => 2 * i).ToArray();
        var y = Array.ConvertAll(x, v => v + 5_459);
        var test = KolmogorovSmirnovTest.TwoSample(x, y);
        Assert.Equal((2_730.0 / 10_001, PValueMethod.Approximate), (test.Statistic, test.Method));
        Assert.Equal(double.Epsilon, test.PValue);
    }

    [Fact]
    public void ValuesAreComparedInTheirOwnType()
    {
        // As doubles, these four neighbors would be equal.
        const long Large = 1L << 60;
        var test = KolmogorovSmirnovTest.TwoSample<long>([Large, Large + 1], [Large + 2, Large + 3]);
        Assert.Equal((1.0, 1.0 / 3.0, false), (test.Statistic, test.PValue, test.HasTies));

        var expected = KolmogorovSmirnovTest.TwoSample<double>([1, 2, 2], [2, 3]);
        Assert.Equal(expected, KolmogorovSmirnovTest.TwoSample<decimal>([1, 2.0m, 2.00m], [2, 3]));
        Assert.Equal(expected, KolmogorovSmirnovTest.TwoSample<BigInteger>([1, 2, 2], [2, 3]));
    }

    [Fact]
    public void InfinitiesAndZerosAreOrdered()
    {
        var test = KolmogorovSmirnovTest.TwoSample<double>(
            [double.NegativeInfinity, double.NegativeInfinity], [double.PositiveInfinity, 0]);
        Assert.Equal((1.0, double.NegativeInfinity, 1), (test.Statistic, test.Location, test.Sign));

        // The two zeros are equal.
        Assert.Equal(0.0, KolmogorovSmirnovTest.TwoSample<double>([-0.0], [0.0]).Statistic);
        var zero = KolmogorovSmirnovTest.TwoSample<double>([-0.0], [1.0]).Location;
        Assert.False(double.IsNegative(zero));

        // A float cannot hold this location.
        Assert.Equal(16_777_217.5, KolmogorovSmirnovTest.TwoSample<double>([16_777_217.5], [16_777_218]).Location);
    }

    [Fact]
    public void EveryInputTypeGivesTheSameResult()
    {
        double[] x = [4, 9, 1];
        double[] y = [7, 2, 8, 9];
        var expected = KolmogorovSmirnovTest.TwoSample(x, y, AlternativeHypothesis.Greater, PValueMethod.Approximate);
        Assert.Equal(expected, KolmogorovSmirnovTest.TwoSample(
            Series.Create(x), Series.Create(y), AlternativeHypothesis.Greater, PValueMethod.Approximate));
        Assert.Equal(expected, KolmogorovSmirnovTest.TwoSample(
            new ReadOnlyTensorSpan<double>(x), new ReadOnlyTensorSpan<double>(y), AlternativeHypothesis.Greater,
            PValueMethod.Approximate));

        // Every second value, from memory that is not contiguous.
        double[] spread = [4, 0, 9, 0, 1, 0];
        var strided = new ReadOnlyTensorSpan<double>(spread, [3], [2]);
        Assert.Equal(expected, KolmogorovSmirnovTest.TwoSample(
            strided, new ReadOnlyTensorSpan<double>(y), AlternativeHypothesis.Greater, PValueMethod.Approximate));
    }

    [Fact]
    public void ArgumentsThatTheTestCannotTakeAreRefused()
    {
        double[] sample = [1, 2];
        double[] missing = [1, double.NaN];
        Assert.Throws<EmptySequenceException>(() => KolmogorovSmirnovTest.TwoSample(sample, []));
        Assert.Throws<EmptySequenceException>(() => KolmogorovSmirnovTest.TwoSample([], sample));
        Assert.Throws<NumericsArgumentException>("x", () => KolmogorovSmirnovTest.TwoSample(missing, sample));
        Assert.Throws<NumericsArgumentException>("y", () => KolmogorovSmirnovTest.TwoSample(sample, missing));
        Assert.Throws<ArgumentOutOfRangeException>(
            "alternative", () => KolmogorovSmirnovTest.TwoSample(sample, sample, (AlternativeHypothesis)3));
        Assert.Throws<ArgumentOutOfRangeException>(
            "method", () => KolmogorovSmirnovTest.TwoSample(sample, sample, method: (PValueMethod)3));
        Assert.Throws<ArgumentNullException>(
            "x", () => KolmogorovSmirnovTest.TwoSample(null!, (IReadOnlySeries<double>)Series.Create(sample)));
        Assert.Throws<ArgumentNullException>(
            "y", () => KolmogorovSmirnovTest.TwoSample((IReadOnlySeries<double>)Series.Create(sample), null!));
    }

    /// <summary>Gets the one-sided p-value of a gap of h/n for two samples of n values without ties.</summary>
    private static double GetEqualSizeTail(int n, int h)
    {
        // By the reflection principle, C(2n, n − h) of the C(2n, n) ways have a gap of at least h/n above zero.
        var result = 1.0;
        for (var i = 0; i < h; i++)
        {
            result *= (double)(n - i) / (n + i + 1);
        }

        return result;
    }

    private static void AssertClose(double expected, double actual, double tolerance)
    {
        // A result near the smallest double has few digits, so allow one step there.
        Assert.True(
            Math.Abs(actual - expected) <= Math.Max(tolerance * expected, expected < 1e-300 ? double.Epsilon : 0.0),
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}."));
    }
}
