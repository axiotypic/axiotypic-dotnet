// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

public sealed class GlmTests
{
    [Fact]
    public void SeparationReturnsTheOriginalDiagnosticAndKeepsTheComparison()
    {
        var comparison = Compare([0, 0, 1, 1], [0, 0, 1, 1]);
        var report = comparison.Plan.Report;
        var result = comparison.FitGlm();

        var separated = Assert.IsType<Separated>(result.Fit.Value);
        Assert.Equal(GeneralizedLinearModel.FitBinomial(comparison.Plan.Specification).Value, separated);
        Assert.Same(comparison, result.Comparison);
        Assert.Same(report, result.Comparison.Plan.Report);
        Assert.True(report.Passed);
        Assert.NotNull(report.Formula);
        Assert.Empty(result.Summary);
        Assert.Null(result.StandardError);
        Assert.Contains("no finite maximum", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(result.Fit.ToString(), result.ToString());

        var warning = RichContent.Create(new CalloutBlock(CalloutKind.Warning, "The classes separate."));
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<FitResult<BinomialFit>>((_, _) => warning),
        };
        Assert.Same(warning, result.ToContent(options));
    }

    [Fact]
    public void RankDeficiencyDoesNotFallBackToADifferentModel()
    {
        var comparison = Compare([0, 0, 1, 1], [0, 1, 1, 0], [1, 1, 1, 1]);
        var result = comparison.FitGlm();

        Assert.IsType<RankDeficient>(result.Fit.Value);
        Assert.Empty(result.Summary);
        Assert.Null(result.StandardError);
    }

    [Fact]
    public void TheWriterEscapesTheTreatmentNameOnce()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("x|y\n\u202Ez");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame data = [Series.Create([0, 0, 1, 1], name: "t"), Series.Create([0, 1, 1, 0], name: "y")];
        var formula = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t"));
        var result = question.BindOutcome(formula, data, VariableMap.Create().Map(t, "t")).RequirePlan().Compare(1, 0).FitGlm();

        Assert.Contains(@"x|y\n\u202Ez = 0", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"x\|y\\n\\u202Ez = 1", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"x|y\n\u202Ez = 1", HtmlContentWriter.Render(result), StringComparison.Ordinal);
    }

    [Fact]
    public void TheGradientUsesTheTrainingScaleAndTheProportionOfRowsInEachStratum()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame data = [
            Series.Create([2, 2, 2, 2, 5, 5, 5, 5, 2, 2, 5, 5], name: "t"),
            Series.Create([0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1], name: "s"),
            Series.Create([1, 0, 0, 0, 1, 1, 0, 0, 1, 0, 1, 0], name: "y")
        ];
        var treatment = Formula.Continuous<int>("t", Center.Mean, Scale.By(2));
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + treatment * Formula.Continuous<int>("s"));
        var result = question.BindOutcome(recipe, data).RequirePlan().Compare(5, 2).FitGlm();

        // In the first stratum the rates are 1/4 and 1/2, in the second both are 1/2.
        // Weight the independent cell variances by squared target shares (2/3 and 1/3).
        double variance = (4 * (0.25 * 0.75 / 4 + 0.25 / 4) + 2 * 0.25 / 2) / 9;
        Assert.Equal(1.0 / 3, result.Summary[0].Value, 1e-12);
        Assert.Equal(0.5, result.Summary[1].Value, 1e-12);
        Assert.Equal(1.0 / 6, result.Summary[2].Value, 1e-12);
        Assert.Equal(Math.Sqrt(variance), result.StandardError!.Value, 1e-12);
    }

    [Fact]
    public void TheGradientRetainsTheChangeBetweenAdjacentTreatmentValues()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        double next = Math.BitIncrement(1);
        DataFrame data = [
            Series.Create([1d, 1, 1, 1, next, next, next, next], name: "t"),
            Series.Create([1, 1, 1, 0, 1, 1, 1, 0], name: "y")
        ];
        var recipe = Formula.Bernoulli("y").On(Formula.Continuous<double>("t"));
        var plan = question.BindOutcome(recipe, data).RequirePlan();

        // Without an intercept, beta is log(3) and its information is 8 * 3/16 to rounding.
        // For h = next - 1 the difference is h * beta * p(1 - p) to first order.
        // Differentiate in beta at p = 3/4. The omitted terms are of order h squared.
        double gradient = (next - 1) * (3d / 16) * (1 - Math.Log(3) / 2);
        double expected = gradient / Math.Sqrt(1.5);
        Assert.Equal(expected, plan.Compare(next, 1d).FitGlm().StandardError!.Value, 1e-27);
        Assert.Equal(expected, plan.Compare(1d, next).FitGlm().StandardError!.Value, 1e-27);
    }

    [Theory]
    [InlineData(1d)]
    [InlineData(1e307)]
    [InlineData(1e308)]
    [InlineData(double.MaxValue)]
    public void TheIntervalDoesNotDependOnTheUnitsOfTheTreatment(double high)
    {
        // In one group 1 of 4 students pass, and in the other 3 of 4 do. The groups are independent, so the variance of the
        // difference is the sum of the two binomial variances. 1.959963984540054 is the normal quantile at 0.975.
        double standardError = Math.Sqrt(0.25 * 0.75 / 4 + 0.75 * 0.25 / 4);
        double radius = 1.959963984540054 * standardError;
        Check([0, 0, 0, 1, 0, 1, 1, 1], 0.25, 0.75);
        // Half of each group pass, so the gradient of the treatment coefficient is as large as it can be.
        standardError = Math.Sqrt(0.25 / 4 + 0.25 / 4);
        radius = 1.959963984540054 * standardError;
        Check([0, 1, 0, 1, 0, 1, 0, 1], 0.5, 0.5);
        // The two groups have different variances, so the gradient of the intercept is not zero.
        standardError = Math.Sqrt(0.25 * 0.75 / 4 + 0.25 / 4);
        radius = 1.959963984540054 * standardError;
        Check([0, 0, 0, 1, 0, 0, 1, 1], 0.25, 0.5);

        void Check(int[] outcome, double low, double raised)
        {
            var plan = Plan([0, 0, 0, 0, high, high, high, high], outcome);
            Row(plan.Compare(high, 0d).FitGlm(), low, raised);
            Row(plan.Compare(0d, high).FitGlm(), raised, low);
        }

        void Row(GlmResult result, double control, double treated)
        {
            Assert.Equal(control, result.Summary[0].Value, 1e-9);
            Assert.Equal(treated, result.Summary[1].Value, 1e-9);
            Assert.Equal(treated - control, result.Summary[2].Value, 1e-9);
            Assert.Equal(standardError, result.StandardError!.Value, 1e-9);
            Assert.Equal(treated - control - radius, result.Summary[2].Lower!.Value, 1e-9);
            Assert.Equal(treated - control + radius, result.Summary[2].Upper!.Value, 1e-9);
        }
    }

    [Fact]
    public void OppositeExtremeTreatmentsKeepTheSignOfEachPrediction()
    {
        // The distance between the two levels overflows. The rates are 1/4 and 1/2, as in one case above.
        var plan = Plan([-double.MaxValue, -double.MaxValue, -double.MaxValue, -double.MaxValue,
            double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue], [0, 0, 0, 1, 0, 0, 1, 1]);
        double expected = Math.Sqrt(0.25 * 0.75 / 4 + 0.25 / 4);
        foreach (var comparison in new[] { plan.Compare(double.MaxValue, -double.MaxValue), plan.Compare(-double.MaxValue, double.MaxValue) })
        {
            var result = comparison.FitGlm();
            Assert.Equal(0.25, Math.Abs(result.Summary[2].Value), 1e-9);
            Assert.Equal(expected, result.StandardError!.Value, 1e-9);
        }
    }

    [Fact]
    public void AnOverflowingGradientKeepsTheRowsThatAddLittle()
    {
        // In the first stratum 4 of 8 pass in each group, so its rows alone make the sum overflow. In the second, 1 of 40 pass
        // in each group, so each of its rows adds about a tenth as much. The strata have 16 and 80 of the 96 rows.
        double[] treatment = [.. Enumerable.Range(0, 96).Select(row => row % 2 == 0 ? 0 : 1e308)];
        int[] stratum = [.. Enumerable.Range(0, 96).Select(row => row < 16 ? 0 : 1)];
        int[] outcome = [.. Enumerable.Range(0, 96).Select(row => row < 8 || row is 16 or 17 ? 1 : 0)];
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame data = [Series.Create(treatment, name: "t"), Series.Create(stratum, name: "s"), Series.Create(outcome, name: "y")];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<double>("t") * Formula.Continuous<int>("s"));
        var result = question.BindOutcome(recipe, data).RequirePlan().Compare(1e308, 0d).FitGlm();

        // The model fits each of the four rates. Weight the binomial variances by the squared shares of the strata.
        double variance = (16 * 16 * (2 * 0.25 / 8) + 80 * 80 * (2 * (1d / 40) * (39d / 40) / 40)) / (96 * 96);
        Assert.Equal(0, result.Summary[2].Value, 1e-9);
        Assert.Equal(Math.Sqrt(variance), result.StandardError!.Value, 1e-9);
    }

    [Fact]
    public void ThePairedGradientIncludesCovarianceBetweenPredictions()
    {
        // Half the students in every cell pass. The baseline groups have 2 and 8 treated students out of 10.
        // After removing the two group means, the treatment sum of squares is 2 * 8 * 2 / 10.
        // Only the treatment derivative survives subtraction, giving variance 0.25 / 3.2.
        var comparison = Compare(
            [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1],
            [0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1],
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]);
        var result = comparison.FitGlm();

        Assert.Equal(0, result.Summary[2].Value, 1e-12);
        Assert.Equal(Math.Sqrt(0.25 / 3.2), result.StandardError!.Value, 1e-12);
    }

    private static OutcomePlan Plan(double[] treatment, int[] outcome)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        DataFrame data = [Series.Create(treatment, name: "t"), Series.Create(outcome, name: "y")];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<double>("t"));
        builder.AddArrow(t, y);
        return builder.Build().TotalEffect(t, y).BindOutcome(recipe, data).RequirePlan();
    }

    private static OutcomeComparison Compare(int[] treatment, int[] outcome, int[]? baseline = null)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        DataFrame data = [Series.Create(treatment, name: "t"), Series.Create(outcome, name: "y")];
        var terms = Formula.Intercept + Formula.Continuous<int>("t");
        if (baseline is not null)
        {
            var s = builder.AddObservedVariable("s");
            builder.AddArrow(s, t);
            builder.AddArrow(s, y);
            data.Add(Series.Create(baseline, name: "s"));
            terms += Formula.Continuous<int>("s");
        }

        var question = builder.Build().TotalEffect(t, y);
        var recipe = Formula.Bernoulli("y").On(terms);
        return question.BindOutcome(recipe, data).RequirePlan().Compare(1, 0);
    }
}
