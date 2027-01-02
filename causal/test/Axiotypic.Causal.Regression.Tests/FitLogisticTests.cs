// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using Axiotypic.Testing;

namespace Axiotypic.Causal.Regression;

public sealed class FitLogisticTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1d)]
    [InlineData(1e308)]
    public void BothEntryPointsGiveTheSameEstimatesOverSeveralBlocksOfRows(double high)
    {
        var comparison = Strata(high);
        var result = comparison.FitLogistic(Token);

        // The strata hold 1/4 and 3/4 of the rows. The model fits each of the four rates: 0.2 and 0.4, then 0.4 and 0.8.
        // Weight the binomial variances by the squared shares. 1.959963984540054 is the normal quantile at 0.975.
        double standardError = Math.Sqrt((0.2 * 0.8 + 0.4 * 0.6) / 75 / 16 + (0.4 * 0.6 + 0.8 * 0.2) / 225 * 9 / 16);
        Assert.Equal(0.35, result.Summary[0].Value, 1e-9);
        Assert.Equal(0.7, result.Summary[1].Value, 1e-9);
        Assert.Equal(0.35, result.Summary[2].Value, 1e-9);
        Assert.Equal(standardError, result.StandardError!.Value, 1e-9);
        Assert.Equal(0.35 - 1.959963984540054 * standardError, result.Summary[2].Lower!.Value, 1e-9);
        Assert.Equal(0.35 + 1.959963984540054 * standardError, result.Summary[2].Upper!.Value, 1e-9);
        Assert.Same(comparison, result.Comparison);

        AssertSame(comparison.FitGlm(), result);
        AssertSame(comparison.FitGlm(), comparison.FitLogistic(cancellationToken: CancellationToken.None));
    }

    [Fact]
    public void BothEntryPointsGiveTheSameDiagnosticForAFailedFit()
    {
        // The treatment separates the outcomes in the first case. The covariate repeats the intercept in the second.
        var separated = Compare(Series.Create([0, 0, 1, 1], name: "y"), [0, 1, 0, 1], Formula.Bernoulli("y").On(Terms));
        var deficient = Compare(Series.Create([0, 1, 1, 0], name: "y"), [1, 1, 1, 1], Formula.Bernoulli("y").On(Terms));
        Assert.IsType<Separated>(separated.FitLogistic(Token).Fit.Value);
        Assert.IsType<RankDeficient>(deficient.FitLogistic(Token).Fit.Value);

        foreach (var comparison in new[] { separated, deficient })
        {
            var result = comparison.FitLogistic(Token);
            Assert.Empty(result.Summary);
            Assert.Null(result.StandardError);
            Assert.Same(comparison, result.Comparison);
            Assert.Equal(comparison.FitGlm().Fit.Value, result.Fit.Value);
            Assert.Equal(comparison.FitGlm().ToString(), result.ToString());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothEntryPointsRejectTheSameArgumentsBeforeTheyReadTheToken(bool canceled)
    {
        var token = canceled ? new CancellationToken(canceled: true) : Token;
        OutcomeComparison missing = null!;
        Assert.Throws<ArgumentNullException>("comparison", () => missing.FitGlm());
        Assert.Throws<ArgumentNullException>("comparison", () => missing.FitLogistic(token));

        var gaussian = Compare(Series.Create([1d, 4, 2, 7], name: "y"), [0, 1, 0, 1], Formula.Gaussian("y").On(Terms));
        var expected = Assert.Throws<ArgumentException>("comparison", () => gaussian.FitGlm());
        var actual = Assert.Throws<ArgumentException>("comparison", () => gaussian.FitLogistic(token));
        Assert.Equal(expected.Message, actual.Message);
    }

    [Fact]
    public void ACanceledTokenStopsTheFitBeforeAnyPrediction()
    {
        var canceled = new CancellationToken(canceled: true);
        var separated = Compare(Series.Create([0, 0, 1, 1], name: "y"), [0, 1, 0, 1], Formula.Bernoulli("y").On(Terms));
        foreach (var comparison in new[] { Strata(1), separated })
        {
            var error = Assert.Throws<OperationCanceledException>(() => comparison.FitLogistic(canceled));
            Assert.Equal(canceled, error.CancellationToken);

            List<PredictionStep> visited = [];
            Assert.Throws<OperationCanceledException>(() =>
                GlmEstimation.FitLogisticCore(comparison, new(canceled, (step, _) => visited.Add(step))));
            Assert.Empty(visited);
        }
    }

    [Theory]
    [InlineData(1d, 1)]
    // The sum of the gradient overflows, so the fit makes a second pass over the rows.
    [InlineData(1e308, 2)]
    public void AStopAtAnyBlockOfRowsPreventsTheRestAndAllowsARetry(double high, int passes)
    {
        var comparison = Strata(high);
        var original = comparison.FitLogistic(Token);
        int[] starts = [0, 256, 512];
        List<(PredictionStep Step, int Row)> expected = [
            .. Enumerable.Range(0, passes).SelectMany(_ => starts.Select(row => (PredictionStep.Difference, row))),
            (PredictionStep.StandardError, 0),
            (PredictionStep.Interval, 0)
        ];

        for (int i = 0; i < expected.Count; i++)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
            List<(PredictionStep, int)> visited = [];
            void Observe(PredictionStep step, int row)
            {
                visited.Add((step, row));
                if (visited.Count == i + 1)
                {
                    stop.Cancel();
                }
            }

            var error = Assert.Throws<OperationCanceledException>(() =>
                GlmEstimation.FitLogisticCore(comparison, new(stop.Token, Observe)));
            Assert.Equal(stop.Token, error.CancellationToken);
            Assert.Equal(expected.Take(i + 1), visited);
        }

        List<(PredictionStep, int)> complete = [];
        AssertSame(original, GlmEstimation.FitLogisticCore(comparison, new(Token, (step, row) => complete.Add((step, row)))));
        Assert.Equal(expected, complete);
    }

    [Theory]
    [InlineData(1e308)]
    [InlineData(-1e308)]
    public void AnOverflowingTreatmentDifferenceUsesExactProductsForProbabilitiesAndGradients(double level)
    {
        DataFrame data = [
            Series.Create([-level, level], name: "t"),
            Series.Create([1, 1], name: "s"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Continuous<double>("t") * Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + terms), data).RequirePlan();
        var comparison = plan.Compare(level, -level);
        const double Treatment = 1.0000000000000002e-292;
        const double Interaction = -1.0000000000000003e-292;
        var beta = comparison.TreatedRows.Schema.BindCoefficients([0, Treatment, 0, Interaction]);

        // With s = 1 the two coefficients add exactly. Multiplying each by the level first rounds
        // the products to equal and opposite values, losing the entire logit.
        double logit = level * (Treatment + Interaction);
        double treated = 1 / (1 + Math.Exp(-logit));
        double control = 1 / (1 + Math.Exp(logit));
        var rows = comparison.Predict(beta);
        Assert.Equal(control, rows[0].Value, 1e-15);
        Assert.Equal(treated, rows[1].Value, 1e-15);
        Assert.Equal(treated - control, rows[2].Value, 1e-15);

        // Opposite logits have equal slopes. The treatment and interaction columns both change by twice the level.
        _ = comparison.PredictLogistic(beta, new(Token), out var gradient);
        var weights = gradient.RowSpan(0);
        Assert.Equal(0, weights[0], 1e-15);
        Assert.Equal(2 * treated * control, weights[1] / level, 1e-15);
        Assert.Equal(0, weights[2], 1e-15);
        Assert.Equal(weights[1], weights[3]);
    }

    [Fact]
    public void PredictionsAndGradientsNeedNoBufferProportionalToTheRowCount()
    {
        var comparison = Strata(1, copies: 100);
        var coefficients = comparison.TreatedRows.Schema.BindCoefficients([0d, 0, 0, 0]);
        var cancellation = new PredictionCancellation(Token);
        _ = comparison.PredictLogistic(coefficients, cancellation, out _);
        long start = AllocationCounter.Start();
        _ = comparison.PredictLogistic(coefficients, cancellation, out _);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

        // Allow room for the estimates and the four-column contrast. Even one byte per row would take 60,000 bytes.
        Assert.InRange(allocated, 0, 16_384);
    }

    private static TermSet Terms => Formula.Intercept + Formula.Continuous<int>("t") + Formula.Continuous<int>("s");

    private static void AssertSame(GlmResult expected, GlmResult actual)
    {
        var fit = expected.Fit.GetFitOrThrow();
        var other = actual.Fit.GetFitOrThrow();
        Assert.Equal(fit.Coefficients.AsReadOnlySpan(), other.Coefficients.AsReadOnlySpan());
        Assert.Equal(fit.Iterations, other.Iterations);
        Assert.Equal(expected.StandardError, actual.StandardError);
        Assert.Equal(expected.Summary.Count, actual.Summary.Count);
        for (int i = 0; i < expected.Summary.Count; i++)
        {
            Assert.Equivalent(expected.Summary[i], actual.Summary[i], strict: true);
        }

        Assert.Equal(expected.ToString(), actual.ToString());
    }

    // In each copy, the first 150 rows are one stratum and the other 450 the second. Each alternates between the two treatments.
    private static OutcomeComparison Strata(double high, int copies = 1)
    {
        int[] rows = [.. Enumerable.Range(0, 600 * copies).Select(row => row % 600)];
        int[] stratum = [.. rows.Select(row => row < 150 ? 0 : 1)];
        double[] treatment = [.. rows.Select(row => row % 2 == 0 ? 0 : high)];
        int[] passes = [15, 30, 90, 180];
        int[] outcome = [.. rows.Select(row =>
            (row < 150 ? row : row - 150) / 2 < passes[2 * (row < 150 ? 0 : 1) + row % 2] ? 1 : 0)];
        DataFrame data = [Series.Create(treatment, name: "t"), Series.Create(stratum, name: "s"), Series.Create(outcome, name: "y")];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<double>("t") * Formula.Continuous<int>("s"));
        return Question().BindOutcome(recipe, data).RequirePlan().Compare(high, 0d);
    }

    private static OutcomeComparison Compare(Series outcome, int[] covariate, RegressionFormula recipe)
    {
        DataFrame data = [Series.Create([0, 0, 1, 1], name: "t"), Series.Create(covariate, name: "s"), outcome];
        return Question().BindOutcome(recipe, data).RequirePlan().Compare(1, 0);
    }

    private static TotalEffectQuestion Question()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        return builder.Build().TotalEffect(t, y);
    }
}
