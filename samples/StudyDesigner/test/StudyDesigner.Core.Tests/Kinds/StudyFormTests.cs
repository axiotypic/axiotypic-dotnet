// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Forms;

namespace StudyDesigner.Core.Kinds;

/// <summary>Checks the forms of the kinds in the app. The window draws them in this order.</summary>
public class StudyFormTests
{
    [Fact]
    public void TTest_HasItsFieldsInOrder()
    {
        Assert.Equal(
            [
                "# What is true", "[Gain (points) | SD of the scores]", "The gain is uncertain", "SD of plausible gains (points)",
                "(About 95% of plausible gains are from \u22120.9 to 10.9 points.)",
                "# How the study will be analyzed", "Analysis", "Claim", "Significance level",
                "# Size and target", "People per group", "Target chance of success (%)", "Smallest gain that matters (points)",
            ],
            Describe(Examples.Plan));
        Assert.Equal(
            [
                "# What is true", "[Gain (points) | SD of the changes]", "The gain is uncertain",
                "# How the study will be analyzed", "Analysis", "Claim", "Significance level",
                "# Size and target", "People", "Target chance of success (%)",
            ],
            Describe(Examples.Plan with { Design = StudyDesign.Paired, GainIsUncertain = false }));
        Assert.Equal(
            ["Target chance of success (%)", "Smallest gain that matters (points)", "A narrow interval is at most (points)"],
            Describe(Examples.Plan with { Claim = StudyClaim.GainOrLoss }).TakeLast(3));
    }

    [Fact]
    public void BayesianAnalysis_HasItsFieldsInOrder() => Assert.Equal(
        [
            "# What is true", "[Gain (points) | SD of the scores]", "The gain is uncertain", "SD of plausible gains (points)",
            "(About 95% of plausible gains are from \u22120.9 to 10.9 points.)",
            "# How the study will be analyzed", "Analysis", "[Prior mean | Prior SD]", "Claim a gain if its probability is above",
            "A narrow interval is at most (points)",
            "# Sizes and simulation", "People, separated by commas", "[Studies per size | Seed]", "Target chance of success (%)",
        ],
        Describe(Examples.Simulation with { Design = StudyDesign.OneGroup }));

    [Fact]
    public void Regression_SaysWhatAGainIs_AndHasOneAnalysis()
    {
        Assert.Equal(
            [
                "# What is true",
                "(The gain is what one SD more tutoring adds to score among people with the same prior grade and exam version.)",
                "[Gain (points) | SD of the scores]", "The gain is uncertain", "SD of plausible gains (points)",
                "(About 95% of plausible gains are from 0.04 to 3.96 points.)",
                "# How the study will be analyzed", "Analysis", "Claim", "Significance level",
                "# Size and target", "People", "Target chance of success (%)", "Smallest gain that matters (points)",
            ],
            Describe(Examples.Regression));
        Assert.Equal("A narrow interval is at most (points)",
            Describe(Examples.Regression with { Claim = StudyClaim.GainOrLoss }).Last());

        var inputs = Examples.Regression.ToInputs();
        var analysis = Assert.Single(GetFields(inputs).OfType<ChoiceField>(), field => field.ShowsAllOptions);
        Assert.Equal((false, 0), (analysis.IsEnabled, analysis.Selected));
        Assert.Same(inputs, analysis.Change(inputs, 1));
    }

    [Fact]
    public void Regression_NamesTheVariablesOfTheGraph()
    {
        Assert.Equal("The gain is what one SD more tutoring adds to score.", new RegressionDesign("Tutoring", "Score", [], 1).DescribeGain());
        Assert.Equal("The gain is how far one SD more dose lowers pain.",
            new RegressionDesign("Dose", "Pain", [], 1, LowersOutcome: true).DescribeGain());
    }

    [Fact]
    public void PlausibleGains_HaveARange_OnceTheInputsSayIt()
    {
        var expected = new ExpectedGain { Gain = 5 };
        Assert.Equal("About 95% of plausible gains are from \u22120.9 to 10.9 points.", expected.DescribePlausibleGains());
        Assert.Null(new ExpectedGain().DescribePlausibleGains());
        Assert.Null((expected with { GainIsUncertain = false }).DescribePlausibleGains());
        Assert.Null((expected with { GainStandardDeviation = double.NaN }).DescribePlausibleGains());
    }

    // A person cannot correct a problem that no field shows.
    [Fact]
    public void EveryProblem_IsNextToItsField()
    {
        var wrong = new StudyExample
        {
            Regression = Examples.Regression.Regression,
            Gain = -1,
            StandardDeviation = 0,
            GainStandardDeviation = 0,
            Level = 0.7,
            Size = 1.5,
            TargetPercent = 100,
            PriorMean = double.NaN,
            PriorStandardDeviation = 0,
            ClaimAbove = 1,
            GainThatMatters = -1,
            NarrowWidth = 0,
            Sizes = "",
            Studies = 1,
            Seed = -1,
        };
        Check(wrong, 7);
        Check(wrong with { Claim = StudyClaim.GainOrLoss }, 8);
        Check(wrong with { Design = StudyDesign.Regression, Claim = StudyClaim.GainOrLoss }, 8);
        Check(wrong with { Analysis = AnalysisKind.PosteriorProbability }, 11);

        // An empty gain is where everybody starts.
        Assert.All(GetFields((wrong with { Gain = double.NaN }).ToInputs()).Where(field => field.Id == nameof(ExpectedGain.Gain)),
            field => Assert.Null(field.Problem));

        static void Check(StudyExample example, int count)
        {
            var inputs = example.ToInputs();
            var problems = inputs.GetProblems();
            Assert.Equal(count, problems.Length);
            Assert.Equal(problems.Select(problem => (problem.Field, (string?)problem.Message)).Order(),
                GetFields(inputs).Where(field => field.Problem is not null).Select(field => (field.Id, field.Problem)).Order());
        }
    }

    [Theory]
    [InlineData(StudyDesign.TwoGroups, AnalysisKind.PValue)]
    [InlineData(StudyDesign.TwoGroups, AnalysisKind.PosteriorProbability)]
    [InlineData(StudyDesign.Regression, AnalysisKind.PValue)]
    public void EachField_ChangesItsOwnValue(StudyDesign design, AnalysisKind analysis)
    {
        var inputs = (Examples.Regression with { Design = design, Analysis = analysis, Claim = StudyClaim.GainOrLoss }).ToInputs();
        var fields = GetFields(inputs).Where(field => field.IsEnabled).ToList();

        Assert.Equal(fields.Count, fields.Select(field => field.Id).Distinct().Count());
        Assert.All(fields, field =>
        {
            var changed = Change(field, inputs);
            Assert.NotEqual(inputs, changed);

            // The field shows its new value, and the others that are still there show what they did.
            var after = GetFields(changed).ToDictionary(other => other.Id, GetValue);
            Assert.NotEqual(GetValue(field), after[field.Id]);
            Assert.All(fields.Where(other => other != field && after.ContainsKey(other.Id)),
                other => Assert.Equal(GetValue(other), after[other.Id]));
        });
    }

    [Fact]
    public void LateChange_DoesNothingToAnotherKind()
    {
        var gain = GetFields(Examples.Plan.ToInputs()).OfType<NumberField>().First();
        var regression = Examples.Regression.ToInputs();

        Assert.Same(regression, gain.Change(regression, 9));

        // The ways to get a gain from means have the same form, so a change still has its place there.
        var paired = (Examples.Plan with { Design = StudyDesign.Paired }).ToInputs();
        Assert.Equal((Examples.Plan with { Design = StudyDesign.Paired, Gain = 9 }).ToInputs(), gain.Change(paired, 9));
    }

    private static StudyInputs Change(FormField field, StudyInputs inputs) => field switch
    {
        NumberField number => number.Change(inputs, 3.5),
        ListField list => list.Change(inputs, "12"),
        SwitchField box => box.Change(inputs, !box.IsOn),
        ChoiceField choice => choice.Change(inputs, 1 - choice.Selected),
        _ => throw new NotSupportedException(),
    };

    private static object GetValue(FormField field) => field switch
    {
        NumberField number => number.Value,
        ListField list => list.Text,
        SwitchField box => box.IsOn,
        ChoiceField choice => choice.Selected,
        _ => throw new NotSupportedException(),
    };

    private static IEnumerable<FormField> GetFields(StudyInputs inputs) => inputs.Kind.GetForm(inputs)
        .SelectMany(section => section.Items)
        .SelectMany(item => item switch
        {
            FormRow row => row.Fields,
            FormField field => [field],
            _ => Enumerable.Empty<FormField>(),
        });

    private static IEnumerable<string> Describe(StudyExample example)
    {
        var inputs = example.ToInputs();
        return inputs.Kind.GetForm(inputs).SelectMany(section => section.Items.Select(item => item switch
        {
            FormNote note => $"({note.Text})",
            FormRow row => $"[{string.Join(" | ", row.Fields.Select(field => field.Label))}]",
            FormField field => field.Label,
            _ => throw new NotSupportedException(),
        }).Prepend("# " + section.Title));
    }
}
