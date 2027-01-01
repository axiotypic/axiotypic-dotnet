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
        PredictionStep[] steps = [PredictionStep.TreatedPredictor, PredictionStep.ControlPredictor, PredictionStep.Difference];
        int[] starts = [0, 256, 512];
        List<(PredictionStep Step, int Row)> expected = [
            .. Enumerable.Repeat(steps, passes).SelectMany(pass => pass).SelectMany(step => starts.Select(row => (step, row))),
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

    [Fact]
    public void EachPassChecksTheTokenBeforeItAllocatesAValueForEveryRow()
    {
        const int Copies = 100;
        var comparison = Strata(1e308, Copies);
        var coefficients = comparison.TreatedRows.Schema.BindCoefficients([0d, 0, 0, 0]);
        List<long> allocated = [];
        long last = AllocationCounter.Start();
        _ = comparison.PredictLogistic(coefficients, new(Token, Observe), out _);

        // Both predictors start twice, because the sum of the gradient overflows. The array for one takes 480,000 bytes.
        Assert.Equal(4, allocated.Count);
        Assert.All(allocated, bytes => Assert.InRange(bytes, 0, 600 * Copies * sizeof(double) / 4));

        void Observe(PredictionStep step, int row)
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            if (row == 0 && step != PredictionStep.Difference)
            {
                allocated.Add(now - last);
            }

            last = GC.GetAllocatedBytesForCurrentThread();
        }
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
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var s = builder.Observed("s");
        var y = builder.Observed("y");
        var question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y);
        DataFrame data = [Series.Create(treatment, name: "t"), Series.Create(stratum, name: "s"), Series.Create(outcome, name: "y")];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<double>("t") * Formula.Continuous<int>("s"));
        return question.BindOutcome(recipe, data).RequirePlan().Compare(high, 0d);
    }

    private static OutcomeComparison Compare(Series outcome, int[] covariate, RegressionFormula recipe)
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var s = builder.Observed("s");
        var y = builder.Observed("y");
        var question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y);
        DataFrame data = [Series.Create([0, 0, 1, 1], name: "t"), Series.Create(covariate, name: "s"), outcome];
        return question.BindOutcome(recipe, data).RequirePlan().Compare(1, 0);
    }
}
