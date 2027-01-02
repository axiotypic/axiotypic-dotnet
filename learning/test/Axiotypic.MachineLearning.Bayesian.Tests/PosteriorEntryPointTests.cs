// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Passes the same draws by block name and as a tensor.</summary>
public sealed class PosteriorEntryPointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Training() =>
    [
        ReadOnlySeries.Create([8d, 10, 12], name: "age"),
        ReadOnlySeries.Create([3, 5, 7], name: "hits"),
        ReadOnlySeries.Create([1d, 2, 4], name: "score"),
        ReadOnlySeries.Create([1d, 2, 3], name: "hours"),
    ];

    private static RegressionSpec Spec(Family family)
    {
        var terms = Formula.Intercept + Formula.Continuous<double>("age", Center.Mean);
        return family switch
        {
            Family.Gaussian => Formula.Gaussian("score").On(terms, offset: Formula.FixedOffset("hours")).Bind(Training()),
            Family.Poisson => Formula.Poisson("hits").On(terms, offset: Formula.LogExposure("hours")).Bind(Training()),
            _ => Formula.Binomial("hits", 10).On(terms).Bind(Training()),
        };
    }

    private static Posterior Sample(RegressionSpec spec, int draws)
    {
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        if (spec.Response.Family == Family.Gaussian)
        {
            model.Observe("outcome", spec, beta, 1);
        }
        else
        {
            model.Observe("outcome", spec, beta);
        }

        return model.Sample(new NutsOptions(42) { Chains = 2, Warmup = 40, Draws = draws }, cancellationToken: Token);
    }

    private static Tensor<double> Copy(ParameterDraws source)
    {
        var block = source["beta"];
        var draws = Tensor.CreateFromShape<double>([source.Chains, source.Draws, block.Length]);
        block.CopyDrawsTo(draws.AsTensorSpan());
        return draws;
    }

    [Theory]
    [InlineData(1, 7)]
    [InlineData(3, 2)]
    [InlineData(4, 4)]
    public void TheSameDrawsAndTrialCountsGiveTheSameExplanation(int queries, int draws)
    {
        var spec = Spec(Family.Binomial);
        var source = Sample(spec, draws).Reweight(draw => Math.Log(1 + draw.Chain + 2 * draw.Draw),
            smooth: false, cancellationToken: Token);
        var ages = Enumerable.Range(0, queries).Select(i => 9d + 2 * i).ToArray();
        var trials = Enumerable.Range(0, queries).Select(i => 5 + 15 * i).ToArray();
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create(ages, name: "age")];
        var named = PosteriorShap.Exact(spec, source, coefficientBlockName: "beta", reference: Training(), rows: rows,
            scale: PredictionScale.ExpectedSuccesses, trials: trials, cancellationToken: Token);
        var supplied = PosteriorShap.ExactFromCoefficients(spec, coefficients: Copy(source), reference: Training(),
            rows: rows, scale: PredictionScale.ExpectedSuccesses,
            weights: Tensor.Create(source.Weights(), [source.Chains, source.Draws]), trials: trials, cancellationToken: Token);

        double[] raw = [.. from c in Enumerable.Range(0, 2) from d in Enumerable.Range(0, draws) select 1d + c + 2 * d];
        for (var c = 0; c < 2; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                // One weight covers every query in the draw. One trial count covers every draw of the query.
                Assert.Equal(raw[c * draws + d] / raw.Sum(), named.Weights[c, d], 1e-14);
                Assert.Equal(named.Weights[c, d], supplied.Weights[c, d], 1e-14);
                var joint = source.GetDraw(c, d);
                double Successes(double age, int count) =>
                    count / (1 + Math.Exp(-(joint["beta", 0] + joint["beta", 1] * (age - 10))));

                for (var row = 0; row < queries; row++)
                {
                    var start = new[] { 8d, 10, 12 }.Average(age => Successes(age, trials[row]));
                    var prediction = Successes(ages[row], trials[row]);
                    Assert.Equal(start, named.BaseValues[c, d, row], 1e-12);
                    Assert.Equal(prediction, named.Predictions[c, d, row], 1e-12);
                    Assert.Equal(prediction - start, named.Values[c, d, row, 0], 1e-12);
                    Assert.Equal(named.BaseValues[c, d, row], supplied.BaseValues[c, d, row]);
                    Assert.Equal(named.Predictions[c, d, row], supplied.Predictions[c, d, row]);
                    Assert.Equal(named.Values[c, d, row, 0], supplied.Values[c, d, row, 0]);
                }
            }
        }

        for (var row = 0; row < queries; row++)
        {
            Assert.Equal(named.SummarizeContribution(row, 0).Mean, supplied.SummarizeContribution(row, 0).Mean, 1e-12);
        }
    }

    // Two queries and three draws in each chain, so an array with one value per draw has the wrong length.
    [Theory]
    [InlineData("trials", Family.Binomial, PredictionScale.ExpectedSuccesses, null, null, null)]
    [InlineData("trials", Family.Binomial, PredictionScale.ExpectedSuccesses, null, null, new[] { 5, 5, 5 })]
    [InlineData("trials", Family.Binomial, PredictionScale.ExpectedSuccesses, null, null, new[] { 5, -1 })]
    [InlineData("trials", Family.Binomial, PredictionScale.Probability, null, null, new[] { 5, 5 })]
    [InlineData("offsets", Family.Binomial, PredictionScale.Probability, new[] { 1d, 1 }, null, null)]
    [InlineData("exposure", Family.Binomial, PredictionScale.Probability, null, new[] { 1d, 1 }, null)]
    [InlineData("scale", Family.Binomial, PredictionScale.Rate, null, null, null)]
    [InlineData("offsets", Family.Gaussian, PredictionScale.Mean, null, null, null)]
    [InlineData("offsets", Family.Gaussian, PredictionScale.Mean, new[] { 1d, 1, 1 }, null, null)]
    [InlineData("offsets", Family.Gaussian, PredictionScale.Mean, new[] { 1d, double.NaN }, null, null)]
    [InlineData("trials", Family.Gaussian, PredictionScale.Mean, new[] { 1d, 1 }, null, new[] { 5, 5 })]
    [InlineData("scale", Family.Gaussian, PredictionScale.Probability, new[] { 1d, 1 }, null, null)]
    [InlineData("exposure", Family.Poisson, PredictionScale.ExpectedCount, null, null, null)]
    [InlineData("exposure", Family.Poisson, PredictionScale.Rate, null, null, null)]
    [InlineData("exposure", Family.Poisson, PredictionScale.Rate, null, new[] { 1d, 1, 1 }, null)]
    [InlineData("exposure", Family.Poisson, PredictionScale.Rate, null, new[] { 1d, 0 }, null)]
    [InlineData("offsets", Family.Poisson, PredictionScale.Rate, new[] { 1d, 1 }, new[] { 1d, 1 }, null)]
    [InlineData("scale", Family.Poisson, PredictionScale.Mean, null, new[] { 1d, 1 }, null)]
    public void AnInvalidMeasurementNamesTheSameArgumentInBothMethods(string argument, Family family,
        PredictionScale scale, double[]? offsets, double[]? exposure, int[]? trials)
    {
        var spec = Spec(family);
        var source = Sample(spec, 3);
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([9d, 11], name: "age")];
        Assert.Throws<ArgumentException>(argument, () => PosteriorShap.Exact(spec, source, "beta", Training(), rows,
            scale, offsets, exposure, trials, cancellationToken: Token));
        Assert.Throws<ArgumentException>(argument, () => PosteriorShap.ExactFromCoefficients(spec, Copy(source),
            Training(), rows, scale, null, offsets, exposure, trials, cancellationToken: Token));
    }

    [Fact]
    public void AnInvalidBlockOrTensorNamesItsOwnArgument()
    {
        var spec = Spec(Family.Binomial);
        var source = Sample(spec, 3);
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([9d, 11], name: "age")];
        PosteriorShapResult Named(RegressionSpec bound, string name) =>
            PosteriorShap.Exact(bound, source, name, Training(), rows, PredictionScale.Probability, cancellationToken: Token);
        PosteriorShapResult Supplied(Tensor<double> draws, Tensor<double>? weights = null) =>
            PosteriorShap.ExactFromCoefficients(spec, draws, Training(), rows, PredictionScale.Probability, weights,
                cancellationToken: Token);

        Assert.Throws<ArgumentNullException>("coefficientBlockName", () => Named(spec, null!));
        Assert.Throws<ArgumentException>("coefficientBlockName", () => Named(spec, " "));
        Assert.Throws<ArgumentException>("coefficientBlockName", () => Named(Spec(Family.Binomial), "beta"));
        Assert.Throws<KeyNotFoundException>(() => Named(spec, "gamma"));
        Assert.Throws<ArgumentNullException>("coefficients", () => Supplied(null!));
        Assert.Throws<ArgumentException>("coefficients", () => Supplied(Tensor.Create<double>([1, 2, 3], [1, 1, 3])));
        // One weight per query is not one weight per draw.
        Assert.Throws<ArgumentException>("weights", () => Supplied(Copy(source), Tensor.Create<double>([1, 1], [1, 2])));
        var invalid = Copy(source);
        invalid[0, 0, 0] = double.NaN;
        Assert.Throws<ArgumentException>("coefficients", () => Supplied(invalid));
    }
}
