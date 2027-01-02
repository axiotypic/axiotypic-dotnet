// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class LogRankTestTests
{
    // Set before the library had a result. ReferenceValues/README.md gives the reasons.
    private const double StatisticTolerance = 1e-12;
    private const double PValueTolerance = 1e-11;

    private static readonly JsonElement s_reference = ReferenceFile.Load("survival.json").GetProperty("cases");

    public static TheoryData<string> References =>
        [.. from entry in s_reference.EnumerateArray()
            where entry.GetProperty("logRank").ValueKind != JsonValueKind.Null
            select entry.GetProperty("name").GetString()!];

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatchesInAnyOrder(string name)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        var expected = entry.GetProperty("logRank");
        var people = (from someGroup in entry.GetProperty("groups").EnumerateArray()
                      let label = someGroup.GetProperty("name").GetString()!
                      from pair in someGroup.GetProperty("times").EnumerateArray()
                          .Zip(someGroup.GetProperty("hadEvent").EnumerateArray())
                      select (Time: pair.First.GetInt32(), HadEvent: pair.Second.GetBoolean(), Group: label)).ToArray();

        // Shuffling the people also changes which group appears first.
        var random = new Philox(1787);
        for (var trial = 0; trial < 12; trial++)
        {
            Check(Test(people, 1));
            Check(Test(people, 7));
            random.Shuffle(people.AsSpan());
        }

        void Check(TableTestResult test)
        {
            Assert.Equal(expected.GetProperty("degreesOfFreedom").GetInt32(), test.DegreesOfFreedom);
            AssertClose(expected.GetProperty("statistic").GetDouble(), test.Statistic, StatisticTolerance);
            AssertClose(expected.GetProperty("pValue").GetDouble(), test.PValue, PValueTolerance);
        }
    }

    [Fact]
    public void ThreeGroupsMatchTheValuesInTheIssue()
    {
        int[] times = [1, 3, 5, 2, 4, 6, 7, 8, 9];
        bool[] hadEvent = [true, true, true, true, true, true, true, true, true];
        var test = LogRankTest.IndependentSamples(times, hadEvent, [1, 1, 1, 2, 2, 2, 3, 3, 3]);
        Assert.Equal(7.003325, test.Statistic, 5e-7);
        Assert.Equal(2, test.DegreesOfFreedom);
        Assert.Equal(0.0301472, test.PValue, 5e-8);
    }

    [Fact]
    public void TwoGroupsMatchTheMantelHaenszelTestOfTheSameTables()
    {
        // Events at 1, 2 (two at once) and 4. The second group has someone who leaves at 2.
        TwoWayTable[] tables =
        [
            TwoWayTable.Analyze([1, 2, 0, 3], 2, 2),
            TwoWayTable.Analyze([1, 1, 1, 2], 2, 2),
            TwoWayTable.Analyze([0, 1, 1, 0], 2, 2),
        ];
        var expected = StratifiedTable.MantelHaenszel(tables, continuityCorrection: false).Test;
        var test = LogRankTest.IndependentSamples(
            [1, 2, 5, 2, 2, 4], [true, true, false, true, false, true], ["a", "a", "a", "b", "b", "b"]);
        Assert.Equal(expected.Statistic, test.Statistic, 1e-14);
    }

    [Fact]
    public void AGroupWithNobodyLeftAtTheFirstEventGivesNaNInAnyPosition()
    {
        (int, bool, string)[] people =
        [
            (1, false, "left"), (2, false, "left"), (3, true, "a"), (4, true, "a"), (9, false, "a"),
            (5, true, "b"), (7, false, "b"), (8, true, "b"),
        ];
        var random = new Philox(3);
        for (var trial = 0; trial < 50; trial++)
        {
            var test = Test(people, 1);
            Assert.Equal(double.NaN, test.Statistic);
            Assert.Equal(double.NaN, test.PValue);
            Assert.Equal(2, test.DegreesOfFreedom);
            random.Shuffle(people.AsSpan());
        }

        // Someone who leaves at the time of the first event was still at risk then.
        people = Array.ConvertAll(people, person => person is (2, _, _) ? (3, false, "left") : person);
        Assert.True(double.IsFinite(Test(people, 1).Statistic));
    }

    // Rounding over this many event times can hide that the covariance matrix is singular.
    [Fact]
    public void AGroupWithNobodyLeftAtTheFirstOfManyEventsGivesNaNInEitherOrder()
    {
        int[] pattern = [0, 1, 1, 2, 2];
        int[] times = [.. Enumerable.Range(1, 850), 0];
        bool[] hadEvent = [.. Enumerable.Repeat(true, 850), false];
        int[] groups = [.. Enumerable.Range(0, 850).Select(i => pattern[i % 5]), 3];
        Assert.Equal(double.NaN, LogRankTest.IndependentSamples(times, hadEvent, groups).PValue);

        Array.Reverse(times);
        Array.Reverse(hadEvent);
        Array.Reverse(groups);
        Assert.Equal(double.NaN, LogRankTest.IndependentSamples(times, hadEvent, groups).PValue);
    }

    [Fact]
    public void WithoutAnyInformationTheResultIsNaN()
    {
        var none = LogRankTest.IndependentSamples([1, 2, 3], [false, false, false], [0, 1, 0]);
        Assert.Equal(double.NaN, none.Statistic);
        Assert.Equal(double.NaN, none.PValue);
        Assert.Equal(1, none.DegreesOfFreedom);

        // Everyone has the event at once, so no group can have more than its share.
        var together = LogRankTest.IndependentSamples([2, 2, 2, 1], [true, true, true, false], [0, 1, 0, 1]);
        Assert.Equal(double.NaN, together.Statistic);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ATimeThatIsNegativeMissingOrInfiniteIsRefused(double time)
    {
        var error = Assert.Throws<NumericsArgumentException>(
            () => LogRankTest.IndependentSamples([1.0, time], [true, false], ["a", "b"]));
        Assert.Equal("times", error.ParamName);
    }

    [Fact]
    public void AMissingGroupIsRefusedByPositionAndIsNotAGroupOfItsOwn()
    {
        Check([1.0, 2.0, double.NaN, 1.0]);
        Check<NaInt<int>>([1, 2, NaInt<int>.Na, 1]);
        Check(["a", "b", null!, "a"]);

        static void Check<TGroup>(TGroup[] groups)
            where TGroup : notnull
        {
            var error = Assert.Throws<NumericsArgumentException>(
                () => LogRankTest.IndependentSamples<int, TGroup>([1, 2, 3, 4], [true, true, true, true], groups));
            Assert.Equal("groups", error.ParamName);
            Assert.Contains("position 2", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ArgumentsThatDoNotFitAreRefused()
    {
        Assert.Throws<EmptySequenceException>(() => LogRankTest.IndependentSamples<int, int>([], [], []));
        AssertParameter("hadEvent", () => LogRankTest.IndependentSamples([1, 2], [true], ["a", "b"]));
        AssertParameter("groups", () => LogRankTest.IndependentSamples([1, 2], [true, true], ["a"]));
        AssertParameter("groups", () => LogRankTest.IndependentSamples([1, 2], [true, true], ["a", "a"]));
        AssertParameter("groups", () => LogRankTest.IndependentSamples([1, 2], [true, true], ["a", null!]));

        var many = Enumerable.Range(0, 1026).ToArray();
        var hadEvent = Array.ConvertAll(many, _ => true);
        AssertParameter("groups", () => LogRankTest.IndependentSamples(many, hadEvent, many));
    }

    private static TableTestResult Test((int Time, bool HadEvent, string Group)[] people, int unit) =>
        LogRankTest.IndependentSamples(
            Array.ConvertAll(people, person => unit * person.Time),
            Array.ConvertAll(people, person => person.HadEvent),
            Array.ConvertAll(people, person => person.Group));

    private static void AssertParameter(string name, Action action) =>
        Assert.Equal(name, Assert.Throws<NumericsArgumentException>(action).ParamName);

    private static void AssertClose(double expected, double actual, double tolerance) =>
        Assert.Equal(expected, actual, tolerance * expected);
}
