// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using Axiotypic.Statistics;
using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

/// <summary>Checks the cases in <c>study-designer-graphs.json</c>, which apps in other languages also read.</summary>
/// <remarks><c>graphs.py</c> beside that file calculates them with NumPy and SciPy.</remarks>
public class CausalCasesTests
{
    private static readonly Cases s_cases = CaseFile.Read<Cases>("study-designer-graphs.json");

    public static TheoryData<string> Names => [.. s_cases.Analyses.Select(@case => @case.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public void Analysis_MatchesTheCase(string name)
    {
        var @case = Find(name);
        var page = Open(@case);
        var analysis = page.Analysis!;
        var graph = analysis.Inputs.Graph;

        AssertNear(@case.Effect, analysis.Effect, s_cases.Tolerances.Effect);
        Assert.Equal(@case.Impossible?.Variable, analysis.Impossible is { } impossible ? graph[impossible.Variable].Name : null);
        if (@case.Impossible is { } limit)
        {
            Assert.Equal(limit.Explained, analysis.Impossible!.Value.Explained, s_cases.Tolerances.Explained);
        }

        AssertChoice(@case.Current, analysis.Current, graph);
        AssertSize(@case.Current.NoSize, page);
        AssertFault(@case.Obstacle, analysis.Obstacle, graph);
        Assert.Equal(@case.Obstacle is null, analysis.HasAnswer);
        Assert.True(analysis.HasAllPredictions);
        Assert.Equal(@case.Predictions.Length, analysis.Predictions.Length);
        foreach (var (expected, pair) in @case.Predictions.Zip(analysis.Predictions))
        {
            Assert.Equal((expected.First, expected.Second), (graph[pair.First].Name, graph[pair.Second].Name));
            Assert.Equal(expected.Alike, GetNames(pair.Alike, graph));
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Remedies_MatchTheCase(string name)
    {
        var @case = Find(name);
        var analysis = Open(@case).Analysis!;

        Assert.Equal(@case.Remedies?.Length ?? 0, analysis.Remedies.Length);
        foreach (var (expected, remedy) in (@case.Remedies ?? []).Zip(analysis.Remedies))
        {
            var graph = remedy.Inputs.Graph;
            Assert.Equal((expected.Measure, expected.Random), (remedy.Measured is { } id ? graph[id].Name : null, remedy.IsRandom));
            AssertChoice(expected.Choice, remedy.Choice, graph);

            // To measure a variable changes no effect.
            var arrows = expected.Arrows ?? @case.Study["arrows"]!.AsArray()
                .Select(arrow => new Arrow((string)arrow!["from"]!, (string)arrow["to"]!, (double)arrow["effect"]!)).ToArray();
            Assert.Equal(arrows.Select(arrow => (arrow.From, arrow.To)),
                graph.Arrows.Select(arrow => (graph[arrow.From].Name, graph[arrow.To].Name)));
            Assert.All(arrows.Zip(graph.Arrows), pair => Assert.Equal(pair.First.Effect, pair.Second.Effect, s_cases.Tolerances.Effect));
        }
    }

    // The first case has every choice of its variables. Only the valid ones can go to the planner.
    [Fact]
    public void Choices_MatchTheCase_AndOnlyValidOnesCanBePlanned()
    {
        var @case = Find("tutoring");
        var analysis = Open(@case).Analysis!;
        var graph = analysis.Inputs.Graph;

        Assert.True(analysis.HasAllChoices);
        Assert.Equal(32, @case.Choices!.Length);
        Assert.Equal(@case.Choices.Length, analysis.Choices.Length);
        foreach (var (expected, choice) in @case.Choices.Zip(analysis.Choices))
        {
            AssertChoice(expected, choice, graph);
            var page = GetPage(analysis.Inputs with { Adjusted = [.. choice.Adjusted] });
            AssertChoice(expected, page.Analysis!.Current, graph);
            var study = page.CreateStudy(new());
            Assert.Equal(expected.Valid, study is not null);
            if (study is not null)
            {
                Assert.Equal(expected.Adjusted, study.Regression!.Adjusted);
                Assert.Equal(expected.Spread!.Value, study.Regression.Spread, s_cases.Tolerances.Spread);
            }
        }
    }

    // The power is that of the current choice, so the two pages agree.
    [Theory]
    [MemberData(nameof(Names))]
    [Trait("Tier", "Slow")]
    public void Plans_MatchTheCase(string name)
    {
        var @case = Find(name);
        var page = Open(@case);
        Assert.NotEmpty(@case.Plans);
        foreach (var expected in @case.Plans)
        {
            var before = expected.Before;
            var study = page.CreateStudy(new()
            {
                StandardDeviation = before.StandardDeviation ?? double.NaN,
                Analysis = before.Analysis,
                Claim = before.Claim,
                Level = before.Level,
                GainIsUncertain = before.GainIsUncertain,
            });
            Assert.Equal(expected.Inputs is null, study is null);
            Assert.Equal(expected.Inputs is null, expected.Results is null);
            if (study is not null)
            {
                AssertInputs(expected.Inputs!, study);
                Assert.Equal(@case.Current.Power!.Value, expected.Results!.Power, s_cases.Tolerances.Power);
                AssertResults(expected.Results, Plan(study));
            }
        }
    }

    [Fact]
    public void Tutoring_IsTheExampleOfThePage() => Assert.True(
        JsonNode.DeepEquals(Find("tutoring").Study, JsonNode.Parse(GraphFile.Write(CausalInputs.Example))));

    private static Case Find(string name) => s_cases.Analyses.Single(@case => @case.Name == name);

    private static CausalPage Open(Case @case) => GetPage(GraphFile.Read(@case.Study.ToJsonString()).Inputs);

    private static StudyPlan Plan(StudyInputs study)
    {
        Assert.Empty(study.GetProblems());
        return new StudyPlanner().Plan(study, TestContext.Current.CancellationToken);
    }

    private static IEnumerable<string> GetNames(IEnumerable<int> ids, CausalGraph graph) => ids.Select(id => graph[id].Name);

    private static void AssertChoice(ExpectedChoice expected, Choice choice, CausalGraph graph)
    {
        Assert.Equal(expected.Adjusted, GetNames(choice.Adjusted, graph));
        Assert.Equal(expected.Valid, choice.IsValid);
        Assert.Equal(expected.Faults.Length, choice.Faults.Length);
        Assert.All(expected.Faults.Zip(choice.Faults), pair => AssertFault(pair.First, pair.Second, graph));
        AssertNear(expected.Finds, choice.Finds, s_cases.Tolerances.Finds);
        AssertNear(expected.Spread, choice.Spread, s_cases.Tolerances.Spread);
        AssertNear(expected.Power, choice.Power, s_cases.Tolerances.Power);
        Assert.Equal(expected.People, choice.PeopleNeeded);
    }

    private static void AssertFault(Fault? expected, ChoiceFault? fault, CausalGraph graph)
    {
        Assert.Equal(expected is null, fault is null);
        if (expected is not null)
        {
            Assert.Equal((expected.Kind, expected.Variable), (fault!.Kind, graph[fault.Variable].Name));
            Assert.Equal(expected.Sources, GetNames(fault.Sources, graph));
            Assert.Equal(expected.Fix, fault.Fix is { } fix ? graph[fix].Name : null);
        }
    }

    // The results have the same null for each reason. The page is what tells them apart.
    private static void AssertSize(NoSize? expected, CausalPage page)
    {
        Assert.Equal(expected is null, page.Analysis!.Current.PeopleNeeded is not null);
        if (expected == NoSize.Impossible)
        {
            Assert.Empty(page.Tiles);
            return;
        }

        var size = page.Tiles[3];
        Assert.Equal(
            expected switch
            {
                NoSize.Biased => ("None", "More people do not remove bias."),
                NoSize.NoEffect => ("None", "There is no effect to find."),
                NoSize.OverLimit => ("Over 100,000", "people in total"),
                _ => (StudyText.Count(page.Analysis.Current.PeopleNeeded!.Value), "people in total"),
            },
            (size.Value, size.Caption));
    }

    private static void AssertInputs(PlannerInputs expected, StudyInputs study)
    {
        var regression = study.Regression!;
        Assert.Equal((StudyDesign.Regression, expected.Analysis, expected.Claim), (study.Design, study.Analysis, study.Claim));
        Assert.Equal((expected.Cause, expected.Outcome, expected.LowersOutcome),
            (regression.Cause, regression.Outcome, regression.LowersOutcome));
        Assert.Equal(expected.Adjusted, regression.Adjusted);
        Assert.Equal(expected.Spread, regression.Spread, s_cases.Tolerances.Spread);
        Assert.Equal(expected.Gain, study.Gain, s_cases.Tolerances.Gain);
        Assert.Equal(expected.StandardDeviation, study.StandardDeviation, s_cases.Tolerances.StandardDeviation);
        Assert.Equal(expected.GainStandardDeviation, study.GainStandardDeviation, s_cases.Tolerances.GainStandardDeviation);
        Assert.Equal(expected.Level, study.Level, s_cases.Tolerances.Level);
        Assert.Equal(expected.TargetPercent, study.TargetPercent, s_cases.Tolerances.TargetPercent);
        Assert.Equal(expected.People, study.Size);
        Assert.Equal(expected.GainIsUncertain, study.GainIsUncertain);
    }

    private static void AssertResults(PlannerResults expected, StudyPlan plan)
    {
        Assert.Equal(expected.DegreesOfFreedom, plan.Planned.DegreesOfFreedom);
        Assert.Equal(expected.StandardError, plan.Planned.StandardError, s_cases.Tolerances.StandardError);
        Assert.Equal(expected.CriticalEstimate, plan.CriticalEstimate, s_cases.Tolerances.CriticalEstimate);
        Assert.Equal(expected.SmallestGain, plan.SmallestGain, s_cases.Tolerances.SmallestGain);
        Assert.Equal(expected.Power, plan.Planned.Power, s_cases.Tolerances.Power);
        Assert.Equal((expected.SizeForPower.Status, expected.SizeForPower.Size), (plan.SizeForPower.Status, plan.SizeForPower.Size));

        // A fixed gain has neither.
        Assert.Equal(expected.Success is null, plan.ProbabilityOfSuccess is null);
        Assert.Equal(expected.SizeForSuccess is null, plan.SizeForSuccess is null);
        if (expected is { Success: { } chance, SizeForSuccess: { } size })
        {
            var success = plan.SizeForSuccess!.Value;
            Assert.Equal(chance, plan.ProbabilityOfSuccess!.Value, s_cases.Tolerances.Success);
            Assert.Equal((size.Status, size.Size), (success.Status, success.Size));
            Assert.Equal(size.Ceiling!.Value, success.Ceiling, s_cases.Tolerances.Ceiling);
        }
    }

    // The file has null where the app has a number that is not a number.
    private static void AssertNear(double? expected, double actual, double tolerance)
    {
        if (expected is { } value)
        {
            Assert.Equal(value, actual, tolerance);
        }
        else
        {
            Assert.True(double.IsNaN(actual));
        }
    }

    private enum NoSize
    {
        Biased,
        NoEffect,
        OverLimit,
        Impossible,
    }

    private sealed record Cases(string Description, Tolerances Tolerances, Case[] Analyses);

    private sealed record Tolerances(
        double Effect, double Explained, double Finds, double Spread, double Gain, double StandardDeviation,
        double GainStandardDeviation, double Level, double TargetPercent, double Power, double StandardError,
        double CriticalEstimate, double SmallestGain, double Success, double Ceiling);

    private sealed record Case(
        string Name, JsonObject Study, double? Effect, ExpectedChoice Current, Pair[] Predictions, PlannedStudy[] Plans,
        Limit? Impossible = null, ExpectedChoice[]? Choices = null, Fault? Obstacle = null, ExpectedRemedy[]? Remedies = null);

    private sealed record Limit(string Variable, double Explained);

    private sealed record ExpectedChoice(
        string[] Adjusted, bool Valid, Fault[] Faults, double? Finds, double? Spread, double? Power, int? People, NoSize? NoSize = null);

    private sealed record Fault(ChoiceFaultKind Kind, string Variable, string[] Sources, string? Fix);

    private sealed record ExpectedRemedy(string? Measure, bool Random, ExpectedChoice Choice, Arrow[]? Arrows = null);

    private sealed record Arrow(string From, string To, double Effect);

    private sealed record Pair(string First, string Second, string[] Alike);

    private sealed record PlannedStudy(PlannerSettings Before, PlannerInputs? Inputs, PlannerResults? Results);

    private sealed record PlannerSettings(
        double? StandardDeviation, AnalysisKind Analysis, StudyClaim Claim, double Level, bool GainIsUncertain);

    private sealed record PlannerInputs(
        string Cause, string Outcome, string[] Adjusted, double Spread, bool LowersOutcome, double Gain, double StandardDeviation,
        bool GainIsUncertain, double GainStandardDeviation, AnalysisKind Analysis, StudyClaim Claim, double Level, int People,
        double TargetPercent);

    private sealed record PlannerResults(
        double DegreesOfFreedom, double StandardError, double CriticalEstimate, double SmallestGain, double Power, double? Success,
        PlannerSize SizeForPower, PlannerSize? SizeForSuccess);

    private sealed record PlannerSize(PlannedSizeStatus Status, int? Size, double? Ceiling = null);
}
