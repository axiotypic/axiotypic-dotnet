// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Draws, fits, updates and refused inputs of the log-normal and beta priors.</summary>
public sealed class PositiveAndUnitPriorTests
{
    private static readonly Dimension s_site = new("site", 3);

    [Theory]
    [InlineData(2, 3)]
    [InlineData(0.6, 0.3)]
    [InlineData(0.02, 0.05)]
    [InlineData(400, 3)]
    [InlineData(1e6, 2e6)]
    [InlineData(1e30, 1e30)]
    public void BetaPriorDrawsHaveTheExpectedMeanAndVariance(double alpha, double beta)
    {
        var model = new Model();
        model.Parameter("x", new Beta(alpha, beta));
        var draws = model.SamplePrior(50_000, 6021, TestContext.Current.CancellationToken)["x"].Draws();
        Assert.All(draws, x => Assert.InRange(x, 0, 1));
        var raw = new double[5];
        raw[0] = 1;
        for (var i = 0; i < 4; i++)
        {
            raw[i + 1] = raw[i] * ((alpha + i) / (alpha + beta + i));
        }

        var total = alpha + beta;
        var variance = alpha * beta / (total * total * (total + 1));
        // The excess kurtosis avoids differences of raw moments, which cancel for large shapes.
        var kurtosis = 6 * (((alpha - beta) * (alpha - beta) * (total + 1)) - (alpha * beta * (total + 2)))
            / (alpha * beta * (total + 2) * (total + 3));
        CheckMoments(draws, raw[1], variance, (kurtosis + 3) * variance * variance);
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(-3, 0.1)]
    [InlineData(2, 0.8)]
    public void LogNormalPriorDrawsHaveTheExpectedMeanAndVariance(double logMean, double logSd)
    {
        var model = new Model();
        model.Parameter("x", new LogNormal(logMean, logSd));
        var draws = model.SamplePrior(50_000, 6022, TestContext.Current.CancellationToken)["x"].Draws();
        double Raw(int k) => Math.Exp((k * logMean) + (0.5 * k * k * logSd * logSd));
        var mean = Raw(1);
        var variance = (Math.Exp(logSd * logSd) - 1) * mean * mean;
        var fourth = Raw(4) - (4 * mean * Raw(3)) + (6 * mean * mean * Raw(2)) - (3 * mean * mean * mean * mean);
        CheckMoments(draws, mean, variance, fourth);
    }

    [Fact]
    public void DrawsFollowTheDocumentedOrderOfTheStream()
    {
        var model = new Model();
        var center = model.Parameter("center", new LogNormal(0.3, 0.2));
        model.Parameter("spread", new LogNormal(Functions.Log(center), 0.5), s_site);
        model.Parameter("rate", new Beta(center, Expr.Constant([0.4, 2, 30])), s_site);
        var draws = model.SamplePrior(40, 67, TestContext.Current.CancellationToken);
        var rng = InferenceStreams.Create(67, InferenceOperation.Prior, 0, 0);
        for (var i = 0; i < draws.Draws; i++)
        {
            var u = NextNormal(rng, 0.3, 0.2);
            Assert.Equal(Math.Exp(u), draws["center"].ChainValues(0)[i, 0]);
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(Math.Exp(NextNormal(rng, u, 0.5)), draws["spread"].ChainValues(0)[i, j], 14);
            }

            foreach (var (j, beta) in new[] { 0.4, 2, 30 }.Index())
            {
                var logit = NextLogGamma(rng, Math.Exp(u)) - NextLogGamma(rng, beta);
                Assert.Equal(1 / (1 + Math.Exp(-logit)), draws["rate"].ChainValues(0)[i, j], 12);
            }
        }
    }

    [Fact]
    public void ProbabilitiesThatRoundToZeroOrOneKeepTheirLogOdds()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var p = model.Parameter("p", new Beta(0.002, 0.002));
        model.Deterministic("logP", Functions.Log(p));
        model.Deterministic("logQ", Functions.Log(1 - p));
        var prior = model.SamplePrior(400, 5, token);
        Assert.Contains(0, prior["p"].Draws());
        Assert.Contains(1, prior["p"].Draws());
        var again = model.PredictExpectedResponse(prior, token);
        Assert.Equal(prior["logP"].Draws(), again["logP"].Draws());
        Assert.Equal(prior["logQ"].Draws(), again["logQ"].Draws());
        Assert.Contains(prior["logP"].Draws(), x => x < -800);
    }

    [Fact]
    public void AFitMatchesTheKnownMeansAndFindsAMissingChangeOfVariables()
    {
        var token = TestContext.Current.CancellationToken;
        double[] alpha = [2, 0.8, 9];
        var beta = 3.0;
        var model = new Model();
        model.Parameter("x", new Beta(Expr.Constant(alpha), beta), s_site);
        model.Parameter("y", new LogNormal(0.4, 0.6));
        var settings = new NutsOptions(29) { Chains = 4, Warmup = 500, Draws = 1000 };
        var fit = model.Sample(settings, cancellationToken: token);
        Assert.Same(s_site, fit["x"].Dimension);
        Assert.Equal([ParameterTransform.Logit, ParameterTransform.Log], fit.Parameters.Select(p => p.Transform));
        for (var j = 0; j < 3; j++)
        {
            Assert.InRange(BetaError(fit, "x", j, alpha[j], beta), 0, 0.15);
        }

        Assert.InRange(Math.Abs(fit["y"].Draws().Average(Math.Log) - 0.4) / 0.6, 0, 0.15);

        // The same densities without the change of variables, on the same coordinates.
        var wrong = new Model();
        var logit = wrong.FreeParameter("u");
        var log = wrong.FreeParameter("v");
        wrong.AddLogDensity((1.0 * Functions.LogLogistic(logit)) + (2.0 * Functions.Log1mLogistic(logit)));
        wrong.AddLogDensity(Functions.Sum(new Normal(0.4, 0.6).LogTerms(log)) - log);
        wrong.Deterministic("x", Functions.Logistic(logit));
        var bad = wrong.Sample(settings, cancellationToken: token);
        Assert.True(BetaError(bad, "x", 0, 2, 3) > 0.15);
        Assert.True(Math.Abs(bad["v"].Draws().Average() - 0.4) / 0.6 > 0.15);
    }

    [Fact]
    public void SequentialUpdatesOfABetaPriorMatchTheConjugateResults()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("rate", new Beta(2, 2));
        ParameterDraws draws = model.SamplePrior(20_000, 8, token);
        foreach (var (hits, alpha, beta) in new[] { (3.0, 5.0, 9.0), (7.0, 12.0, 12.0) })
        {
            var batch = draws.BeginUpdate();
            var rate = batch.Retain("rate");
            batch.AddLogLikelihood((hits * Functions.Log(rate)) + ((10 - hits) * Functions.Log(1 - rate)));
            draws = batch.Update(cancellationToken: token);
            var summary = draws["rate"].Summary(0, 0.9, token);
            var variance = alpha * beta / ((alpha + beta) * (alpha + beta) * (alpha + beta + 1));
            // At least 2,000 of the 20,000 draws count, so this allows more than four standard errors.
            Assert.InRange(Math.Abs(summary.Mean - (alpha / (alpha + beta))), 0, 0.1 * Math.Sqrt(variance));
            Assert.InRange(summary.StandardDeviation / Math.Sqrt(variance), 0.9, 1.1);
        }
    }

    [Fact]
    public void AnUpdateDrawsNewValuesFromFittedInputsAndMovesThem()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("size", new LogNormal(1, 0.3));
        var source = model.SamplePrior(300, 31, token);
        var batch = source.BeginUpdate();
        var size = batch.Retain("size");
        var rate = batch.Parameter("rate", new Beta(size, 2), s_site);
        batch.Parameter("scale", new LogNormal(Functions.Log(size), 0.4));
        batch.Observe("y", new Normal(rate, 0.5), [0.2, 0.5, 0.9]);
        var updated = batch.Update(2, 77, cancellationToken: token);
        Assert.Same(s_site, updated["rate"].Dimension);
        var rng = InferenceStreams.Create(77, InferenceOperation.Update, 1, 0);
        for (var i = 0; i < updated.Draws; i++)
        {
            var shape = source["size"].ChainValues(0)[i / 2, 0];
            for (var j = 0; j < 3; j++)
            {
                var logit = NextLogGamma(rng, shape) - NextLogGamma(rng, 2);
                Assert.Equal(1 / (1 + Math.Exp(-logit)), updated["rate"].ChainValues(0)[i, j], 12);
            }

            Assert.Equal(Math.Exp(NextNormal(rng, Math.Log(shape), 0.4)), updated["scale"].ChainValues(0)[i, 0], 12);
        }

        var moved = batch.ResampleAndMove(updated, 2, 0.1, maxDepth: 4, seed: 5, cancellationToken: token);
        Assert.All(moved["rate"].Draws(1), x => Assert.InRange(x, 0, 1));
        Assert.All(moved["scale"].Draws(), x => Assert.True(x > 0));
    }

    [Fact]
    public void AnUpdateReadsTheLogOddsOfABetaValueThatRoundsToOne()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var p = model.Parameter("rate", new Beta(0.05, 0.05));
        model.Deterministic("logP", Functions.Log(p));
        model.Deterministic("logQ", Functions.Log(1 - p));
        var source = model.SamplePrior(2000, 5, token);
        Assert.Contains(1, source["rate"].Draws());

        var batch = source.BeginUpdate();
        var rate = batch.Retain("rate");
        batch.Retain("logQ");
        // With no failures, a rounded rate would give 0 times minus infinity.
        batch.AddLogLikelihood((3 * Functions.Log(rate)) + (0 * Functions.Log(1 - rate)));
        batch.Deterministic("again", Functions.Log(1 - rate));
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var weights = source["logP"].Draws().Select(x => Math.Exp(3 * x)).ToArray();
        var expected = source["rate"].Draws().Zip(weights, (x, w) => x * w).Sum() / weights.Sum();
        Assert.Equal(expected, updated["rate"].Summary(0, 0.9, token).Mean, 11);
        Assert.Equal(source["logQ"].Draws(), updated["again"].Draws());
        Assert.Equal(source["logQ"].Draws(), batch.PredictExpectedResponse(updated, token)["again"].Draws());

        // Copies of the rows keep the log odds, through a resample, repeated rows and moves.
        var next = updated.Resample(3, token).BeginUpdate();
        next.Retain("logQ");
        var chosen = next.Retain("rate");
        next.Observe("y", new Normal(next.Parameter("shift", new Normal(0, 1)), 1), [0.5]);
        next.Deterministic("copied", Functions.Log(1 - chosen));
        var repeated = next.Update(2, 7, cancellationToken: token);
        Assert.Contains(1, repeated["rate"].Draws());
        Assert.Equal(repeated["logQ"].Draws(), repeated["copied"].Draws());
        var moved = next.ResampleAndMove(repeated, 1, 0.5, maxDepth: 3, seed: 9, cancellationToken: token);
        Assert.Contains(1, moved["rate"].Draws());
        Assert.Equal(moved["logQ"].Draws(), moved["copied"].Draws());
    }

    [Fact]
    public void AFixedShapeCanBeTheSmallestDouble()
    {
        foreach (var shape in new[] { 1e-310, double.Epsilon })
        {
            var model = new Model();
            model.Parameter("p", new Beta(shape, 1));
            var gradient = new double[1];
            // The density of the log odds is α x^α (1 - x).
            Assert.Equal(Math.Log(shape) - Math.Log(2), model.Compile().Evaluate([0], gradient), 1e-11);
            Assert.Equal(-0.5, gradient[0], 1e-15);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALogarithmBeforeOrAfterTheLookupKeepsTheLogOdds(bool logFirst)
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(2, 2), Dimension.ForGroups(groups));
        var before = new Model();
        before.Parameter("rate", new Beta(2, 2), Dimension.ForGroups(groups));
        var logs = logFirst ? Functions.ByRow(groups, Functions.Log(1 - rate)) : Functions.Log(1 - Functions.ByRow(groups, rate));
        model.AddLogDensity(Functions.Sum(logs));
        double[] point = [50, 0.3];
        var expected = before.Compile().Evaluate(point, new double[2]) - (2 * 50) - Math.Log(1 + Math.Exp(0.3));
        Assert.Equal(expected, model.Compile().Evaluate(point, new double[2]), 11);
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var others = GroupIndex.Create(Series.Create(["c", "d", "d"], name: "class"), ["c", "d"]);
        var model = new Model();
        var bySchool = model.Parameter("bySchool", new LogNormal(0, 1), Dimension.ForGroups(groups));
        var before = model.Compile();
        var foreign = new Model().Parameter("x", new LogNormal(0, 1));
        foreach (var bad in new[] { 0, -1.0 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("logStandardDeviation", () => model.Parameter("x", new LogNormal(0, bad)));
            Assert.Throws<ArgumentOutOfRangeException>("alpha", () => model.Parameter("x", new Beta(bad, 1)));
            Assert.Throws<ArgumentOutOfRangeException>("beta", () => model.Parameter("x", new Beta(1, bad)));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => model.Parameter("x", new Beta(double.NaN, 1)));
        Assert.Throws<ArgumentNullException>("logMean", () => model.Parameter("x", new LogNormal(null!, 1)));
        Assert.Throws<ArgumentNullException>("logStandardDeviation", () => model.Parameter("x", new LogNormal(1, null!)));
        Assert.Throws<ArgumentNullException>("alpha", () => model.Parameter("x", new Beta(null!, 1)));
        Assert.Throws<ArgumentNullException>("beta", () => model.Parameter("x", new Beta(1, null!)));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new LogNormal(Expr.Constant([1, 2]), 1), s_site));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new Beta(1, Expr.Constant([1, 2])), s_site));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new LogNormal(foreign, 1)));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new Beta(foreign, 1)));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new LogNormal(0, bySchool), Dimension.ForGroups(others)));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new Beta(bySchool, 1), Dimension.ForGroups(others)));
        Assert.Throws<ArgumentException>(() => model.Parameter("bySchool", new Beta(1, 1)));

        var after = model.Compile();
        Assert.Equal(before.Parameters, after.Parameters);
        Assert.Equal(before.Evaluate([0.1, 0.2], new double[2]), after.Evaluate([0.1, 0.2], new double[2]));
        model.Parameter("x", new Beta(bySchool, 1), Dimension.ForGroups(groups));
        Assert.Equal(4, model.Compile().CoordinateCount);
    }

    [Fact]
    public void AnInputThatIsNotPositiveIsRejectedAtEachPosition()
    {
        var token = TestContext.Current.CancellationToken;
        Action<Model, Expr>[] declarations =
        [
            (model, x) => model.Parameter("y", new LogNormal(0, x), s_site),
            (model, x) => model.Parameter("y", new Beta(x, 1), s_site),
            (model, x) => model.Parameter("y", new Beta(1, x), s_site),
        ];
        foreach (var declare in declarations)
        {
            var model = new Model();
            declare(model, model.Parameter("input", new Normal(0, 1)));
            var target = model.Compile();
            var gradient = new double[4];
            foreach (var bad in new[] { 0, -1.0 })
            {
                Assert.Equal(double.NegativeInfinity, target.Evaluate([bad, 0, 0, 0], gradient));
                Assert.All(gradient, g => Assert.True(double.IsNaN(g)));
            }

            Assert.True(double.IsFinite(target.Evaluate([1, 0, 0, 0], gradient)));
            Assert.Throws<ArithmeticException>(() => model.SamplePrior(50, 3, token));
        }

        var custom = new Model();
        custom.AddLogDensity(Functions.LogGamma(custom.FreeParameter("z")));
        Assert.Equal(double.NegativeInfinity, custom.Compile().Evaluate([-0.5], new double[1]));
    }

    [Fact]
    public void OneExpressionCanSupplyBothShapesAndSeveralValuesAddUp()
    {
        var model = new Model();
        var shape = model.Parameter("shape", new LogNormal(0, 1));
        model.Parameter("x", new Beta(shape, shape), s_site);
        model.Parameter("y", new Beta(Expr.Constant([1, 2, 3]), shape), s_site);
        GraphTests.CheckGradient(model.Compile(), [0.4, -0.3, 0.8, 1.2, 0.1, -0.9, 0.5]);

        var separate = new Model();
        var same = separate.Parameter("shape", new LogNormal(0, 1));
        foreach (var i in new[] { 0, 1, 2 })
        {
            separate.Parameter($"x{i}", new Beta(same, same));
        }

        foreach (var i in new[] { 1, 2, 3 })
        {
            separate.Parameter($"y{i}", new Beta(i, same));
        }

        double[] point = [0.4, -0.3, 0.8, 1.2, 0.1, -0.9, 0.5];
        Assert.Equal(separate.Compile().Evaluate(point, new double[7]), model.Compile().Evaluate(point, new double[7]), 12);
    }

    [Fact]
    public void AScopeQualifiesTheNameAndPassesTheDimension()
    {
        var model = new Model();
        var scope = model.Scope("study");
        scope.Parameter("rate", new Beta(scope.Parameter("size", new LogNormal(0, 1)), 2), s_site);
        var blocks = model.Compile().Parameters;
        Assert.Equal(["study.size", "study.rate"], blocks.Select(b => b.Name));
        Assert.Same(s_site, blocks[1].Dimension);
    }

    // The distance of a mean from its known value, in standard deviations of one draw.
    private static double BetaError(Posterior fit, string name, int element, double alpha, double beta)
    {
        var total = alpha + beta;
        var sd = Math.Sqrt(alpha * beta / (total * total * (total + 1)));
        return Math.Abs(fit[name].Summary(element).Mean - (alpha / total)) / sd;
    }

    // Five standard errors on each side, from the known fourth central moment.
    internal static void CheckMoments(double[] draws, double mean, double variance, double fourth)
    {
        var center = draws.Average(x => x - mean);
        var spread = draws.Average(x => (x - mean) * (x - mean));
        Assert.InRange(Math.Abs(center), 0, 5 * Math.Sqrt(variance / draws.Length));
        Assert.InRange(Math.Abs(spread - variance), 0, 5 * Math.Sqrt((fourth - (variance * variance)) / draws.Length));
    }

    private static double NextNormal(IRandomSource rng, double mean, double sd) =>
        Math.FusedMultiplyAdd(sd, NormalDistribution.Standard.Sample(rng), mean);

    // Marsaglia and Tsang's method as published, in the order of values that bayesian/Sampling.md records.
    internal static double NextLogGamma(IRandomSource rng, double shape)
    {
        var d = (shape < 1 ? shape + 1 : shape) - (1.0 / 3);
        while (true)
        {
            var x = NormalDistribution.Standard.Sample(rng);
            var v = Math.Pow(1 + (x / Math.Sqrt(9 * d)), 3);
            var u = NextOpen(rng);
            if (v > 0 && Math.Log(u) < (0.5 * x * x) + d - (d * v) + (d * Math.Log(v)))
            {
                return Math.Log(d * v) + (shape < 1 ? Math.Log(NextOpen(rng)) / shape : 0);
            }
        }
    }

    private static double NextOpen(IRandomSource rng)
    {
        double u;
        do
        {
            u = rng.NextDouble();
        }
        while (u == 0);

        return u;
    }
}
