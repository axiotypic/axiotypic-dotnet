// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Forms;
using StudyDesigner.Core.Pages;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// One group in which the cause varies, analyzed with a regression that a causal graph chose. The test is for the coefficient of
/// the cause.
/// </summary>
public sealed class RegressionStudy : StudyKind<RegressionInputs>
{
    private RegressionStudy()
        : base("From the causal graph")
    {
    }

    /// <summary>The kind.</summary>
    public static RegressionStudy Instance { get; } = new();

    /// <summary>The words for the size.</summary>
    internal static SizeWords Words => SizeWords.People;

    /// <summary>A person cannot start here. The causal graph page hands over the inputs.</summary>
    public override StudyInputs? CreateInputs() => null;

    /// <inheritdoc/>
    protected override ImmutableArray<FormSection> GetForm(RegressionInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var fields = FieldFactory.For(inputs);
        var test = fields.ForPart(static part => part.TTest, static (old, part) => old with { TTest = part });
        return
        [
            new("What is true",
            [
                new FormNote(inputs.Regression.DescribeGain()),
                .. inputs.Expected.GetFields(
                    fields.ForPart(static part => part.Expected, static (old, part) => old with { Expected = part }),
                    "SD of the scores"),
            ]),
            new("How the study will be analyzed",
            [
                // The app plans only a p-value for a regression. The choice stays in sight, so that a person sees what they have.
                fields.Choice("Analysis", "Analysis", AnalysisNames.All, (int)AnalysisKind.PValue, static (old, _) => old)
                    with { ShowsAllOptions = true, IsEnabled = false },
                .. inputs.TTest.GetAnalysisFields(test),
            ]),
            inputs.TTest.GetSizeSection(test, Words, TargetChance.GetField(
                inputs.Target, fields.ForPart(static part => part.Target, static (old, part) => old with { Target = part })),
                inputs.Goals.GetFields(fields.ForPart(static part => part.Goals, static (old, part) => old with { Goals = part }),
                    inputs.Expected.GainIsUncertain, inputs.TTest.HasWidth)),
        ];
    }

    /// <inheritdoc/>
    protected override Func<RegressionInputs, CancellationToken, StudyPage> CreateCalculation()
    {
        var planner = new StudyPlanner();
        return (inputs, cancellationToken) => PlanPage.Create(inputs, planner.Plan(inputs.ToTTest(), cancellationToken));
    }

    /// <inheritdoc/>
    protected override IEnumerable<Assumption> GetAssumptions(RegressionInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var regression = inputs.Regression;
        var tested = inputs.TTest.Claim == StudyClaim.GainOrLoss ? " of the cause's coefficient"
            : $" for a {(regression.LowersOutcome ? "negative" : "positive")} coefficient of the cause";
        return
        [
            new("Design", Name),
            new("Regression", regression.ToFormula()),
            new("Meaning of the gain", regression.DescribeGain()),
            new("Spread of the coefficient", $"{regression.Spread.ToString("0.######", StudyText.Culture)} times the standard deviation " +
                "of scores. The standard error is about this divided by the square root of the number of people."),
            .. inputs.Expected.GetAssumptions("Standard deviation of scores"),
            .. inputs.TTest.GetAssumptions(Words, tested),
            .. inputs.Goals.GetAssumptions(inputs.Expected.GainIsUncertain, inputs.TTest.HasWidth),
            inputs.Target.ToAssumption(),
        ];
    }

    /// <inheritdoc/>
    protected override string CreateCode(RegressionInputs inputs) => RegressionCode.Create(inputs);
}
