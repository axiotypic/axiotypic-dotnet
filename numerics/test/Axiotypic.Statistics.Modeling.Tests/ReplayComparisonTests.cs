// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.Plans.ReplayResult;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Modeling;

public sealed class ReplayComparisonTests
{
    private static readonly RunEnvironment s_here = new("0.25.0", ".NET 11.0.1", "Ubuntu", "x64", 256);
    private static readonly RunEnvironment s_wider = new("0.25.0", ".NET 11.0.1", "Ubuntu", "x64", 512);

    [Theory]
    [InlineData(1.0, null, Match, Match)]
    [InlineData(1.25, null, Mismatch, Inconclusive)]
    [InlineData(1.25, 0.25, Mismatch, Match)]
    [InlineData(1.25, 0.2, Mismatch, Mismatch)]
    [InlineData(1.25, 0.0, Mismatch, Mismatch)]
    [InlineData(1.0, 0.0, Match, Match)]
    public void TheToleranceAppliesOnlyBetweenEnvironments(double estimate, double? tolerance, ReplayResult same, ReplayResult other)
    {
        var original = Record(s_here, Answer(1, 0, 2));
        foreach (var (environment, expected) in new[] { (s_here, same), (s_wider, other) })
        {
            var comparison = ReplayComparison.Compare(original, Record(environment, Answer(estimate, 0, 2)), tolerance);
            Assert.Equal((expected, environment == s_here, tolerance), (comparison.Result, comparison.IsSameEnvironment, comparison.Tolerance));
            var effect = Assert.Single(Assert.Single(comparison.Methods).Effects);
            Assert.Equal((expected, estimate - 1, 0, 0, estimate - 1),
                (effect.Result, effect.EstimateDifference, effect.LowerDifference, effect.UpperDifference, effect.LargestDifference));
        }
    }

    [Fact]
    public void EachEndOfTheIntervalCounts()
    {
        var original = Record(s_here, Answer(1, 0, 2));
        foreach (var (lower, upper) in new[] { (-0.5, 2.0), (0.5, 2), (0, 1.5), (0, 2.5) })
        {
            var comparison = ReplayComparison.Compare(original, Record(s_wider, Answer(1, lower, upper)), 0.4);
            Assert.Equal((Mismatch, 0.5), (comparison.Result, comparison.Methods[0].Effects[0].LargestDifference));
        }
    }

    [Fact]
    public void AnotherMeaningIsAMismatch()
    {
        var original = Record(s_here, Answer(1, 0, 2));
        foreach (var answer in new[] { Answer(1, 0, 2, level: 0.9), Answer(1, 0, 2, EstimateKind.PosteriorMean) })
        {
            var comparison = ReplayComparison.Compare(original, Record(s_wider, answer), 10);
            Assert.Equal(Mismatch, comparison.Result);
            Assert.StartsWith("Replay: Mismatch.", comparison.ToString(), StringComparison.Ordinal);
            Assert.Contains("An estimate has another kind or another level of its interval.", comparison.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DetailsAreNotCompared() => Assert.Equal(Match, ReplayComparison.Compare(
        Record(s_here, Answer(1, 0, 2, details: MethodValues.Empty.With("seconds", 1))),
        Record(s_here, Answer(1, 0, 2, details: MethodValues.Empty.With("seconds", 2)))).Result);

    [Fact]
    public void AMethodWithNoEstimateAnswersNothing()
    {
        var answered = Record(s_here, Answer(1, 0, 2));
        var failed = Record(s_here, null);
        foreach (var (first, second) in new[] { (answered, failed), (failed, answered), (failed, failed) })
        {
            var comparison = ReplayComparison.Compare(first, second, 1);
            Assert.Equal(Inconclusive, comparison.Result);
            Assert.Empty(comparison.Methods[0].Effects);
        }

        Assert.Contains("The status was Succeeded, and it is Failed in the replay.",
            ReplayComparison.Compare(answered, failed).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void OneMismatchDecidesForAllMethods()
    {
        // The first method agrees, the second did not run, and the third differs.
        var plan = ReplayTests.WithoutAGrid().WithMethod(MethodSpec.Create("idle", "k", 1, Effect)).WithMethod(MethodSpec.Create("third", "k", 1, Effect));
        Assert.Equal((Match, Inconclusive, Mismatch, Mismatch), Compare(3));
        Assert.Equal((Match, Inconclusive, Match, Inconclusive), Compare(1));

        (ReplayResult, ReplayResult, ReplayResult, ReplayResult) Compare(double estimate)
        {
            var comparison = ReplayComparison.Compare(Run(1), Run(estimate));
            Assert.Equal(["wald", "idle", "third"], comparison.Methods.Select(method => method.MethodId));
            return (comparison.Methods[0].Result, comparison.Methods[1].Result, comparison.Methods[2].Result, comparison.Result);
        }

        RunRecord Run(double estimate)
        {
            var bound = plan.Bind(Data(Original), RunRequest.Original(1));
            return RunRecordTests.Finish(bound, s_here,
                [MethodOutcome.Succeeded(bound, Wald, [Answer(1, 0, 4)]), MethodOutcome.Succeeded(bound, "third", [Answer(estimate, 0, 4)])]);
        }
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void TheTextHasBothEnvironmentsUnlessAllMatches(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var original = Record(s_here, Answer(1, 0, 2));
            var other = Record(s_wider, Answer(1.25, 0, 2));
            var comparison = ReplayComparison.Compare(original, other);
            var text = comparison.ToString();
            Assert.StartsWith("Replay: Inconclusive.", text, StringComparison.Ordinal);
            Assert.Contains($"Environment of the record: {s_here}", text, StringComparison.Ordinal);
            Assert.Contains($"Environment of the replay: {s_wider}", text, StringComparison.Ordinal);
            var table = Assert.IsType<TableBlock>(comparison.ToContent(ContentOptions.Default).Blocks[1]);
            Assert.Equal(["wald", "Inconclusive", "The largest difference is 0.25."], table.Rows[0].Select(cell => cell.ToString()));
            var datesOnly = new ContentOptions { FormatProvider = CultureInfo.InvariantCulture.DateTimeFormat };
            Assert.Equal(text, TextContentWriter.Render(comparison, datesOnly));
            var match = ReplayComparison.Compare(original, Record(s_wider, Answer(1, 0, 2))).ToString();
            Assert.StartsWith("Replay: Match.", match, StringComparison.Ordinal);
            Assert.Contains("The numbers are equal.", match, StringComparison.Ordinal);
            Assert.DoesNotContain("Environment", match, StringComparison.Ordinal);
            var close = ReplayComparison.Compare(original, other, 0.5).ToString();
            Assert.Contains("The largest difference is 0.25.", close, StringComparison.Ordinal);
            Assert.DoesNotContain("Environment", close, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AOneStepDifferenceKeepsAllItsDigits()
    {
        var comparison = ReplayComparison.Compare(Record(s_here, Answer(1, 0, 2)), Record(s_here, Answer(double.BitIncrement(1), 0, 2)));
        var text = TextContentWriter.Render(comparison, new ContentOptions { MaxDigits = 1 });
        Assert.Contains("The largest difference is 2.220446049250313E-16.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSmallestDifferenceSurvivesADigitLimit()
    {
        var comparison = ReplayComparison.Compare(Record(s_here, Answer(0, 0, 2)), Record(s_here, Answer(double.Epsilon, 0, 2)));
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL"), MaxDigits = 1 };
        Assert.Contains("The largest difference is 5E\u200E-324.", TextContentWriter.Render(comparison, options), StringComparison.Ordinal);
        Assert.Contains("The largest difference is 5E-324.", comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnyFactMakesAnotherEnvironment()
    {
        Assert.True(s_here.IsSameAs(new("0.25.0", ".NET 11.0.1", "Ubuntu", "x64", 256)));
        Assert.All<RunEnvironment>(
        [
            new("0.25.1", ".NET 11.0.1", "Ubuntu", "x64", 256), new("0.25.0", ".NET 11.0.2", "Ubuntu", "x64", 256),
            new("0.25.0", ".NET 11.0.1", "Windows", "x64", 256), new("0.25.0", ".NET 11.0.1", "Ubuntu", "arm64", 256), s_wider,
        ], other => Assert.False(s_here.IsSameAs(other)));
    }

    [Fact]
    public void TheRecordsNeedTheSameInput()
    {
        var plan = ReplayTests.WithoutAGrid();
        var original = Run(plan, Original, "s", "v1", 1);
        Assert.Equal(Inconclusive, ReplayComparison.Compare(original, Run(plan, Original, "s", "v1", 1)).Result);
        foreach (var (other, word) in new[]
        {
            (Run(plan.WithMethod(MethodSpec.Create("m", "k", 1, Effect)), Original, "s", "v1", 1), "plan"), (Run(plan, Original, "t", "v1", 1), "study"),
            (Run(plan, Original, "s", "v2", 1), "version of the data"), (Run(plan, [.. Original.Reverse()], "s", "v1", 1), "rows"),
            (Run(plan, Original, "s", "v1", 2), "seed"),
        })
        {
            Assert.Contains($"do not have the same {word}.", Assert.Throws<ArgumentException>("replay", () => ReplayComparison.Compare(original, other)).Message,
                StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentNullException>("original", () => ReplayComparison.Compare(null!, original));
        Assert.Throws<ArgumentNullException>("replay", () => ReplayComparison.Compare(original, null!));
        Assert.All([-1, double.NaN, double.PositiveInfinity], value =>
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => ReplayComparison.Compare(original, original, value)));

        static RunRecord Run(AnalysisPlan plan, Cell[] cells, string study, string revision, ulong seed) =>
            RunRecordTests.Finish(plan.Bind(StudyData.FromFrame(study, revision, Frame(cells)).WithUnit("age", "year"), RunRequest.Original(seed)));
    }

    private static ReportedEffect Answer(double estimate, double lower, double upper, EstimateKind kind = EstimateKind.MaximumLikelihood,
        double level = 0.95, MethodValues? details = null) => ReportedEffect.Create(Effect, kind, estimate, level, lower, upper, details);

    // A record of one method, which failed if there is no answer.
    private static RunRecord Record(RunEnvironment environment, ReportedEffect? answer)
    {
        var bound = ReplayTests.WithoutAGrid().Bind(Data(Original), RunRequest.Original(1));
        return RunRecordTests.Finish(bound, environment,
            [answer is null ? MethodOutcome.Failed(bound, Wald, "r") : MethodOutcome.Succeeded(bound, Wald, [answer])]);
    }
}
