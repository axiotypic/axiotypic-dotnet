// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;
using StudyDesigner.Core.Forms;
using StudyDesigner.Core.Pages;
using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// A study of the mean of one or two groups, with a t test or a Bayesian analysis. The three ways to get a gain from means differ
/// only in these values.
/// </summary>
public sealed class MeansStudy : StudyKind<MeansInputs>
{
    private MeansStudy(string name, string factory, Func<double, AlternativeHypothesis, double, PlannedTTest> createTest)
        : base(name) => (Factory, Design) = (factory, new TestOfMeans(createTest));

    /// <summary>Two groups of different people. The gain is the difference between their means.</summary>
    public static MeansStudy TwoGroups { get; } = new("Two independent groups", nameof(PlannedTTest.TwoSample), PlannedTTest.TwoSample)
    {
        HasTwoGroups = true,
        Words = SizeWords.PerGroup,
    };

    /// <summary>The same people before and after. The gain is the mean of their changes.</summary>
    public static MeansStudy Paired { get; } = new("The same people twice", nameof(PlannedTTest.Paired), PlannedTTest.Paired)
    {
        Measure = "changes",
    };

    /// <summary>One group, compared with a fixed value. The gain is the distance of its mean from that value.</summary>
    public static MeansStudy OneGroup { get; } = new("One group", nameof(PlannedTTest.OneSample), PlannedTTest.OneSample);

    /// <summary>Whether the study has two groups of different people.</summary>
    internal bool HasTwoGroups { get; private init; }

    /// <summary>The words for the size.</summary>
    internal SizeWords Words { get; private init; } = SizeWords.People;

    /// <summary>The name of the method that creates the test.</summary>
    internal string Factory { get; }

    /// <summary>The test.</summary>
    internal TTestDesign Design { get; }

    // What the standard deviation belongs to.
    private string Measure { get; init; } = "scores";

    /// <inheritdoc/>
    public override StudyInputs CreateInputs() => new MeansInputs(this);

    /// <inheritdoc/>
    protected override ImmutableArray<FormSection> GetForm(MeansInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var fields = FieldFactory.For(inputs);
        var test = fields.ForPart(static part => part.TTest, static (old, part) => old with { TTest = part });
        var bayesian = fields.ForPart(static part => part.Bayesian, static (old, part) => old with { Bayesian = part });
        var target = TargetChance.GetField(
            inputs.Target, fields.ForPart(static part => part.Target, static (old, part) => old with { Target = part }));
        var goals = inputs.Goals.GetFields(fields.ForPart(static part => part.Goals, static (old, part) => old with { Goals = part }),
            inputs.UsesGainThatMatters, inputs.UsesNarrowWidth);
        var isTest = inputs.Analysis == AnalysisKind.PValue;
        return
        [
            new("What is true",
            [
                .. inputs.Expected.GetFields(
                    fields.ForPart(static part => part.Expected, static (old, part) => old with { Expected = part }),
                    $"SD of the {Measure}"),
            ]),
            new("How the study will be analyzed",
            [
                fields.Choice(nameof(MeansInputs.Analysis), "Analysis", AnalysisNames.All, (int)inputs.Analysis,
                    static (old, analysis) => old with { Analysis = (AnalysisKind)analysis }) with { ShowsAllOptions = true },
                .. isTest ? inputs.TTest.GetAnalysisFields(test) : [.. inputs.Bayesian.GetAnalysisFields(bayesian), .. goals],
            ]),
            isTest ? inputs.TTest.GetSizeSection(test, Words, target, goals) : inputs.Bayesian.GetSimulationSection(bayesian, Words, target),
        ];
    }

    /// <inheritdoc/>
    protected override PageSimulation? CreateSimulation(MeansInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return inputs.Analysis == AnalysisKind.PosteriorProbability ? new SimulationState(inputs) : null;
    }

    /// <inheritdoc/>
    protected override Func<MeansInputs, CancellationToken, StudyPage> CreateCalculation()
    {
        var planner = new StudyPlanner();
        return (inputs, cancellationToken) => PlanPage.Create(inputs, planner.Plan(inputs.ToTTest(), cancellationToken));
    }

    /// <inheritdoc/>
    protected override IEnumerable<Assumption> GetAssumptions(MeansInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var goals = inputs.Goals.GetAssumptions(inputs.UsesGainThatMatters, inputs.UsesNarrowWidth);
        return
        [
            new("Design", Name),
            .. inputs.Expected.GetAssumptions($"Standard deviation of {Measure}"),
            .. inputs.Analysis == AnalysisKind.PValue
                ? [.. inputs.TTest.GetAssumptions(Words), .. goals]
                : inputs.Bayesian.GetAssumptions(goals),
            inputs.Target.ToAssumption(),
        ];
    }

    /// <inheritdoc/>
    protected override string CreateCode(MeansInputs inputs) => MeansCode.Create(inputs);

    private sealed record TestOfMeans(Func<double, AlternativeHypothesis, double, PlannedTTest> Create) : TTestDesign
    {
        public override StudyTest CreateTest(double standardDeviation, AlternativeHypothesis alternative, double level) =>
            StudyTest.ForMeans(Create(standardDeviation, alternative, level));
    }
}
