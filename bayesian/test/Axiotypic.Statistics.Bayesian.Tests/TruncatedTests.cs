// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class TruncatedTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OnlyTimeAboveTheEntryLimitCountsAsExposure()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        model.Observe("time", new Truncated(new Exponential(rate), lower: 1), [1.25, 1.5, 3]);
        ValueRangeTests.CheckGamma(model, 5, 3.75);
    }

    [Fact]
    public void ATruncatedExponentialPriorHasTheSlopeOfTheLogElapsedTime()
    {
        var model = new Model();
        var rate = model.FreeParameter("rate");
        model.Parameter("x", new Truncated(new Exponential(rate), lower: 3));
        var actual = Density.Evaluate(model, 2, Math.Log(4));
        // At time 7 the elapsed time is 4. The change of scale contributes log(4).
        Assert.Equal(Math.Log(8) - 8, actual[0], 1e-12);
        Assert.Equal(-3.5, actual[1], 1e-12);
        Assert.Equal(-7, actual[2], 1e-12);
    }

    [Fact]
    public void AShortElapsedTimeInAPriorSurvivesRoundingAtTheEntryLimit()
    {
        const double Entry = 1e16;
        var model = new Model();
        var rate = model.FreeParameter("rate");
        var law = new Exponential(rate);
        model.Parameter("open", new Truncated(law, Entry));
        model.Parameter("mixed", Truncated.ByRow(law, [Entry, Entry], [double.PositiveInfinity, Entry + 2]),
            new Dimension("row", 2));

        // At zero all three elapsed times are one, even though Entry + 1 rounds to Entry. The final
        // time is restricted to [0, 2], with Jacobian 1/2 at the midpoint.
        var actual = Density.Evaluate(model, 2, 0, 0, 0);
        Assert.Equal((3 * (Math.Log(2) - 2)) - Math.Log(2) - Math.Log(1 - Math.Exp(-4)), actual[0], 1e-12);
        Assert.Equal(-1.5 - (2 / (Math.Exp(4) - 1)), actual[1], 1e-12);
        Assert.All(actual[2..], slope => Assert.Equal(-1, slope, 1e-12));
    }

    [Fact]
    public void AFiniteWaitCannotGiveAnInfiniteReportedTime()
    {
        var model = new Model();
        model.Parameter("time", new Truncated(new Exponential(1e-308), 1.6e308));
        Assert.Equal(double.NegativeInfinity, Density.Evaluate(model, Math.Log(1e308))[0]);

        var options = new NutsOptions(42) { Chains = 1, Warmup = 50, Draws = 100 };
        var fit = model.Sample(options, initialPositions: [[Math.Log(1e307)]], cancellationToken: Token);
        Assert.All(fit["time"].Draws(), time => Assert.InRange(time, 1.6e308, double.MaxValue));
    }

    [Fact]
    public void MovingTheEntryTimeKeepsTheSameElapsedTimeDraws()
    {
        // Both intervals have width two. At the later entry time the absolute value rounds to
        // one of the two limits, but the log odds of the elapsed fraction still distinguish draws.
        var early = Draw(0);
        var late = Draw(1e16);
        var expected = new double[1];
        var actual = new double[1];
        for (var draw = 0; draw < early.DrawsPerChain; draw++)
        {
            early.RestorePosition(0, draw, expected);
            late.RestorePosition(0, draw, actual);
            Assert.Equal(expected, actual);
        }

        static VariableDraws Draw(double entry)
        {
            var model = new Model();
            model.Parameter("time", new Truncated(new Exponential(2), entry, entry + 2));
            return model.SamplePrior(16, 51, Token)["time"];
        }
    }

    [Fact]
    public void AShortWaitAfterLateEntryKeepsItsLogDensity()
    {
        const double Entry = 1e16;
        var model = new Model();
        var rate = model.FreeParameter("rate");
        var law = new Truncated(new Exponential(rate), Entry);
        model.Observe("one", law, [Entry]);
        model.Observe("two", law, [new ValueRange(Entry + 2), ValueRange.Above(Entry + 4)]);
        var actual = Density.Evaluate(model, 2);
        Assert.Equal((2 * Math.Log(2)) - 12, actual[0], 1e-12);
        Assert.Equal(-5, actual[1], 1e-12);
    }

    [Fact]
    public void ConditioningANormalOnItsPositiveHalfGivesTheHalfNormal()
    {
        var half = Build(0);
        var truncated = Build(1);
        var open = Build(2);
        var normal = Build(3);
        foreach (var position in new[] { -2.0, 0, 1.7 })
        {
            Check(half, truncated, position);
            Check(normal, open, position);
        }

        static Model Build(int kind)
        {
            var model = new Model();
            var scale = model.Parameter("s", new Exponential(1));
            RealDistribution law = kind switch
            {
                0 => new HalfNormal(scale),
                1 => new Truncated(new Normal(0, scale), lower: 0),
                2 => new Truncated(new Normal(0, scale)),
                _ => new Normal(0, scale),
            };
            model.Parameter("x", law);
            model.Observe("y", law, [0, 1.25, 2]);
            return model;
        }

        static void Check(Model expected, Model actual, double x)
        {
            var left = Density.Evaluate(expected, 0.3, x);
            var right = Density.Evaluate(actual, 0.3, x);
            for (var i = 0; i < left.Length; i++)
            {
                Assert.Equal(left[i], right[i], 1e-12);
            }
        }
    }

    [Fact]
    public void CheckLimitsAndInputsBeforeReservingAName()
    {
        var normal = new Normal(0, 1);
        Assert.Throws<ArgumentException>(() => new Truncated(new Gamma(1, 1), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Truncated(normal, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Truncated(normal, 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Truncated(new Uniform(0, 1), 1));
        Assert.Throws<ArgumentException>(() => Truncated.ByRow(normal, [1, 2], [4, 5, 6]));
        var model = new Model();
        var distribution = Truncated.ByRow(normal, [1, 2]);
        Assert.Throws<ArgumentException>(() => model.Parameter("x", distribution));
        Assert.Throws<ArgumentException>(() => model.Outcome("x", distribution, 1));
        Assert.Throws<ArgumentException>(() => model.Observe("x", distribution, [2, 1]));
        Assert.Throws<ArgumentException>(() => model.Observe("x", distribution, [new ValueRange(2), ValueRange.Below(2)]));
        model.Observe("x", distribution, [1, 2]);
    }

    [Fact]
    public void SimulationsAndMeansUseTheConditionalDistribution()
    {
        var model = new Model();
        model.Parameter("dummy", new Normal(0, 1));
        model.Outcome("half", new Truncated(new Normal(0, 1), lower: 0), 1);
        model.Outcome("negative", new Truncated(new Normal(0, 1), upper: -40), 1);
        model.Outcome("narrow", new Truncated(new Normal(0, 1), 40, 40.000001), 1);
        model.Outcome("positive", new Truncated(new HalfNormal(1), 1), 1);
        model.Outcome("log", new Truncated(new LogNormal(0, 1), 1), 1);
        model.Outcome("uniform", new Truncated(new Uniform(0, 10), -1, 2), 1);
        model.Outcome("time", new Truncated(new Exponential(2), 1, 2), 1);
        var prior = model.SamplePrior(4000, 21, Token);
        var expected = model.PredictExpectedResponse(prior, Token);
        var draws = model.Simulate(prior, 22, Token);
        Check("half", 0, double.PositiveInfinity, Math.Sqrt(2 / Math.PI));
        Check("negative", double.NegativeInfinity, -40, -40.02496884720726);
        Check("narrow", 40, 40.000001, 40.00000049999667);
        Check("positive", 1, double.PositiveInfinity, 1.525135276160981);
        Check("log", 1, double.PositiveInfinity, 2 * Math.Exp(0.5) * 0.8413447460685429);
        Check("uniform", 0, 2, 1);
        Check("time", 1, 2, 1.5 - (1 / (Math.Exp(2) - 1)));

        void Check(string name, double lower, double upper, double mean)
        {
            Assert.Equal(mean, expected[name].Draws()[0], 1e-11);
            var sample = draws[name].Draws();
            Assert.All(sample, value => Assert.InRange(value, lower, upper));
            var summary = draws[name].Summary();
            Assert.True(summary.StandardDeviation > 0);
            Assert.Equal(mean, summary.Mean, 6 * summary.StandardDeviation / Math.Sqrt(sample.Length));
        }
    }

    [Fact]
    public void DistinctLogNormalBoundsCanHaveTheSameRoundedLogarithm()
    {
        const double Lower = 1e16;
        var upper = Lower + 4;
        Assert.Equal(Math.Log(Lower), Math.Log(upper));
        var model = new Model();
        var mean = model.Parameter("m", new Normal(Math.Log(Lower), 1));
        model.Outcome("x", new Truncated(new LogNormal(mean, 1), Lower, upper), 1);
        var prior = model.SamplePrior(8, 31, Token);
        var means = model.PredictExpectedResponse(prior, Token)["x"].Draws();
        Assert.All(means, value => Assert.InRange(value, Lower, upper));
    }

    [Fact]
    public void PriorCoordinatesRespectEachLimitAfterReload()
    {
        var model = new Model();
        var normal = new Normal(0, 1);
        var lower = new[] { 5, double.NegativeInfinity, -2 };
        var law = Truncated.ByRow(normal, lower, [double.PositiveInfinity, -1, 2]);
        lower[0] = 100;
        var x = model.Parameter("x", law, new Dimension("row", 3));
        model.Outcome("y", new Normal(x, 1), 3);
        var prior = model.SamplePrior(100, 31, Token);
        var saved = SavedPosteriorFiles.Reload(prior);
        var means = model.PredictExpectedResponse(saved, Token)["y"];
        Assert.All(means.Draws(0), value => Assert.True(value > 5));
        Assert.All(means.Draws(1), value => Assert.True(value < -1));
        Assert.All(means.Draws(2), value => Assert.InRange(value, -2, 2));
        var gradient = new double[3];
        Assert.True(double.IsFinite(model.Compile().Evaluate([0, 0, 0], gradient)));
        // At zero, x = (6, -2, 0) and the log Jacobians have slopes 1, -1 and 0.
        Assert.Equal([-5, 1, 0], gradient);
    }

    [Fact]
    public void EachReportKeepsItsOwnScoreAndPredictsOnTheRightScale()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Truncated(new Normal(0, 1), lower: 0.25));
        var times = new Exponential(rate);
        model.Scope("study").Observe("time", times, [new ValueRange(0.5), ValueRange.Above(2), new ValueRange(1, 1.5)]);
        model.Observe("selected", Truncated.ByRow(times, [1, 3], [2, 5]), [1.5, 4]);
        var prior = model.SamplePrior(256, 52, Token);
        var simulations = model.Simulate(prior, 53, Token);
        Assert.Contains(simulations["study.time"].Draws(1), value => value < 2);
        Assert.All(simulations["selected"].Draws(0), value => Assert.InRange(value, 1, 2));
        Assert.All(simulations["selected"].Draws(1), value => Assert.InRange(value, 3, 5));
        var fit = model.Sample(new NutsOptions(54) { Chains = 1, Warmup = 100, Draws = 100 }, cancellationToken: Token);
        var rows = model.LogLikelihood(fit, "study.time", Token);
        Assert.Equal(LikelihoodKind.Censored, rows.Kind);
        Assert.Equal(3, rows.Loo(Token).Pointwise.Count);
        Assert.Equal(2, model.LogLikelihood(fit, "selected", Token).Loo(Token).Pointwise.Count);
        var saved = SavedPosteriorFiles.Reload(fit.WithLogLikelihoods(rows));
        Assert.Equal(LikelihoodKind.Censored, saved.LogLikelihood("study.time").Kind);
        Assert.Equal(model.Simulate(fit, 55, Token)["selected"].Draws(1), model.Simulate(saved, 55, Token)["selected"].Draws(1));
        var batch = fit.BeginUpdate();
        batch.Observe("more", new Exponential(batch.Retain("rate")), [ValueRange.Above(2)]);
        var updated = batch.Update(smooth: false, cancellationToken: Token);
        for (var d = 0; d < fit.Draws; d++)
        {
            Assert.Equal(rows.AsTensorSpan()[0, d, 1], updated.RawLogWeights()[0, d], 1e-13);
        }
    }

    [Fact]
    public void ASeparateLimitForEachGroupKeepsTheGroupOrder()
    {
        var groups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "site"), ["A", "B"]);
        var prior = Truncated.ByRow(new Normal(0, 1), lower: [1, 3]);
        var model = new Model();
        var x = model.ParameterBy("x", prior, groups);
        model.Outcome("y", new Normal(x[groups], 1), 3);
        var draws = model.SamplePrior(20, 21, Token);
        var means = model.PredictExpectedResponse(draws, Token)["y"];
        Assert.Equal(draws["x"].Draws(1), means.Draws(0));
        Assert.Equal(draws["x"].Draws(0), means.Draws(1));
        Assert.Equal(means.Draws(0), means.Draws(2));
    }

    [Fact]
    public void ARefitKeepsEachEntryLimitAndScoresTheWholeOmittedRange()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        var law = Truncated.ByRow(new Exponential(rate), lower: [1, 3, 5]);
        model.Observe("time", law, [new ValueRange(1.25), new ValueRange(4, 6), ValueRange.Above(7)]);
        var options = new NutsOptions(916) { Chains = 1, Warmup = 50, Draws = 32 };
        var fit = model.Sample(options, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "time", Token).Loo(Token);
        var refit = model.LeaveOut(score, 1);
        var training = refit.Training.Sample(options, cancellationToken: Token);
        var probability = training["rate"].Draws().Average(r => Math.Exp(-r) - Math.Exp(-3 * r));
        Assert.Equal(Math.Log(probability), refit.LogPredictiveDensity(training, Token), 1e-12);
    }

    [Fact]
    public void ComparisonsRequireTheSameReportsAndTheSameSelectionRule()
    {
        var score = Fit(new ValueRange(1, 2), 0);
        Assert.Equal(0, ModelComparison.Compare(score, Fit(new ValueRange(1, 2), 0)).ElpdDifference);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(score, Fit(new ValueRange(1), 0)));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(score, Fit(new ValueRange(1, 3), 0)));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(score, Fit(new ValueRange(0.5, 2), 0)));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(score, Fit(new ValueRange(1, 2), 0.5)));

        static PredictiveScore Fit(ValueRange range, double lower)
        {
            var model = new Model();
            var mean = model.Parameter("mean", new Normal(0, 1));
            model.Observe("y", new Truncated(new Normal(mean, 1), lower), [range, new ValueRange(1.5)]);
            var fit = model.Sample(new NutsOptions(41) { Chains = 1, Warmup = 50, Draws = 32 }, cancellationToken: Token);
            return model.LogLikelihood(fit, "y", Token).ByGroup([0, 0]).Loo(Token);
        }
    }
}
