// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;
using StudyDesigner.Core.Kinds;
using StudyDesigner.Core.Pages;
using StudyDesigner.Core.Simulation;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace StudyDesigner.Core.Charts;

public class StudyChartTests
{
    private static readonly TextStyle s_text = Figure.DefaultTextStyle(12);

    [Fact]
    public void Plan_HasFourCharts_AndThreeIfTheGainIsCertain()
    {
        Assert.Equal(["estimates", "sizes", "found", "differences"], GetCharts(Examples.Plan).Select(chart => chart.Key));
        Assert.Equal(["estimates", "sizes", "differences"],
            GetCharts(Examples.Plan with { GainIsUncertain = false }).Select(chart => chart.Key));
        Assert.Equal(["estimates", "sizes", "found", "differences", "precision"],
            GetCharts(Examples.Plan with { Claim = StudyClaim.GainOrLoss }).Select(chart => chart.Key));
    }

    [Fact]
    public void Precision_SaysHowManyPeopleANarrowIntervalNeeds()
    {
        var chart = GetCharts(Examples.Plan with { Claim = StudyClaim.GainOrLoss, Level = 0.05 })[^1];

        Assert.Equal("With 64 per group, 52.0% of studies give a 95% interval that is at most 7 points wide. 71 per group is enough " +
            "for 80%. The true gain does not matter.", chart.Subtitle);
        Assert.Contains("Planned: 64; Target 80%; 52.0%; 71 per group", chart.Description, StringComparison.Ordinal);
    }

    // The ceiling is 84.1%, so its line is close to that of the target.
    [Theory]
    [InlineData(80, LabelPlace.BelowRight, LabelPlace.AboveRight)]
    [InlineData(85, LabelPlace.AboveRight, LabelPlace.BelowRight)]
    [InlineData(50, LabelPlace.AboveRight, LabelPlace.AboveRight)]
    internal void CloseLines_HaveTheirLabelsOnDifferentSides(double target, LabelPlace ofTarget, LabelPlace ofCeiling)
    {
        var labels = GetCharts(Examples.Plan with { GainThatMatters = 2, TargetPercent = target })[1].Labels;

        Assert.Equal(ofTarget, Assert.Single(labels, label => label.Text.StartsWith("Target", StringComparison.Ordinal)).Places[0]);
        Assert.Equal(ofCeiling, Assert.Single(labels, label => label.Text.StartsWith("Highest", StringComparison.Ordinal)).Places[0]);
    }

    [Fact]
    public void GainThatMatters_IsInTheCharts()
    {
        var charts = GetCharts(Examples.Plan with { GainThatMatters = 2 });

        Assert.EndsWith("it takes 189. Only gains of at least 2 points count.", charts[1].Subtitle, StringComparison.Ordinal);
        Assert.EndsWith("A gain below 2 points does not count, even if the study finds it.", charts[2].Subtitle, StringComparison.Ordinal);
        Assert.Contains("15.9% below 2", charts[2].Description, StringComparison.Ordinal);
        Assert.Equal(["Found", "Missed or too small"], charts[2].Legend.Select(entry => entry.Label));
    }

    [Fact]
    public void Description_SaysWhatTheLabelsSay()
    {
        var chart = GetCharts(Examples.Plan).Single(chart => chart.Key == "sizes");

        Assert.Contains("it takes 148.", chart.Description, StringComparison.Ordinal);
        Assert.Contains("Planned: 64; Target 80%; 80.1%; 66.7%; 148 per group; Highest possible 95.2%", chart.Description,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TwoSidedChart_CountsLossesInTheSharesThatItNames()
    {
        var chart = GetCharts(Examples.Plan with { Claim = StudyClaim.GainOrLoss, Level = 0.05, Size = 8 })[0];

        Assert.Contains("one below \u221210.7 as a loss. If the gain is 5, 15.2% of studies find a gain and 0.2% a loss. If there is " +
            "none, 5.0% find one or the other.", chart.Subtitle, StringComparison.Ordinal);
        Assert.Contains("; 15.2%.", chart.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StudyDesign.OneGroup, 3, "With 3 people, an estimate above 24.8 points counts as a gain. That happens in 7.9% of studies")]
    [InlineData(StudyDesign.TwoGroups, 3, "With 3 per group, an estimate above 22.7 points counts as a gain. That happens in 7.0% of studies")]
    [InlineData(StudyDesign.TwoGroups, 64, "With 64 per group, an estimate above 3.5 points counts as a gain. That happens in 80.1% of studies")]
    [InlineData(StudyDesign.Regression, 6, "With 6 people, an estimate above 34.3 points counts as a gain. That happens in 4.5% of studies")]
    [InlineData(StudyDesign.Regression, 12, "With 12 people, an estimate above 6.95 points counts as a gain. That happens in 9.7% of studies")]
    public void ShadedEstimates_AreThePower(StudyDesign design, int size, string subtitle)
    {
        // The shares come from SciPy 1.18.1. The limit in points of a small study depends on the spread that the study finds, so a
        // normal curve around the gain has far less above the planned limit: 0.03% and not 7.9% for the first study.
        var inputs = (design == StudyDesign.Regression ? Examples.Regression : Examples.Plan) with { Design = design, Size = size };
        var plan = inputs.ToPlan();
        var (limit, curve) = (plan.CriticalEstimate, new EstimateCurve(plan, inputs.Gain));
        var shaded = Grid.Between(limit, curve.Last, 2001).Select(curve.GetHeight).ToArray();
        var area = (shaded.Sum() - ((shaded[0] + shaded[^1]) / 2)) * (curve.Last - limit) / 2000 / plan.Planned.StandardError;

        Assert.StartsWith(subtitle, inputs.ToPage().Charts[0].Subtitle, StringComparison.Ordinal);
        Assert.Equal(plan.Planned.Power, curve.GetShareAbove(limit), 1e-9);
        Assert.Equal(inputs.Level, new EstimateCurve(plan, 0).GetShareAbove(limit), 1e-9);

        // The curve leaves out its thin ends.
        Assert.InRange(area, plan.Planned.Power - 0.005, plan.Planned.Power);
        Assert.All([curve.First, curve.Last], end => Assert.Equal(0.001, curve.GetHeight(end) / curve.Highest, 1e-5));
        Assert.Equal(curve.Highest, Grid.Between(curve.First, curve.Last, 2001).Max(curve.GetHeight), 1e-4);
    }

    [Fact]
    public void AnyCompleteInputs_HaveChartsThatCanBeDrawn()
    {
        // Values at the ends of what the inputs accept, and combinations that no person would choose. A chart that divides by
        // zero, runs out of range or has no room for its axis throws.
        var random = new Random(20261231);
        double[] amounts = [0.001, 0.3, 5, 40, 100_000], small = [1e-9, 0.00002];
        double[] sizes = [2, 3, 64, 5000, TTestInputs.LargestSize];
        var drawn = 0;
        for (var i = 0; i < 40; i++)
        {
            var inputs = new StudyExample
            {
                Regression = new("Dose", "Score", [.. Enumerable.Range(0, random.Next(3)).Select(id => "V" + id)], Pick([0.1, 1, 3])),
                Design = Pick(Enum.GetValues<StudyDesign>()),
                Claim = Pick(Enum.GetValues<StudyClaim>()),
                Gain = Pick(amounts),
                StandardDeviation = Pick(amounts),
                GainIsUncertain = random.Next(4) > 0,
                GainStandardDeviation = Pick(amounts),
                Level = Pick([1e-6, 0.025, 0.05, 0.49]),
                Size = Pick(sizes),
                TargetPercent = Pick([50, 80, 99.9]),
                GainThatMatters = Pick([0, 0, 0.3, 5, 100_000]),
                NarrowWidth = Pick(amounts),
            };
            var smallest = inputs.Design == StudyDesign.Regression ? inputs.Regression.Adjusted.Length + 4 : 2;
            inputs = inputs with { Size = double.Max(inputs.Size, smallest) };
            if (inputs.Design == StudyDesign.Regression && i % 2 == 0)
            {
                inputs = inputs with { Gain = small[i / 2 % 2], GainStandardDeviation = small[i / 4 % 2] };
            }

            Assert.Empty(inputs.ToInputs().GetProblems());
            foreach (var chart in GetCharts(inputs))
            {
                Assert.DoesNotContain("NaN", chart.Description, StringComparison.Ordinal);
                Draw(chart, i % 2 == 0 ? new(480, 250) : new(300, 250));
                drawn++;
            }
        }

        Assert.True(drawn >= 120);

        T Pick<T>(IReadOnlyList<T> values) => values[random.Next(values.Count)];
    }

    [Fact]
    public void SimulationCharts_CanBeDrawn_BeforeDuringAndAfter()
    {
        var state = new SimulationState(Examples.Simulation.ToMeans());
        SimulationState[] states =
        [
            state,
            state with { Running = 50 },
            state with { Running = 90, Finished = [Results.Create(50, 0.6), Results.Create(70, 0.8)] },
            state with { Finished = [Results.Create(50, 0), Results.Create(70, 0.5), Results.Create(90, 1)] },
            new((Examples.Simulation with { GainIsUncertain = false, Sizes = "20" }).ToMeans()) { Finished = [Results.Create(20, 0.3)] },
            new((Examples.Simulation with { Gain = 100_000, PriorStandardDeviation = 0.001 }).ToMeans()) { Running = 50 },
        ];
        foreach (var chart in states.SelectMany(state => SimulationPage.Create(state).Charts))
        {
            Draw(chart, new(480, 250));
        }
    }

    [Fact]
    public void Draw_KeepsTheColorsOfTheTheme()
    {
        var chart = GetCharts(Examples.Plan)[1];

        Assert.Contains("#005fb8", ToSvg(ChartPalette.Light), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#338ced", ToSvg(ChartPalette.Dark), StringComparison.OrdinalIgnoreCase);

        string ToSvg(ChartPalette palette)
        {
            using var stream = new MemoryStream();
            SvgWriter.Write(chart.Draw(new(480, 250), palette, s_text, TestContext.Current.CancellationToken), stream);
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    private static void Draw(StudyChart chart, SizeD size)
    {
        var picture = chart.Draw(size, ChartPalette.Light, s_text, TestContext.Current.CancellationToken);
        Assert.Equal(size, picture.Size);
    }

    private static ImmutableArray<StudyChart> GetCharts(StudyExample inputs) => inputs.ToPage().Charts;
}
