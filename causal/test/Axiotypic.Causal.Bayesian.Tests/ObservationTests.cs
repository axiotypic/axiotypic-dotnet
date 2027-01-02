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
    public void AnUncheckedPredictorChangesOnlyItsOwnReport()
    {
        var comparison = Compare();
        var report = comparison.Plan.Report;
        var diagnostics = report.Diagnostics.ToArray();

        var unverified = report.WithUnverifiedInput("extra");

        Assert.Equal(ModelResult.Unverified, unverified.Result);
        Assert.Null(unverified.Formula);
        Assert.Same(report.Specification, unverified.Specification);
        Assert.Equal(diagnostics, unverified.Diagnostics.SkipLast(1));
        var diagnostic = unverified.Diagnostics[^1];
        Assert.Equal(ModelCode.UnverifiedInput, diagnostic.Code);
        Assert.Equal(ModelSeverity.Unverified, diagnostic.Severity);
        Assert.Equal("extra", diagnostic.SourceName);

        // The comparison still holds the original check, so a fit cannot seem to use the predictor.
        Assert.Same(report, comparison.Plan.Report);
        Assert.True(report.Passed);
        Assert.NotNull(report.Formula);
        Assert.Equal(diagnostics, report.Diagnostics);
    }

    [Fact]
    public void DrawsWithSamplingWarningsStillHaveAPosteriorAndAPassingReport()
    {
        // The sampling check always warns about fewer than 20 warm-up steps, whatever the draws are.
        var options = new NutsOptions(8128) { Chains = 2, Warmup = 10, Draws = 8 };
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");

        var result = Compare().SampleLogistic(new Normal(0, 2), options, TestContext.Current.CancellationToken);

        Assert.True(result.Report.Passed);
        Assert.Equal(16, result.Posterior["difference"].Draws().Length);
        Assert.Equal(3, result.Summary.Count);
        var check = result.Posterior.CheckSampling(null, TestContext.Current.CancellationToken);
        Assert.False(check.Passed);
        Assert.Contains(check.Findings, finding => finding.Diagnostic == SamplingDiagnostic.WarmupSteps);
    }

    [Fact]
    public void CancellationBeforeSamplingStopsTheFit()
    {
        var comparison = Compare();
        var prior = new Normal(0, 2);
        var options = new NutsOptions(8128);
        var token = new CancellationToken(canceled: true);

        Func<LogisticResult>[] calls = [
            () => comparison.SampleLogistic(prior, options, token),
            () => comparison.SampleLogistic(prior, options, cancellationToken: token),
            () => comparison.SampleLogistic(cancellationToken: token, options: options, prior: prior),
        ];
        foreach (var call in calls)
        {
            var error = Assert.Throws<OperationCanceledException>(call);
            Assert.Equal(token, error.CancellationToken);
        }
    }

    [Fact]
    public void OnlyNullArgumentsAndTheOutcomeAreCheckedBeforeACanceledToken()
    {
        var comparison = Compare();
        var prior = new Normal(0, 2);
        var options = new NutsOptions(8128);
        var invalid = options with { Draws = 0 };
        var misfit = new Normal(Expr.Constant([0d, 0]), 2); // The design has four columns.
        var live = TestContext.Current.CancellationToken;
        var canceled = new CancellationToken(canceled: true);

        Assert.Throws<ArgumentNullException>("prior", () => comparison.SampleLogistic(null!, options, canceled));
        Assert.Throws<ArgumentNullException>("options", () => comparison.SampleLogistic(prior, null!, canceled));

        // The same calls report the argument with a live token.
        Assert.Throws<ArgumentOutOfRangeException>(() => comparison.SampleLogistic(prior, invalid, live));
        Assert.Throws<OperationCanceledException>(() => comparison.SampleLogistic(prior, invalid, canceled));
        Assert.ThrowsAny<ArgumentException>(() => comparison.SampleLogistic(misfit, options, live));
        Assert.Throws<OperationCanceledException>(() => comparison.SampleLogistic(misfit, options, canceled));
    }

    [Fact]
    public void CancellationAfterSamplingSkipsLaterEstimatesAndAllowsARetry()
    {
        var comparison = Compare();
        var prior = new Normal(0, 2);
        var options = new NutsOptions(8128) { Chains = 1, Warmup = 20, Draws = 8 };
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");
        var token = TestContext.Current.CancellationToken;
        var original = comparison.SampleLogistic(prior, options, cancellationToken: CancellationToken.None);
        LogisticStep[] steps = [
            LogisticStep.Sampled,
            LogisticStep.SummarizingDifference,
            LogisticStep.SummarizedDifference,
            LogisticStep.ControlMean,
            LogisticStep.TreatedMean
        ];

        for (int i = 0; i < steps.Length; i++)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            List<LogisticStep> visited = [];
            void Observe(LogisticStep step)
            {
                visited.Add(step);
                if (step == steps[i])
                {
                    stop.Cancel();
                }
            }

            var error = Assert.Throws<OperationCanceledException>(() =>
                LogisticEstimation.SampleLogisticCore(comparison, prior, options, Observe, stop.Token));
            Assert.Equal(stop.Token, error.CancellationToken);
            // Cancellation at the start of the summary must prevent its completion.
            Assert.Equal(steps.Take(i + 1), visited);
        }

        var retry = comparison.SampleLogistic(prior, options, cancellationToken: token);
        var expected = original.Posterior;
        var actual = retry.Posterior;
        Assert.Equal(expected.Statistics(0).ToArray(), actual.Statistics(0).ToArray());
        Assert.Equal(expected.Quantities.Select(q => q.Name), actual.Quantities.Select(q => q.Name));
        for (int i = 0; i < expected.Quantities.Count; i++)
        {
            Assert.Equal(expected.Quantities[i].Draws(), actual.Quantities[i].Draws());
        }

        Assert.Equal([EffectMeasure.ControlProbability, EffectMeasure.TreatedProbability, EffectMeasure.ProbabilityDifference],
            retry.Summary.Select(row => row.Measure));
        for (int i = 0; i < retry.Summary.Count; i++)
        {
            Assert.Equivalent(original.Summary[i], retry.Summary[i], strict: true);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ReversedTreatmentAndUnequalStrataUseTheOriginalDesignAtEveryDraw()
    {
        var comparison = Compare();
        var options = new NutsOptions(8128) { Chains = 1, Warmup = 20, Draws = 8 };
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");
        var result = comparison.SampleLogistic(new Normal(0, 2), options, cancellationToken: TestContext.Current.CancellationToken);
        var posterior = result.Posterior;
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
                "Lower and Upper give the central 95% credible interval for the difference. " +
                    "They interpolate between sorted draws (Linear).",
            ],
            table.Notes.Select(Text));
        var caution = Assert.IsType<CalloutBlock>(content.Blocks[1]);
        Assert.Equal(CalloutKind.Note, caution.Kind);
        Assert.Contains("says nothing about sampler convergence", Text(caution.Text), StringComparison.Ordinal);
        Assert.Contains("Posterior.CheckSampling()", Text(caution.Text), StringComparison.Ordinal);

        static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));
        static string Number(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    [Theory]
    [InlineData(40, 41)]
    [InlineData(1e-17, 2e-17)]
    [Trait("Tier", "Slow")]
    public void ADrawRetainsTheDifferenceWhenBothProbabilitiesRoundToTheSameValue(double lower, double upper)
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("y");
        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        DataFrame data = [Series.Create([0, 1], name: "t"), Series.Create([0, 1], name: "y")];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t"));
        var comparison = question.BindOutcome(recipe, data).RequirePlan().Compare(1, 0);
        var (result, draw) = SingleDraw(comparison, new Uniform(lower, upper));

        // At large logits, subtract failure probabilities. Near zero the logistic slope is 1/4
        // and the cubic correction is smaller than 1e-49 for every draw in this prior.
        double intercept = draw["beta", 0];
        double slope = draw["beta", 1];
        double expected = lower == 40 ? 1 / (1 + Math.Exp(intercept)) - 1 / (1 + Math.Exp(intercept + slope)) : slope / 4;
        Assert.Equal(draw["control"], draw["treated"]);
        Assert.Equal(expected, draw["difference"], 1e-31);
        Assert.Equal(expected, result.Summary[2].Value, 1e-31);
        Assert.Equal(expected, result.Summary[2].Lower!.Value, 1e-31);
        Assert.Equal(expected, result.Summary[2].Upper!.Value, 1e-31);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ADrawRetainsTheTreatmentEffectWhenItsLogitsRoundToTheSameValue()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("y");
        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        DataFrame data = [Series.Create([0d, 1e-18], name: "t"), Series.Create([0, 1], name: "y")];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<double>("t"));
        var comparison = question.BindOutcome(recipe, data).RequirePlan().Compare(1e-18, 0d);
        var (result, draw) = SingleDraw(comparison, new Uniform(1, 2));

        // The logit change is at most 2e-18. Its quadratic correction to the probability is below 1e-36.
        double p = 1 / (1 + Math.Exp(-draw["beta", 0]));
        double expected = p * (1 - p) * draw["beta", 1] * 1e-18;
        Assert.Equal(draw["control"], draw["treated"]);
        Assert.Equal(expected, draw["difference"], 1e-32);
        Assert.Equal(expected, result.Summary[2].Value, 1e-32);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void OpposingStrataCannotEraseASmallChangeInTheMiddleStratum()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var s = builder.Observed("s");
        var u = builder.Observed("u");
        var y = builder.Observed("y");
        var question = builder.Arrow(s, t).Arrow(s, y).Arrow(u, t).Arrow(u, y).Arrow(t, y).Build().TotalEffect(t, y);
        DataFrame data = [
            Series.Create([-100, 100, -100, 100, -100, 100], name: "t"),
            Series.Create([0, 0, 0, 0, -2, -2], name: "s"),
            Series.Create([0, 0, 150, 150, 0, 0], name: "u"),
            Series.Create([0, 1, 1, 1, 1, 0], name: "y")
        ];
        var terms = Formula.Continuous<int>("t") * Formula.Continuous<int>("s") + Formula.Continuous<int>("u");
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + terms);
        var comparison = question.BindOutcome(recipe, data).RequirePlan().Compare(100, -100);
        var (result, draw) = SingleDraw(comparison, new Uniform(1, 1.01));

        // The first and last changes round to +1 and -1. In the middle stratum, the logits
        // exceed 49 and 250. Only the failure probability under control matters to 13 digits.
        var schema = comparison.TreatedRows.Schema;
        double b = draw["beta", 0] - 100 * draw["beta", schema.Term("t").ColumnIndices[0]]
            + 150 * draw["beta", schema.Term("u").ColumnIndices[0]];
        double expected = Math.Exp(-b) / 3;
        Assert.InRange(Math.Abs(draw["difference"] / expected - 1), 0, 1e-13);
        Assert.InRange(Math.Abs(result.Summary[2].Value / expected - 1), 0, 1e-13);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScoreCannotBeSampledAsABinaryObservation(bool canceled)
    {
        var comparison = Compare(gaussian: true);
        var token = canceled ? new CancellationToken(canceled: true) : TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentException>("comparison", () => comparison.SampleLogistic(new Normal(0, 2),
            new NutsOptions(8128), cancellationToken: token));
    }

    private static (LogisticResult Result, JointDraw Draw) SingleDraw(OutcomeComparison comparison, RealDistribution prior)
    {
        var options = new NutsOptions(8128) { Chains = 1, Warmup = 20, Draws = 1 };
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");
        var result = comparison.SampleLogistic(prior, options, cancellationToken: TestContext.Current.CancellationToken);
        var posterior = result.Posterior;
        Assert.Equal(1, posterior["difference"].Length);
        Assert.Null(posterior["difference"].Dimension);
        return (result, posterior.GetDraw(0, 0));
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
