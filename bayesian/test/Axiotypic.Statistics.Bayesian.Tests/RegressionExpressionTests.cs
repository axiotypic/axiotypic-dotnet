// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Bayesian;

public sealed class RegressionExpressionTests
{
    [Fact]
    public void NumericalAndSymbolicMeansAndStackedContrastsAgree()
    {
        var spec = Example();
        var schema = spec.Design.Schema;
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, -2], name: "x")];
        var rows = schema.Transform(frame);
        var offset = Offset.Fixed([-1d, 3]);
        var contrast = Contrast.Stack(Contrast.Difference(rows, 0, 1), Contrast.ForColumn(schema.Columns[0]));
        var values = schema.BindCoefficients([1, 2]);
        Assert.Equal([4, 0], spec.PredictMean(rows, values, offset));
        Assert.Equal([8, 1], contrast.Evaluate(values));

        var model = new Model();
        var beta = model.Coefficients("beta", schema, new Normal(0, 1));
        var eta = spec.LinearPredictor(rows, beta, offset);
        Assert.Same(eta, spec.InverseLink(eta));
        var predictions = spec.PredictMean(rows, beta, offset);
        var restrictions = contrast.Evaluate(beta);
        model.AddLogDensity(Functions.Sum(predictions * restrictions));
        var gradient = new double[2];
        var density = model.Compile().Evaluate(values.AsReadOnlySpan(), gradient);

        // (a + 2b - 1) * 4b + (a - 2b + 3) * a plus the two standard normal log priors.
        Assert.Equal(32 - 2.5 - Math.Log(2 * Math.PI), density, 12);
        Assert.Equal([8, 28], gradient);
    }

    [Fact]
    public void BinomialTrialsScaleTheExpectedCountButLeaveTheLogOddsAndProbabilityAlone()
    {
        var token = TestContext.Current.CancellationToken;
        var baseline = Math.Log(3d / 7);
        var design = new DesignMatrixBuilder().Continuous<double>("dose", [0, 0, 1]).Build();
        var response = Response.Binomial([6, 1, 4], [20, 5, 10]);
        var offset = Offset.Fixed([baseline, baseline, baseline]);
        var spec = new RegressionSpec(design, response, Link.Logit, offset);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var eta = model.Deterministic("eta", spec.LinearPredictor(beta));
        var p = model.Deterministic("p", spec.InverseLink(eta));
        model.Deterministic("change", Functions.Gather(p, [2]) - Functions.Gather(p, [0]));
        model.Deterministic("direct", spec.PredictMean(beta));
        model.Observe("y", spec, beta);

        var draws = model.SamplePrior(16, 42, token);
        var expected = model.PredictExpectedResponse(draws, token)["y"];
        var counts = model.Simulate(draws, 43, token)["y"];
        for (var d = 0; d < draws.Draws; d++)
        {
            var draw = draws.GetDraw(0, d);
            var coefficients = design.Schema.BindCoefficients([draw["beta"]]);
            var numeric = spec.PredictMean(coefficients);
            var logOdds = spec.LinearPredictor(coefficients);
            for (var row = 0; row < 3; row++)
            {
                Assert.Equal(logOdds[row], draw["eta", row], 1e-12);
                Assert.Equal(spec.InverseLink(logOdds[row]), draw["p", row], 1e-12);
                Assert.Equal(numeric[row], draw["p", row], 1e-12);
                Assert.Equal(numeric[row], draw["direct", row], 1e-12);
                var count = counts.ChainValues(0)[d, row];
                Assert.InRange(count, 0d, response.Trials[row]);
                Assert.Equal(Math.Floor(count), count);
            }

            // At zero dose only the fixed log odds enter the predictor.
            for (var row = 0; row < 2; row++)
            {
                Assert.Equal(-0.8472978603872037, draw["eta", row], 1e-12);
                Assert.Equal(0.3, draw["p", row], 1e-12);
            }

            Assert.Equal(6d, expected.ChainValues(0)[d, 0], 1e-12);
            Assert.Equal(1.5, expected.ChainValues(0)[d, 1], 1e-12);
            var odds = 3d / 7 * Math.Exp(draw["beta"]);
            var treated = odds / (1 + odds);
            Assert.Equal(baseline + draw["beta"], draw["eta", 2], 1e-12);
            Assert.Equal(treated - 0.3, draw["change"], 1e-12);
            Assert.Equal(10 * treated, expected.ChainValues(0)[d, 2], 1e-12);
        }

        Assert.True(counts.Draws(0).Distinct().Count() > 1);
        Assert.True(counts.Draws(1).Distinct().Count() > 1);
    }

    [Fact]
    public void ThePredictorRetainsFiniteLogOddsWhenTheProbabilityRoundsToAnEndpoint()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("x", [0, 0]).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([0, 1]), Link.Logit);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var eta = model.Deterministic("eta", spec.LinearPredictor(beta, Expr.Constant([-1000d, 1000])));
        var p = model.Deterministic("p", spec.InverseLink(eta));
        model.Deterministic("logP", Functions.Log(p));

        var draw = model.SamplePrior(1, 42, TestContext.Current.CancellationToken).GetDraw(0, 0);
        Assert.Equal(-1000, draw["eta", 0]);
        Assert.Equal(1000, draw["eta", 1]);
        Assert.Equal(0, draw["p", 0]);
        Assert.Equal(1, draw["p", 1]);
        Assert.Equal(-1000, draw["logP", 0]);
    }

    [Fact]
    public void TheLogLinkIncludesExposureWhileALogNormalMeanAlsoDependsOnScale()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson([1, 2]), Link.Log, Offset.LogExposure([2d, 4]));
        var rows = design.Schema.Transform(2);
        var exposure = Offset.LogExposure([3d, 5]);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 0.25));
        var eta = model.Deterministic("eta", spec.LinearPredictor(rows, beta, exposure));
        model.Deterministic("lambda", spec.InverseLink(eta));
        model.Deterministic("direct", spec.PredictMean(rows, beta, exposure));
        model.Outcome("events", spec, rows, beta, exposure);
        model.Outcome("duration", new LogNormal(eta, 0.5), 2);

        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(16, 42, token);
        var predictions = model.PredictExpectedResponse(draws, token);
        for (var d = 0; d < draws.Draws; d++)
        {
            var b = draws.GetDraw(0, d)["beta"];
            var numeric = spec.PredictMean(rows, design.Schema.BindCoefficients([b]), exposure);
            var result = predictions.GetDraw(0, d);
            for (var row = 0; row < 2; row++)
            {
                var time = row == 0 ? 3 : 5;
                var mean = time * Math.Exp(b);
                Assert.Equal(b + Math.Log(time), result["eta", row], 1e-12);
                Assert.Equal(mean, numeric[row], 1e-12);
                Assert.Equal(mean, result["lambda", row], 1e-12);
                Assert.Equal(mean, result["direct", row], 1e-12);
                Assert.Equal(mean, result["events", row], 1e-12);
                Assert.Equal(mean * Math.Exp(0.125), result["duration", row], 1e-12);
            }
        }
    }

    [Fact]
    public void ATrainingOffsetAndRowDeviationsEnterTheLikelihoodExactlyOnce()
    {
        var spec = Example();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        model.Observe("y", spec, beta, sigma, additionalPredictor: Expr.Constant([1, -1, 0]));
        var gradient = new double[3];
        var actual = model.Compile().Evaluate([1, 2, 0], gradient);

        // Effective y = [0, 5, 4]. Residuals = [1, 4, 1]. For log sigma the prior
        // and Jacobian derivatives cancel at sigma = 1, leaving 18 - 3.
        Assert.Equal((-3 * Math.Log(2 * Math.PI)) + Math.Log(2) - 12, actual, 12);
        Assert.Equal([5, -2, 15], gradient);
    }

    [Fact]
    public void SchemaAndMissingValueChecksHappenBeforeRegisteringTheLikelihood()
    {
        var spec = Example();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var other = Example();
        Assert.Throws<ArgumentException>(() => other.PredictMean(beta));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta));
        Assert.Throws<ArgumentException>("coefficients", () => other.LinearPredictor(beta));
        Assert.Throws<ArgumentException>("offset", () => spec.LinearPredictor(spec.Design, beta));
        Assert.Throws<ArgumentNullException>("coefficients", () => spec.LinearPredictor((CoefficientExpr)null!));
        Assert.Throws<ArgumentNullException>("linearPredictor", () => spec.InverseLink(null!));
        Assert.Throws<ArgumentException>(() => Contrast.ForTerm(other.Design.Schema.Terms[1]).Evaluate(beta));
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, 1, Expr.Constant([1, 2])));
        var missing = new RegressionSpec(spec.Design, Response.Gaussian([1d, double.NaN, 2]), Link.Identity);
        var error = Assert.Throws<ArgumentException>(() => model.Observe("y", missing, beta, 1));
        Assert.Contains("'response' at row 1", error.Message, StringComparison.Ordinal);
        var offsets = Offset.Fixed([1d, 0, double.NaN]);
        Assert.Throws<ArgumentException>("offset", () => spec.LinearPredictor(spec.Design, beta, offsets));
        error = Assert.Throws<ArgumentException>(() => spec.PredictMean(spec.Design, beta, offsets));
        Assert.Contains("'offset' at row 2", error.Message, StringComparison.Ordinal);

        model.Observe("y", spec, beta, 1);
        var gradient = new double[2];
        model.Compile().Evaluate(GaussianExample.PosteriorMean, gradient);
        Assert.Equal([0, 0], gradient);
    }

    private static RegressionSpec Example()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        return new RegressionSpec(design, Response.Gaussian([2d, 3, 6]), Link.Identity, Offset.Fixed([1d, -1, 2]));
    }
}
