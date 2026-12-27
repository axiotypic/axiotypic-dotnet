// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

public sealed class RebuiltCurveTests
{
    private const double NoiseSd = 0.4;

    // The inputs come out of order and repeat.
    private static readonly double[] s_x = [-3, 2.5, -2.1, -1.4, -1.4, -0.6, 0, 0.4, 1.1, 1.8, -2.6, 3];
    private static readonly double[] s_y = [0.3, 0.1, -1.2, -1.5, -0.8, -0.2, 0.4, 0.9, 1.6, 1.1, -0.4, -0.7];
    private static readonly double[] s_other = [2.75, -0.1, 2.75, 1];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ARebuiltCurveEqualsTheFittedCurve()
    {
        var posterior = Fit(draws: 60);
        foreach (var (name, inputs) in new[] { ("values", s_x), ("other", s_other) })
        {
            var prediction = posterior.PredictCurve("trend", inputs, Token);
            Assert.Same(posterior, prediction.Source);
            AssertSameBits(posterior[name], prediction["trend"]);

            var update = posterior.BeginUpdate();
            var curve = update.FittedCurve("trend", inputs);
            update.Deterministic("rebuilt", curve.Values);
            update.Deterministic("at", update.FittedCurve("trend", [0.0]).At(inputs));
            var predictions = update.PredictExpectedResponse(posterior, Token);
            AssertSameBits(posterior[name], predictions["rebuilt"]);
            AssertSameBits(posterior[name], predictions["at"]);
        }
    }

    // Every step below copies, selects or repeats rows. Each row must keep its own curve, on the interval that was fitted.
    [Fact]
    public void TheIntervalAndTheCoefficientsTravelWithTheDraws()
    {
        var posterior = Fit(draws: 60);
        var basis = posterior["trend.coefficients"].Dimension!.Basis!;
        Assert.Equal((0.25, 7, 12), (basis.Center, basis.HalfWidth, basis.Count));
        var weighted = posterior.Reweight(draw => -Math.Abs(draw["length"]), cancellationToken: Token);
        var update = weighted.BeginUpdate();
        update.RetainAll();
        var shift = update.Parameter("shift", new Normal(0, 0.5));
        update.Observe("next", new Normal(shift + update.FittedCurve("trend", [2.0, -2]).Values, 1), [0.4, -1]);
        var updated = update.Update(drawsEach: 3, cancellationToken: Token);
        var second = updated.BeginUpdate();
        second.RetainAll();
        second.Observe("last", new Normal(second.FittedCurve("trend", [1]).Values, 1), [1.3]);
        ParameterDraws[] all = [posterior.Keep("values", "trend.coefficients"), weighted, updated,
            updated.Keep("values", "trend.coefficients"), updated.Resample(cancellationToken: Token),
            update.ResampleAndMove(updated, moves: 2, stepSize: 0.3, cancellationToken: Token), second.Update(cancellationToken: Token)];
        foreach (var draws in all)
        {
            var dimension = draws["trend.coefficients"].Dimension!;
            Assert.Same(basis, dimension.Basis);
            Assert.Equal(GaussianProcessKernel.SquaredExponential, dimension.Kernel);
            var prediction = draws.PredictCurve("trend", s_x, Token);
            AssertSameBits(draws["values"], prediction["trend"]);
            Assert.Equal(draws.Weights(), prediction.Weights());
        }
    }

    // Sixteen distinct inputs or more take the vector code. The other inputs in a call must not change a value.
    [Fact]
    public void AValueDoesNotDependOnTheOtherInputs()
    {
        var posterior = Fit(draws: 20);
        double[] many = [.. s_x, .. Enumerable.Range(0, 27).Select(i => (i / 4.0) - 3.3)];
        var prediction = posterior.PredictCurve("trend", many, Token)["trend"];
        var alone = posterior.PredictCurve("trend", many.AsSpan(20, 1), Token)["trend"];
        Assert.Equal(alone.Draws(), prediction.Draws(20));
        for (var i = 0; i < s_x.Length; i++)
        {
            Assert.Equal(posterior["values"].Draws(i), prediction.Draws(i));
        }
    }

    [Fact]
    public void AnExcludedDrawHasNoCurve()
    {
        var weighted = Fit(draws: 20).Reweight(draw => draw.Draw == 3 ? double.NegativeInfinity : 0, cancellationToken: Token);
        var curve = weighted.PredictCurve("trend", s_x, Token)["trend"];
        for (var draw = 0; draw < weighted.Draws; draw++)
        {
            Assert.Equal(draw == 3, double.IsNaN(curve.ChainValues(1)[draw, 2]));
        }

        Assert.True(double.IsFinite(curve.Summary(2).Mean));
    }

    [Fact]
    public void RebuildingRefusesOtherInputsAndNames()
    {
        var posterior = Fit(draws: 5);
        var update = posterior.BeginUpdate();
        foreach (var input in new[] { -6.8, 7.3, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("inputs", () => posterior.PredictCurve("trend", [0, input], Token));
            Assert.Throws<ArgumentOutOfRangeException>("inputs", () => update.FittedCurve("trend", [0, input]));
            Assert.Throws<ArgumentOutOfRangeException>("inputs", () => update.FittedCurve("trend", [0.0]).At([input]));
        }

        Assert.Throws<ArgumentException>("inputs", () => posterior.PredictCurve("trend", ReadOnlySpan<double>.Empty, Token));
        Assert.Throws<ArgumentException>("name", () => posterior.PredictCurve("length", [0.0], Token));
        Assert.Throws<ArgumentException>("name", () => posterior.PredictCurve(" ", [0.0], Token));
        Assert.Throws<ArgumentException>("name", () => posterior.Keep("trend.z").PredictCurve("trend", [0.0], Token));
        var error = Assert.Throws<ArgumentException>("name", () => posterior.Keep("length").BeginUpdate().FittedCurve("trend", [0.0]));
        Assert.Contains("'trend.coefficients'", error.Message, StringComparison.Ordinal);

        // The right name is not enough.
        var plain = new Model();
        plain.Parameter("flat.coefficients", new Normal(0, 1), new Dimension("frequency", 3));
        error = Assert.Throws<ArgumentException>("name", () => plain.SamplePrior(2, 1, Token).PredictCurve("flat", [0.0], Token));
        Assert.Contains("does not hold", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReloadedDrawsWithoutTheCoefficientsRefuseToRebuildTheCurve()
    {
        using var file = new MemoryStream();
        Fit(draws: 5).Keep("length", "values").Save(file);
        file.Position = 0;
        var loaded = ParameterDraws.Load<Posterior>(file);
        var update = loaded.BeginUpdate();
        foreach (var rebuild in new Action[] { () => loaded.PredictCurve("trend", [0.0], Token), () => update.FittedCurve("trend", [0.0]) })
        {
            var error = Assert.Throws<ArgumentException>("name", rebuild);
            Assert.Contains("do not hold 'trend.coefficients'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TwoCurvesInOneSetOfDrawsStayApart()
    {
        var model = new Model();
        var first = model.ApproximateGaussianProcess("first", s_x, new HilbertSpaceBasis(0, 7, 12), 1, 1);
        var second = model.ApproximateGaussianProcess("second", s_other, new HilbertSpaceBasis(1, 5, 12), 0.8, 2);
        model.Deterministic("firstValues", first.At(s_other));
        model.Deterministic("secondValues", second.Values);
        var draws = model.SamplePrior(20, 4, Token);
        var update = draws.BeginUpdate();
        update.Deterministic("firstRebuilt", update.FittedCurve("first", s_other).Values);
        update.Deterministic("secondRebuilt", update.FittedCurve("second", s_other).Values);
        var rebuilt = update.PredictExpectedResponse(draws, Token);
        foreach (var name in new[] { "first", "second" })
        {
            AssertSameBits(draws[name + "Values"], draws.PredictCurve(name, s_other, Token)[name]);
            AssertSameBits(draws[name + "Values"], rebuilt[name + "Rebuilt"]);
        }
    }

    // Such a draw can regain weight in a later update, so it keeps its curve.
    [Fact]
    public void ADrawWhoseWeightRoundsToZeroKeepsItsCurve()
    {
        var weighted = Fit(draws: 20).Reweight(draw => draw.Draw == 3 ? -2000 : 0, smooth: false, cancellationToken: Token);
        Assert.Equal(0, weighted.Weights()[3]);
        AssertSameBits(weighted["values"], weighted.PredictCurve("trend", s_x, Token)["trend"]);
    }

    // The inputs lie outside the interval, or cannot become doubles, so any work on them before the check would throw.
    [Fact]
    public void ACanceledPredictionStopsBeforeAnyWork()
    {
        var posterior = Fit(draws: 5);
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => posterior.PredictCurve("trend", [100.0], canceled));
        Assert.Throws<OperationCanceledException>(() => posterior.PredictCurve("trend", (ReadOnlySpan<float>)[float.NaN], canceled));
    }

    // PredictCurve checks the token once before it calls this method, so only the check at each draw can stop it here.
    [Fact]
    public void ACanceledPredictionStopsAtTheNextDraw()
    {
        var posterior = Fit(draws: 5);
        var coefficients = posterior.CurveCoefficients("trend");
        var points = new CurvePoints(coefficients.Dimension!.Basis!, [0.0]);
        Assert.Throws<OperationCanceledException>(() =>
            posterior.EvaluateCurve("trend", coefficients, points, new CancellationToken(canceled: true)));
    }

    // Both variables of a curve have its basis. Only the coefficients include the weights, so only they give the curve.
    [Fact]
    public void OnlyCoefficientsAreReadAsACurve()
    {
        var model = new Model();
        var curve = model.ApproximateGaussianProcess("trend", [0.0, 1], new HilbertSpaceBasis(0, 3, 5), 0.7, 2);
        model.Deterministic("values", curve.Values);
        var draws = model.SamplePrior(20, 4, Token);
        var marked = draws["trend.coefficients"].Dimension!;
        var update = draws.BeginUpdate();
        update.RetainAll();
        update.Deterministic("raw.coefficients", update.Fitted("trend.z"));
        update.Deterministic("borrowed.coefficients", update.Fitted("trend.z"), marked);
        update.Deterministic("scaled.coefficients", 2 * update.Fitted("trend.coefficients"), marked);
        update.Parameter("new.coefficients", new Normal(0, 1), marked);
        update.Deterministic("copy.coefficients", update.Fitted("trend.coefficients"));
        update.Deterministic("own.coefficients", update.Fitted("trend.coefficients"), new Dimension("wave", 5));
        var updated = update.Update(cancellationToken: Token);
        ParameterDraws[] all = [updated, updated.Resample(cancellationToken: Token), updated.Keep([.. updated.Variables.Select(v => v.Name)])];
        foreach (var source in all)
        {
            foreach (var name in new[] { "raw", "borrowed", "scaled", "new" })
            {
                foreach (var rebuild in new Action[]
                    { () => source.PredictCurve(name, [0.0], Token), () => source.BeginUpdate().FittedCurve(name, [0.0]) })
                {
                    var error = Assert.Throws<ArgumentException>("name", rebuild);
                    Assert.Contains($"'{name}.coefficients'", error.Message, StringComparison.Ordinal);
                }
            }

            // A copy of the coefficients is the same curve.
            foreach (var name in new[] { "trend", "copy", "own" })
            {
                AssertSameBits(source["values"], source.PredictCurve(name, [0.0, 1], Token)[name]);
                Assert.Equal(2, source.BeginUpdate().FittedCurve(name, [0.0, 1]).Values.Length);
            }

            // Every variable with a basis still refuses to be saved.
            Assert.Throws<NotSupportedException>(() => source.Save(new MemoryStream()));
        }
    }

    [Fact]
    public void SummariesNameTheCurveAndThePosition()
    {
        var posterior = Fit(draws: 5);
        Assert.Equal("trend.z[0]", posterior["trend.z"].Summary(0).Name);
        Assert.Equal("trend.coefficients[11]", posterior["trend.coefficients"].Summary(11).Name);
        Assert.Equal("trend[1]", posterior.PredictCurve("trend", [0, 2], Token)["trend"].Summary(1).Name);
    }

    [Fact]
    public void OtherNumberTypesGiveTheSameCurve()
    {
        var posterior = Fit(draws: 5);
        int[] days = [2, 0, 2];
        var expected = posterior.PredictCurve("trend", [2.0, 0, 2], Token)["trend"];
        Func<string, ReadOnlySpan<int>, Predictions> predict = posterior.PredictCurve;
        AssertSameBits(expected, predict("trend", days)["trend"]);
        AssertSameBits(expected, posterior.PredictCurve("trend", days, Token)["trend"]);
        var update = posterior.BeginUpdate();
        update.Deterministic("rebuilt", update.FittedCurve("trend", days).Values);
        AssertSameBits(expected, update.PredictExpectedResponse(posterior, Token)["rebuilt"]);
    }

    /*
     * Bounds for the comparison of an update with a full refit. They were set before the comparison ran.
     *
     * Both use the same basis, so the approximation cancels and only sampling differs. The update has at least 1,000
     * effective draws after weighting and the refit at least 2,000. The standard error of the difference of two means is then
     * sd sqrt(1/1000 + 1/2000). For a standard deviation it is sd sqrt((k - 1) / 4) times the same root, where the kurtosis k
     * is at most 4 for this mixture of normals. The bounds allow 5 standard errors. The bias of the weighted estimates falls
     * as 1/N, so it is far smaller. The test also checks that the draws before the update fall outside the bound for a mean.
     *
     * Draws differ between platforms. With the default target acceptance some seeds diverge and lose most of their
     * effective draws. With 0.95, each of 24 seeds had at least 2.5 times as many as the bounds need.
     */
    [Fact]
    [Trait("Tier", "Slow")]
    public void AnUpdateThatUsesTheCurveAgreesWithAFullRefit()
    {
        const int UpdateDraws = 1000;
        const int RefitDraws = 2000;
        var meanBound = 5 * Math.Sqrt((1.0 / UpdateDraws) + (1.0 / RefitDraws));
        var deviationBound = meanBound * Math.Sqrt(3.0 / 4);
        double[] x = [0.7, 0.7];
        double[] y = [0.4, 0.2];
        double[] query = [-2.4, -1, 0.7, 2, 2.8];

        var first = Declare(s_x, s_y).Sample(new NutsOptions(81) { Chains = 4, Warmup = 1000, Draws = 6000, TargetAcceptance = 0.95 }, cancellationToken: Token);
        var update = first.BeginUpdate();
        update.RetainAll();
        update.Observe("next", new Normal(update.FittedCurve("trend", x).Values, NoiseSd), y);
        var updated = update.Update(cancellationToken: Token);
        Assert.False(updated.UpdateDiagnostics.RefitRecommended);
        var refit = Declare([.. s_x, .. x], [.. s_y, .. y])
            .Sample(new NutsOptions(82) { Chains = 4, Warmup = 1000, Draws = 4000, TargetAcceptance = 0.95 }, cancellationToken: Token);

        Check(refit["length"].Summary(), updated["length"].Summary());
        Check(refit["sd"].Summary(), updated["sd"].Summary());
        var before = first.PredictCurve("trend", query, Token)["trend"];
        var actual = updated.PredictCurve("trend", query, Token)["trend"];
        var expected = refit.PredictCurve("trend", query, Token)["trend"];
        var moved = 0.0;
        for (var i = 0; i < query.Length; i++)
        {
            Check(expected.Summary(i), actual.Summary(i));
            moved = Math.Max(moved, Math.Abs(before.Summary(i).Mean - expected.Summary(i).Mean) / expected.Summary(i).StandardDeviation);
        }

        Assert.True(moved > 2 * meanBound, $"{moved}");

        void Check(ElementSummary expected, ElementSummary actual)
        {
            Assert.True(expected.EffectiveSampleSize >= RefitDraws, $"{expected.Name}: {expected.EffectiveSampleSize}");
            Assert.True(actual.EffectiveSampleSize >= UpdateDraws, $"{actual.Name}: {actual.EffectiveSampleSize}");
            var deviation = expected.StandardDeviation;
            Assert.InRange(actual.Mean, expected.Mean - (meanBound * deviation), expected.Mean + (meanBound * deviation));
            Assert.InRange(actual.StandardDeviation, deviation * (1 - deviationBound), deviation * (1 + deviationBound));
        }
    }

    private static Model Declare(double[] x, double[] y)
    {
        var model = new Model();
        var length = model.Parameter("length", new LogNormal(0, 0.25));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var curve = model.ApproximateGaussianProcess("trend", x, new HilbertSpaceBasis(0.25, 7, 12), length, sd * sd);
        model.Observe("y", new Normal(curve.Values, NoiseSd), y);
        model.Deterministic("values", curve.Values);
        model.Deterministic("other", curve.At(s_other));
        return model;
    }

    // Counts take the place of the normal data here, so that the rebuilt curve comes from another likelihood.
    private static Posterior Fit(int draws)
    {
        var model = new Model();
        var length = model.Parameter("length", new LogNormal(0, 0.25));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var curve = model.ApproximateGaussianProcess("trend", s_x, new HilbertSpaceBasis(0.25, 7, 12), length, sd * sd);
        model.Observe("y", new Binomial(Functions.Logistic(curve.Values)), Response.Binomial([4, 5, 2, 1, 3, 4, 6, 7, 8, 7, 4, 3], 9));
        model.Deterministic("values", curve.Values);
        model.Deterministic("other", curve.At(s_other));
        return model.Sample(new NutsOptions(8) { Chains = 2, Warmup = 60, Draws = draws }, cancellationToken: Token);
    }

    private static void AssertSameBits(VariableDraws expected, VariableDraws actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected.Draws(i).Select(BitConverter.DoubleToInt64Bits), actual.Draws(i).Select(BitConverter.DoubleToInt64Bits));
        }
    }
}
