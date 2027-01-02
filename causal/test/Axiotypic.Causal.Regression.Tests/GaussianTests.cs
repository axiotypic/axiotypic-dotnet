// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

public sealed class GaussianTests
{
    // Set before either fit. See the cell means and the independent R calculation in ReferenceValues.
    private const double Tolerance = 1e-10;

    [Fact]
    public void StandardizedScoresAndPairedUncertaintyMatchTheCellMeansAndLeastSquaresInR()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("tutoring");
        var s = builder.AddObservedVariable("prior");
        var y = builder.AddObservedVariable("score");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame students = [
            Series.Create([0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1], name: "prior"),
            Series.Create([0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 1, 1], name: "tutoring"),
            Series.Create([38d, 42, 46, 54, 48, 52, 49, 51, 67, 73, 64, 68], name: "score")
        ];
        var terms = Formula.Continuous<int>("tutoring", Center.Mean, Scale.By(2)) * Formula.Continuous<int>("prior");
        var recipe = Formula.Gaussian("score").On(Formula.Intercept + terms);
        var plan = question.AdjustFor(s).BindOutcome(recipe, students).RequirePlan();
        students.Clear();
        var comparison = plan.Compare(treated: 1, control: 0);
        var result = comparison.FitGaussian();
        var fit = Assert.IsType<GaussianFit>(result.Fit.Value);
        Assert.Same(plan.Specification, fit.Specification);
        Assert.Same(comparison, result.Comparison);
        Assert.Equal(8, fit.DegreesOfFreedom);
        Assert.Equal(76, fit.ResidualSumOfSquares, Tolerance);

        var rows = result.Summary;
        Assert.Equal([EffectMeasure.ControlMean, EffectMeasure.TreatedMean, EffectMeasure.MeanDifference],
            rows.Select(row => row.Measure));
        Assert.All(rows, row =>
        {
            Assert.Equal("tutoring = 1", row.Treated);
            Assert.Equal("tutoring = 0", row.Control);
            Assert.Equal("All 12 training rows, equally weighted", row.Target);
        });
        var predicted = comparison.Predict(fit.Coefficients);
        for (int i = 0; i < rows.Count; i++)
        {
            Assert.Equal(predicted[i].Value, rows[i].Value, Tolerance);
        }

        // Eight students have lower prior attainment and four have higher prior attainment.
        Assert.Equal((2 * 40 + 70) / 3d, rows[0].Value, Tolerance);
        Assert.Equal((2 * 50 + 66) / 3d, rows[1].Value, Tolerance);
        Assert.Equal((2 * 10 - 4) / 3d, rows[2].Value, Tolerance);
        Assert.Equal(Math.Sqrt(209d / 54), result.StandardError!.Value, Tolerance);
        Assert.Equal(EffectInterval.None, rows[0].Interval);
        Assert.Equal(EffectInterval.None, rows[1].Interval);
        Assert.Equal(EffectInterval.Confidence, rows[2].Interval);
        Assert.Equal(0.95, rows[2].Uncertainty!.Level);
        // R's lm, vcov and qt, with the original treatment coding.
        Assert.Equal(50.00000000000002, rows[0].Value, Tolerance);
        Assert.Equal(55.333333333333336, rows[1].Value, Tolerance);
        Assert.Equal(5.333333333333314, rows[2].Value, Tolerance);
        Assert.Equal(1.9673256899584162, result.StandardError.Value, Tolerance);
        Assert.Equal(0.7966721569958164, rows[2].Lower!.Value, Tolerance);
        Assert.Equal(9.86999450967081, rows[2].Upper!.Value, Tolerance);

        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxRows = 1 }).Blocks));
        Assert.Equal(["Control mean", "50", "", "", ""], table.Rows[0].Select(Text));
        Assert.Equal(["Treated mean", "55.3333", "", "", ""], table.Rows[1].Select(Text));
        Assert.Equal(["Mean difference", "5.33333", "1.96733", "0.796672", "9.86999"], table.Rows[2].Select(Text));
        Assert.Equal(
            [
                "Control sets tutoring = 0. Treatment sets tutoring = 1.",
                "All 12 training rows, equally weighted. The difference is treated minus control.",
                "Lower and Upper give the 95% confidence interval for the difference.",
            ],
            table.Notes.Select(Text));

        var reverse = plan.Compare(treated: 0, control: 1).FitGaussian();
        Assert.Equal(rows[1].Value, reverse.Summary[0].Value, Tolerance);
        Assert.Equal(rows[0].Value, reverse.Summary[1].Value, Tolerance);
        Assert.Equal(-rows[2].Value, reverse.Summary[2].Value, Tolerance);
        Assert.Equal(result.StandardError.Value, reverse.StandardError!.Value, Tolerance);
        Assert.Equal(-rows[2].Upper!.Value, reverse.Summary[2].Lower!.Value, Tolerance);
        Assert.Equal(-rows[2].Lower!.Value, reverse.Summary[2].Upper!.Value, Tolerance);
    }

    [Fact]
    public void SharedBaselineCoefficientsCancelFromThePairedStandardError()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame frame = [
            Series.Create([0, 0, 0, 1, 0, 1, 1, 1], name: "t"),
            Series.Create([0, 0, 0, 0, 1, 1, 1, 1], name: "s"),
            Series.Create([-1d, 0, 1, 5, 10, 14, 15, 16], name: "y")
        ];
        var terms = Formula.Intercept + Formula.Continuous<int>("t") + Formula.Continuous<int>("s");
        var recipe = Formula.Gaussian("y").On(terms);
        var result = question.BindOutcome(recipe, frame).RequirePlan().Compare(1, 0).FitGaussian();

        // The residual variance is 4/5. Centering treatment within the two groups gives a sum of squares
        // of 2 * (3/4), so only the treatment slope contributes (4/5) / (3/2) to the variance.
        Assert.Equal(5, result.Summary[2].Value, Tolerance);
        Assert.Equal(Math.Sqrt(8d / 15), result.StandardError!.Value, Tolerance);
    }

    [Fact]
    public void RankDeficiencyPreservesTheCheckAndTheFitterDiagnostic()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame frame = [
            Series.Create([0, 1, 0, 1], name: "t"),
            Series.Create([1, 1, 1, 1], name: "s"),
            Series.Create([-2d, -3, 7, 8], name: "y")
        ];
        var terms = Formula.Intercept + Formula.Continuous<int>("t") + Formula.Continuous<int>("s");
        var recipe = Formula.Gaussian("y").On(terms);
        var comparison = question.BindOutcome(recipe, frame).RequirePlan().Compare(1, 0);
        var result = comparison.FitGaussian();
        var diagnostic = Assert.IsType<RankDeficient>(result.Fit.Value);
        Assert.Equal(GeneralizedLinearModel.FitGaussian(comparison.Plan.Specification).Value, diagnostic);
        Assert.Same(comparison, result.Comparison);
        Assert.True(result.Comparison.Plan.Report.Passed);
        Assert.Empty(result.Summary);
        Assert.Null(result.StandardError);
        Assert.Contains("the column 's'", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(result.Fit.ToString(), result.ToString());
    }

    [Fact]
    public void AFullRankFitWithoutResidualDegreesOfFreedomHasOnlyPointEstimates()
    {
        var recipe = Formula.Gaussian<int>("y").On(Formula.Intercept + Formula.Continuous<int>("t"));
        var result = Compare(recipe).FitGaussian();
        Assert.False(result.Fit.GetFitOrThrow().HasResidualVariance);
        Assert.Equal(-1, result.Summary[2].Value, Tolerance);
        Assert.All(result.Summary, row => Assert.Equal(EffectInterval.None, row.Interval));
        Assert.Null(result.StandardError);

        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal(["Measure", "Estimate"], table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(["Mean difference", "-1"], table.Rows[2].Select(Text));
        Assert.Contains("No residual degrees of freedom", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnrepresentableConfidenceIntervalReportsOverflow()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame data = [
            Series.Create([0, 0, 1, 1], name: "t"),
            Series.Create([-5e307, 5e307, -5e307, 5e307], name: "y")
        ];
        var recipe = Formula.Gaussian("y").On(Formula.Intercept + Formula.Continuous<int>("t"));
        var comparison = question.BindOutcome(recipe, data).RequirePlan().Compare(1, 0);
        // The difference is zero, but the 95% t interval extends 4.30 times sqrt(2) times 5e307 in each direction.
        Assert.Throws<OverflowException>(() => comparison.FitGaussian());
    }

    [Fact]
    public void EachFitterRequiresItsOwnResponse()
    {
        var terms = Formula.Intercept + Formula.Continuous<int>("t");
        var binary = Compare(Formula.Bernoulli("y").On(terms));
        var gaussian = Compare(Formula.Gaussian<int>("y").On(terms));
        Assert.Null(binary.MeanDifferenceContrast);
        Assert.Throws<ArgumentException>(() => binary.FitGaussian());
        Assert.Throws<ArgumentException>(() => gaussian.FitGlm());
    }

    private static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));

    private static OutcomeComparison Compare(RegressionFormula recipe)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame data = [Series.Create([0, 1], name: "t"), Series.Create([1, 0], name: "y")];
        return question.BindOutcome(recipe, data).RequirePlan().Compare(1, 0);
    }
}
