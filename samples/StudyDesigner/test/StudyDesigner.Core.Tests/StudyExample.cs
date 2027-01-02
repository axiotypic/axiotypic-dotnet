// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core;

/// <summary>
/// The inputs of any kind of study in one flat record, so that a test can change one value with a short <c>with</c> expression. The
/// app itself has no such record.
/// </summary>
internal sealed record StudyExample
{
    private static readonly MeansInputs s_usual = new(MeansStudy.TwoGroups);

    public StudyDesign Design { get; init; }

    public RegressionDesign? Regression { get; init; }

    public double Gain { get; init; } = s_usual.Expected.Gain;

    public double StandardDeviation { get; init; } = s_usual.Expected.StandardDeviation;

    public bool GainIsUncertain { get; init; } = s_usual.Expected.GainIsUncertain;

    public double GainStandardDeviation { get; init; } = s_usual.Expected.GainStandardDeviation;

    public AnalysisKind Analysis { get; init; }

    public StudyClaim Claim { get; init; }

    public double Level { get; init; } = s_usual.TTest.Level;

    public double Size { get; init; } = s_usual.TTest.Size;

    public double TargetPercent { get; init; } = s_usual.Target.TargetPercent;

    public double PriorMean { get; init; } = s_usual.Bayesian.PriorMean;

    public double PriorStandardDeviation { get; init; } = s_usual.Bayesian.PriorStandardDeviation;

    public double ClaimAbove { get; init; } = s_usual.Bayesian.ClaimAbove;

    public double GainThatMatters { get; init; } = s_usual.Goals.GainThatMatters;

    public double NarrowWidth { get; init; } = s_usual.Goals.NarrowWidth;

    public string Sizes { get; init; } = s_usual.Bayesian.Sizes;

    public double Studies { get; init; } = s_usual.Bayesian.Studies;

    public double Seed { get; init; } = s_usual.Bayesian.Seed;

    private ExpectedGain Expected => new()
    {
        Gain = Gain,
        StandardDeviation = StandardDeviation,
        GainIsUncertain = GainIsUncertain,
        GainStandardDeviation = GainStandardDeviation,
    };

    private TTestInputs TTest => new() { Claim = Claim, Level = Level, Size = Size };

    private TargetChance Target => new() { TargetPercent = TargetPercent };

    private StudyGoals Goals => new() { GainThatMatters = GainThatMatters, NarrowWidth = NarrowWidth };

    /// <summary>The inputs as the module of this kind has them.</summary>
    public StudyInputs ToInputs() => Design == StudyDesign.Regression
        ? new RegressionInputs(Regression!) { Expected = Expected, TTest = TTest, Target = Target, Goals = Goals }
        : ToMeans();

    public MeansInputs ToMeans() => new(Design switch
    {
        StudyDesign.TwoGroups => MeansStudy.TwoGroups,
        StudyDesign.Paired => MeansStudy.Paired,
        StudyDesign.OneGroup => MeansStudy.OneGroup,
        _ => throw new InvalidOperationException("A regression is not a study of means."),
    })
    {
        Expected = Expected,
        Analysis = Analysis,
        TTest = TTest,
        Target = Target,
        Goals = Goals,
        Bayesian = new()
        {
            PriorMean = PriorMean,
            PriorStandardDeviation = PriorStandardDeviation,
            ClaimAbove = ClaimAbove,
            Sizes = Sizes,
            Studies = Studies,
            Seed = Seed,
        },
    };

    /// <summary>The study as the planner of t tests needs it.</summary>
    public TTestStudy ToTTest() => ToInputs() switch
    {
        MeansInputs means => means.ToTTest(),
        RegressionInputs regression => regression.ToTTest(),
        _ => throw new InvalidOperationException("This kind of study has no t test."),
    };

    /// <summary>Calculates the page.</summary>
    public Pages.StudyPage ToPage() => new StudyCalculator().Calculate(ToInputs(), TestContext.Current.CancellationToken);

    /// <summary>Plans the t test.</summary>
    public StudyPlan ToPlan() => new StudyPlanner().Plan(ToTTest(), TestContext.Current.CancellationToken);
}
