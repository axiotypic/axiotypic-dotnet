// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class SurvivalCurveTests
{
    // Set before the library had a result. ReferenceValues/README.md gives the reasons.
    private const double Tolerance = 1e-13;

    private static readonly JsonElement s_reference = ReferenceFile.Load("survival.json").GetProperty("cases");

    public static TheoryData<string, string> References =>
        [.. from entry in s_reference.EnumerateArray()
            from someGroup in entry.GetProperty("groups").EnumerateArray()
            select (entry.GetProperty("name").GetString()!, someGroup.GetProperty("name").GetString()!)];

    [Fact]
    public void AlternatingEventsAndEarlyLeaversMatchTheCountByHand()
    {
        int[] times = [1, 2, 3, 4, 5];
        bool[] hadEvent = [true, false, true, false, true];
        var curve = SurvivalCurve.KaplanMeier(times, hadEvent);
        Assert.Equal([1, 3, 5], curve.Times);
        Assert.Equal([5, 3, 1], curve.AtRisk);
        Assert.Equal([1, 1, 1], curve.Events);
        AssertClose([4.0 / 5.0, 8.0 / 15.0, 0.0], curve.Probabilities);
        Assert.Equal(0.17889, curve.StandardErrors[0], 5e-6);
        Assert.Equal(0.24825, curve.StandardErrors[1], 5e-6);
        Assert.Equal(double.NaN, curve.StandardErrors[2]);
        Assert.Equal(5.0, curve.Median);
        Assert.Equal(5, curve.Count);
        Assert.Equal(5.0, curve.LastTime);
        Assert.Equal([1, 2, 3, 4, 5], times);
        Assert.Equal([true, false, true, false, true], hadEvent);
    }

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name, string group)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name)
            .GetProperty("groups").EnumerateArray().Single(e => e.GetProperty("name").GetString() == group);
        var expected = entry.GetProperty("curve");
        var curve = SurvivalCurve.KaplanMeier(
            ReferenceFile.Doubles(entry.GetProperty("times")), Events(entry.GetProperty("hadEvent")));

        Assert.Equal(ReferenceFile.Doubles(expected.GetProperty("times")), curve.Times);
        Assert.Equal(expected.GetProperty("atRisk").EnumerateArray().Select(e => e.GetInt32()).ToArray(), curve.AtRisk);
        Assert.Equal(expected.GetProperty("events").EnumerateArray().Select(e => e.GetInt32()).ToArray(), curve.Events);
        AssertClose(ReferenceFile.Doubles(expected.GetProperty("probabilities")), curve.Probabilities);
        AssertClose([.. expected.GetProperty("standardErrors").EnumerateArray().Select(OrNaN)], curve.StandardErrors);
        Assert.Equal(OrNaN(expected.GetProperty("median")), curve.Median);
    }

    [Fact]
    public void SomeoneWhoLeavesAtTheTimeOfAnEventIsStillAtRisk()
    {
        // The order of the two at time 2 must not matter.
        foreach (var hadEvent in new bool[][] { [true, false, true], [false, true, true] })
        {
            var curve = SurvivalCurve.KaplanMeier([2, 2, 3], hadEvent);
            Assert.Equal([3, 1], curve.AtRisk);
            AssertClose([2.0 / 3.0, 0.0], curve.Probabilities);
        }
    }

    [Fact]
    public void WithoutEarlyLeaversTheCurveAndMedianAreThoseOfTheSample()
    {
        var random = new Philox(1787);
        for (var trial = 0; trial < 300; trial++)
        {
            var times = new int[random.NextInt32(1, 60)];
            foreach (ref var time in times.AsSpan())
            {
                time = random.NextInt32(0, 30);
            }

            var hadEvent = new bool[times.Length];
            Array.Fill(hadEvent, true);
            var curve = SurvivalCurve.KaplanMeier(times, hadEvent);
            var sample = EmpiricalDistribution.Create<int>(times);
            Assert.Equal(sample.Points, curve.Times);
            for (var time = -0.5; time < 31; time += 0.5)
            {
                Assert.Equal(1.0 - sample.CumulativeProbability(time), curve.SurvivalProbability(time), 1e-15);
            }

            Assert.Equal(Stats.Median<int, double>(times), curve.Median);
        }
    }

    [Fact]
    public void ACurveThatOnlyComesCloseToOneHalfHasNoFlatStretchThere()
    {
        // The exact curve ends 3/6666666250000000 above one half, or passes 1/2274878426715505 below it at time 4. Both are
        // closer to one half than the rounding error that the calculation allows.
        Assert.Equal(double.NaN, Median([19981, 40030, 19982, 20008], [39944, 59970, 39998, 60012]));
        Assert.Equal(4.0, Median([16131, 13065, 5193, 1974, 1], [1758, 25852, 1619, 0, 21312]));

        // The number of events at times 1, 2 and so on, and of people last seen then.
        static double Median(int[] events, int[] leavers)
        {
            var times = new List<int>();
            var hadEvent = new List<bool>();
            for (var i = 0; i < events.Length; i++)
            {
                times.AddRange(Enumerable.Repeat(i + 1, events[i] + leavers[i]));
                hadEvent.AddRange(Enumerable.Repeat(true, events[i]));
                hadEvent.AddRange(Enumerable.Repeat(false, leavers[i]));
            }

            var curve = SurvivalCurve.KaplanMeier<int>(times.ToArray(), hadEvent.ToArray());
            Assert.Equal(0.5, curve.Probabilities[3], 1e-15);
            return curve.Median;
        }
    }

    [Fact]
    public void TheOrderOfThePeopleDoesNotChangeTheCurve()
    {
        var random = new Philox(17);
        var times = new double[80];
        var hadEvent = new bool[80];
        for (var i = 0; i < times.Length; i++)
        {
            times[i] = random.NextInt32(1, 25);
            hadEvent[i] = random.NextInt32(3) > 0;
        }

        var first = SurvivalCurve.KaplanMeier(times, hadEvent);
        for (var trial = 0; trial < 20; trial++)
        {
            var order = Enumerable.Range(0, 80).ToArray();
            random.Shuffle(order.AsSpan());
            AssertSame(first, SurvivalCurve.KaplanMeier(
                Array.ConvertAll(order, i => times[i]), Array.ConvertAll(order, i => hadEvent[i])), 1.0);
        }

        // Days instead of weeks.
        AssertSame(first, SurvivalCurve.KaplanMeier(Array.ConvertAll(times, time => 7.0 * time), hadEvent), 7.0);
    }

    [Fact]
    public void TheCurveIsUnknownAfterTheLastTimeUnlessItHasReachedZero()
    {
        var open = SurvivalCurve.KaplanMeier([2, 4, 9], [true, false, false]);
        Assert.Equal(1.0, open.SurvivalProbability(-1));
        Assert.Equal(1.0, open.SurvivalProbability(1.9));
        Assert.Equal(2.0 / 3.0, open.SurvivalProbability(2), Tolerance);
        Assert.Equal(2.0 / 3.0, open.SurvivalProbability(9), Tolerance);
        Assert.Equal(double.NaN, open.SurvivalProbability(9.1));
        Assert.Equal(double.NaN, open.SurvivalProbability(double.PositiveInfinity));
        Assert.Equal(double.NaN, open.SurvivalProbability(double.NaN));

        var closed = SurvivalCurve.KaplanMeier([2, 4, 9], [true, false, true]);
        Assert.Equal(0.0, closed.SurvivalProbability(9));
        Assert.Equal(0.0, closed.SurvivalProbability(double.PositiveInfinity));
    }

    [Fact]
    public void WithoutEventsTheCurveStaysAtOne()
    {
        var curve = SurvivalCurve.KaplanMeier([3, 1, 2], [false, false, false]);
        Assert.Empty(curve.Times.ToArray());
        Assert.Empty(curve.Probabilities.ToArray());
        Assert.Equal(1.0, curve.SurvivalProbability(3));
        Assert.Equal(double.NaN, curve.SurvivalProbability(3.5));
        Assert.Equal(double.NaN, curve.Median);
        Assert.Equal(3, curve.Count);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(-double.Epsilon)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ATimeThatIsNegativeMissingOrInfiniteIsRefused(double time)
    {
        var error = Assert.Throws<NumericsArgumentException>(
            () => SurvivalCurve.KaplanMeier([1.0, time], [true, false]));
        Assert.Equal("times", error.ParamName);
        Assert.Contains("position 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ArgumentsThatDoNotFitAreRefused()
    {
        Assert.Throws<EmptySequenceException>(() => SurvivalCurve.KaplanMeier<double>([], []));
        var error = Assert.Throws<NumericsArgumentException>(() => SurvivalCurve.KaplanMeier([1, 2], [true]));
        Assert.Equal("hadEvent", error.ParamName);
        Assert.Throws<NumericsArgumentException>(
            () => SurvivalCurve.KaplanMeier([BigInteger.Pow(10, 400)], [true]));
    }

    [Fact]
    public void ExtremeTimesKeepTheirPlaces()
    {
        double[] times = [double.MaxValue, double.Epsilon, -0.0, double.MaxValue / 2.0];
        var curve = SurvivalCurve.KaplanMeier(times, [true, true, true, false]);
        Assert.Equal([0.0, double.Epsilon, double.MaxValue], curve.Times);
        Assert.False(double.IsNegative(curve.Times[0]));
        Assert.Equal([2, 1], SurvivalCurve.KaplanMeier([0.0, 1.0, -0.0], [true, true, true]).Events);

        // The middle of two of the largest times would overflow if they were added first.
        var wide = SurvivalCurve.KaplanMeier([double.MaxValue / 2.0, double.MaxValue], [true, true]);
        Assert.Equal(0.75 * double.MaxValue, wide.Median);
    }

    private static bool[] Events(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetBoolean())];

    private static double OrNaN(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? double.NaN : value.GetDouble();

    private static void AssertSame(SurvivalCurve expected, SurvivalCurve actual, double unit)
    {
        Assert.Equal(expected.Times.ToArray().Select(time => unit * time), actual.Times.ToArray());
        Assert.Equal(expected.AtRisk, actual.AtRisk);
        Assert.Equal(expected.Events, actual.Events);
        Assert.Equal(expected.Probabilities, actual.Probabilities);
        Assert.Equal(expected.StandardErrors, actual.StandardErrors);
        Assert.Equal(unit * expected.Median, actual.Median);
    }

    private static void AssertClose(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], Tolerance * expected[i] is > 0 and var allowed ? allowed : 0.0);
        }
    }
}
