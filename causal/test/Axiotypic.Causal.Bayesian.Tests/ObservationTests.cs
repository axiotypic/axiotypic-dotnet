// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Bayesian;

public sealed class ObservationTests
{
    [Fact]
    public void AnExtraPredictorLeavesTheObservationUnverifiedAndTheGraphCheckIntact()
    {
        var comparison = Compare();
        var report = comparison.Plan.Report;
        var prior = new Normal(0, 2);
        var extra = new Model().Parameter("extra", prior);

        // A foreign parameter and even a fixed deviation both lie outside the checked formula.
        foreach (var predictor in new[] { extra, Expr.Constant([1d, 0, 0, 1, 0, 1]) })
        {
            var result = comparison.SampleLogistic(prior, new NutsOptions(8128), additionalPredictor: predictor,
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(ModelResult.Unverified, result.Report.Result);
            Assert.False(result.Report.Passed);
            Assert.Null(result.Report.Formula);
            Assert.Same(report.Specification, result.Report.Specification);
            Assert.Equal(report.Diagnostics, result.Report.Diagnostics.SkipLast(1));
            var diagnostic = Assert.Single(result.Report.Diagnostics, d => d.Code == ModelCode.UnverifiedInput);
            Assert.Equal(ModelSeverity.Unverified, diagnostic.Severity);
            Assert.Equal("additionalPredictor", diagnostic.SourceName);
            Assert.Null(result.Posterior);
            Assert.Null(result.SamplerDiagnostics);
            Assert.Empty(result.Summary);
            Assert.Same(comparison, result.Comparison);
            Assert.Same(report, result.Comparison.Plan.Report);
            Assert.True(report.Passed);
            Assert.NotNull(report.Formula);
            Assert.Contains(diagnostic.Message, result.ToString(), StringComparison.Ordinal);
            Assert.Equal(result.Report.ToString(), result.ToString());
            Assert.DoesNotContain("CheckSampling", result.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CancellationBeforeSamplingStopsTheFit()
    {
        var comparison = Compare();
        var token = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(() =>
            comparison.SampleLogistic(new Normal(0, 2), new NutsOptions(8128), cancellationToken: token));
        Assert.Equal(token, error.CancellationToken);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ReversedTreatmentAndUnequalStrataUseTheOriginalDesignAtEveryDraw()
    {
        var comparison = Compare();
        var options = new NutsOptions(8128) { Chains = 1, Warmup = 20, Draws = 8 };
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");
        var result = comparison.SampleLogistic(new Normal(0, 2), options, cancellationToken: TestContext.Current.CancellationToken);
        var posterior = Assert.IsType<Posterior>(result.Posterior);
        var schema = comparison.Plan.Specification.Design.Schema;
        for (int i = 0; i < options.Draws; i++)
        {
            var draw = posterior.GetDraw(0, i);
            var beta = schema.BindCoefficients([draw["beta", 0], draw["beta", 1], draw["beta", 2], draw["beta", 3]]);
            var rows = comparison.Predict(beta);
            Assert.Equal(rows[0].Value, draw["control"], 1e-12);
            Assert.Equal(rows[1].Value, draw["treated"], 1e-12);
            Assert.Equal(rows[2].Value, draw["difference"], 1e-12);
        }

        Assert.Equal("treatment = 2", result.Summary[2].Treated);
        Assert.Equal("treatment = 5", result.Summary[2].Control);
        Assert.Equal(comparison.TreatedLabel, result.Summary[2].Treated);
        Assert.Equal(comparison.ControlLabel, result.Summary[2].Control);
        Assert.Equal(comparison.Plan.Target, result.Summary[2].Target);

        var content = result.ToContent(new ContentOptions { MaxDigits = null });
        var table = Assert.IsType<TableBlock>(content.Blocks[0]);
        Assert.Equal(["Measure", "Estimate", "Lower", "Upper"], table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(["Control probability", "Treated probability", "Probability difference"], table.Rows.Select(row => Text(row[0])));
        for (int i = 0; i < result.Summary.Count; i++)
        {
            var row = result.Summary[i];
            Assert.Equal([Number(row.Value), Number(row.Lower), Number(row.Upper)], table.Rows[i].Skip(1).Select(Text));
        }

        Assert.Equal(
            [
                "Control sets treatment = 5. Treatment sets treatment = 2.",
                "All 6 training rows, equally weighted. The difference is treated minus control.",
                "Lower and Upper give the central 95% credible interval for the difference.",
            ],
            table.Notes.Select(Text));
        var caution = Assert.IsType<CalloutBlock>(content.Blocks[1]);
        Assert.Equal(CalloutKind.Note, caution.Kind);
        Assert.Contains("says nothing about sampler convergence", Text(caution.Text), StringComparison.Ordinal);
        Assert.Contains("Posterior.CheckSampling()", Text(caution.Text), StringComparison.Ordinal);

        static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));
        static string Number(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    [Fact]
    public void AScoreCannotBeSampledAsABinaryObservation()
    {
        var comparison = Compare(gaussian: true);
        Assert.Throws<ArgumentException>("comparison", () => comparison.SampleLogistic(new Normal(0, 2),
            new NutsOptions(8128), cancellationToken: TestContext.Current.CancellationToken));
    }

    private static OutcomeComparison Compare(bool gaussian = false)
    {
        var builder = new DagBuilder();
        var t = builder.Observed("treatment");
        var s = builder.Observed("s");
        var y = builder.Observed("y");
        var question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y);
        DataFrame frame = [
            Series.Create([5, 2, 5, 2, 5, 2], name: "t"),
            Series.Create([0, 0, 0, 0, 1, 1], name: "s"),
            Series.Create([0, 1, 1, 0, 0, 1], name: "y")
        ];
        var treatment = Formula.Continuous<int>("t", Center.Mean, Scale.By(2));
        var terms = Formula.Intercept + treatment * Formula.Continuous<int>("s");
        var recipe = gaussian ? Formula.Gaussian<int>("y").On(terms) : Formula.Bernoulli("y").On(terms);
        var map = VariableMap.Create().Map(t, "t");
        return question.BindOutcome(recipe, frame, map).RequirePlan().Compare(treated: 2, control: 5);
    }
}
