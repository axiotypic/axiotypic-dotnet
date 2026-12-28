// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.Regression;

public sealed class ParametricBootstrapTests
{
    private static RegressionSpec Example(Response response, Offset? offset = null)
    {
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("group", new double[] { 0, 0, 0, 1, 1, 1 }).Build();
        var link = response is GaussianResponse ? Link.Identity : response is BinomialResponse ? Link.Logit : Link.Log;
        return new RegressionSpec(design, response, link, offset);
    }

    [Fact]
    public void GaussianBootstrapMatchesTheExactNullFDistributionAndReplaysInParallel()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = Example(Response.Gaussian([1, 2, 3, 4, 5, 6]), Offset.Fixed([0, 0, 0, 2, 2, 2]));
        var full = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var small = GeneralizedLinearModel.FitGaussian(spec.Without(full.Schema.Term("group"))).GetFitOrThrow();
        var serial = ParametricBootstrapTest.Compare(small, full, 2048, 213, 1, token);
        var parallel = ParametricBootstrapTest.Compare(small, full, 2048, 213, 4, token);
        Assert.Equal(1.5, serial.Statistic, 12);
        Assert.Equal(0, serial.Failed);
        Assert.Equal(serial.Replicates.ToArray(), parallel.Replicates.ToArray());
        Assert.Equal((serial.Extreme + 1.0) / 2049, serial.PValue);
        var p = full.CompareNested(small).PValue;
        Assert.InRange(Math.Abs(serial.PValue - p), 0, 5 * Math.Sqrt(p * (1 - p) / 2048));
    }

    [Fact]
    public void NonTerminalReductionRetainsOriginalColumnsAndRespectsExposure()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("group", new double[] { 0, 0, 0, 1, 1, 1 })
            .Continuous("x", new double[] { 1, 2, 3, 1, 2, 3 }).Build();
        var spec = new RegressionSpec(design, Response.Poisson([11, 22, 12, 17, 27, 16]), Link.Log,
            Offset.LogExposure([1d, 2, 1, 1, 2, 1]));
        var reduced = spec.Without(design.Schema.Term("group"));
        var small = GeneralizedLinearModel.Fit(reduced, token).GetFitOrThrow();
        var full = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var test = ParametricBootstrapTest.Compare(small, full, 100, 318, cancellationToken: token);
        Assert.Equal(LikelihoodRatioTest.Compare(small, full).Statistic, test.Statistic);
        Assert.Equal(0, test.Failed);
        Assert.InRange(test.PValue, 1.0 / 101, 1);
        var replacement = reduced.WithResponse(spec.Response);
        Assert.Equal([0, 2], replacement.FullColumnIndices);
        Assert.Same(spec.Offset, replacement.Offset);
        Assert.Same(reduced.Design, replacement.Design);
        // Reconstruct the first replicate from its child stream, including the log exposure.
        var rng = new Philox(((UInt128)0x42535450 << 96) | 318, 0);
        var copy = Response.Poisson(small.FittedValues.ToArray().Select(rng.NextPoisson).ToArray());
        var a = GeneralizedLinearModel.Fit(reduced.WithResponse(copy), token).GetFitOrThrow();
        var b = GeneralizedLinearModel.Fit(spec.WithResponse(copy), token).GetFitOrThrow();
        Assert.Equal(LikelihoodRatioTest.Compare(a, b).Statistic, test.Replicates[0].Statistic);
    }

    [Fact]
    public void SeparationLeavesFailuresInPlaceAndBoundsTheTailProbability()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = Example(Response.Bernoulli([0, 1, 0, 1, 0, 1]));
        var full = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var small = GeneralizedLinearModel.Fit(spec.Without(full.Schema.Term("group")), token).GetFitOrThrow();
        var result = ParametricBootstrapTest.Compare(small, full, 512, 14,
            cancellationToken: token);
        // Each three-trial group is constant with probability 1/4. Both must vary for a finite fit.
        Assert.InRange(result.Failed, 170, 280);
        Assert.Equal(512, result.Replicates.Count);
        Assert.Contains(result.Replicates, r => r.FullStatus == FitStatus.Separated && !r.Succeeded);
        Assert.Equal(result.Replicates.Count(r => !r.Succeeded), result.Failed);
        Assert.True(double.IsNaN(result.PValue));
        Assert.Equal((result.Extreme + 1.0) / 513, result.LowerBound);
        Assert.Equal((result.Extreme + result.Failed + 1.0) / 513, result.UpperBound);
    }

    [Fact]
    public void GroupedTrialsAndTiesAreRetained()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = Example(Response.Binomial([8, 9, 10, 9, 10, 8], [16, 18, 20, 18, 20, 16]));
        var full = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var small = GeneralizedLinearModel.Fit(spec.Without(full.Schema.Term("group")), token).GetFitOrThrow();
        var result = ParametricBootstrapTest.Compare(small, full, 64, 114,
            cancellationToken: token);
        Assert.Equal(1, result.PValue);
        Assert.Equal(64, result.Extreme);

        // The first bootstrap data set has fixed, unequal trial counts and null p = 0.5.
        var rng = new Philox(((UInt128)0x42535450 << 96) | 114, 0);
        int[] trials = [16, 18, 20, 18, 20, 16];
        var successes = trials.Select(n => rng.NextBinomial(n, 0.5)).ToArray();
        var left = successes.Take(3).Sum();
        var right = successes.Skip(3).Sum();
        var common = (left + right) / 108.0;
        static double Gain(int hits, double p) =>
            hits * Math.Log(hits / (54 * p)) + (54 - hits) * Math.Log((54 - hits) / (54 * (1 - p)));
        var expected = 2 * (Gain(left, common) + Gain(right, common));
        Assert.Equal(expected, result.Replicates[0].Statistic, 10);
    }

    [Fact]
    public void DecimalsFarFromZeroKeepTheirTies()
    {
        // The null model has no predictor, so both tests simulate the same counts. A shift and a change of scale of the
        // predictor change no statistic, except by rounding.
        Response[] responses =
            [Response.Bernoulli([0, 0, 1, 1, 1, 1, 0, 1]), Response.Poisson([5, 2, 3, 0, 0, 1, 4, 4])];

        foreach (var response in responses)
        {
            var expected = Compare([0, 1, 2, 3, 0, 1, 2, 3], response);
            var actual = Compare(
                [1e6, 1_000_000.1, 1_000_000.2, 1_000_000.3, 1e6, 1_000_000.1, 1_000_000.2, 1_000_000.3], response);
            Assert.InRange(expected.Extreme, 1, 499);
            Assert.Equal(expected.Extreme, actual.Extreme);
        }

        static ParametricBootstrapTest Compare(double[] x, Response response)
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
            var spec = new RegressionSpec(design, response, response is BinomialResponse ? Link.Logit : Link.Log);
            var full = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            return ParametricBootstrapTest.Compare(small, full, 500, 3,
                cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    // Halekoh and Højsgaard (2014, https://doi.org/10.18637/jss.v059.i09) test the harvest and sowing times of a sugar beet
    // experiment. Section 3 prints the sums of squares, which fix both likelihoods because the plots are balanced. This response
    // has the same sums of squares. Sections 3.2 and 6 print the statistics, and the p-values from 1,000 simulated responses.
    [Theory]
    [InlineData("harvest", 12.914, 0.0380)]
    [InlineData("sow", 85.203, 0.000999)]
    public void SugarBeetExampleAgreesWithThePublishedMixedModelTest(string term, double statistic, double pValue)
    {
        const double block = 0.098 / 3;
        const double harvest = 0.289 / 3;
        const double wholePlots = 0.038 / 3;
        const double sow = 1.01;
        const double plots = 0.05;
        double[] blocks = [1, -1, 0];
        double[] pairs = [1, 0, -1];
        double[] times = [2, 1, 0, -1, -2];
        double[] errors = [1, -1, 0, 0, 0];
        var rows = Enumerable.Range(0, 30).Select(i => (Block: i / 10, Harvest: i / 5 % 2, Sow: i % 5)).ToArray();
        var y = rows.Select(r =>
        {
            var sign = r.Harvest == 0 ? 1 : -1;
            return 17 + blocks[r.Block] * Math.Sqrt(block / 20) + sign * Math.Sqrt(harvest / 30)
                + sign * pairs[r.Block] * Math.Sqrt(wholePlots / 20) + times[r.Sow] * Math.Sqrt(sow / 60)
                + sign * pairs[r.Block] * errors[r.Sow] * Math.Sqrt(plots / 8);
        }).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical("block", rows.Select(r => r.Block).ToArray(), [0, 1, 2], Coding.Treatment(0))
            .Categorical("sow", rows.Select(r => r.Sow).ToArray(), [0, 1, 2, 3, 4], Coding.Treatment(0))
            .Categorical("harvest", rows.Select(r => r.Harvest).ToArray(), [0, 1], Coding.Treatment(0)).Build();
        var plot = GroupIndex.Create(
            Series.Create(rows.Select(r => 2 * r.Block + r.Harvest).ToArray(), name: "plot"), [0, 1, 2, 3, 4, 5]);
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(plot, new DesignMatrixBuilder(rows.Length).Intercept().Build());
        const MixedModelMethod method = MixedModelMethod.MaximumLikelihood;
        var full = GeneralizedLinearMixedModel.Fit(spec, method).GetFitOrThrow();
        var small = GeneralizedLinearMixedModel.Fit(spec.Without(design.Schema.Term(term)), method).GetFitOrThrow();
        var test = ParametricBootstrapTest.Compare(small, full, 999, 5, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(statistic, test.Statistic, 0.0005);
        Assert.Equal(0, test.Failed);
        // Both p-values have random error, from 1,000 and from 999 responses.
        Assert.InRange(Math.Abs(test.PValue - pValue), 0, 3 * Math.Sqrt(2 * pValue * (1 - pValue) / 999));
    }

    [Fact]
    public void InvalidComparisonsAndCancellationReturnNoResult()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = Example(Response.Poisson([2, 1, 0, 1, 3, 1]));
        var full = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var small = GeneralizedLinearModel.Fit(spec.Without(full.Schema.Term("group")), token).GetFitOrThrow();
        Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.Compare(full, small, 10, 1, cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => ParametricBootstrapTest.Compare(small, full, 0, 1, cancellationToken: token));
        Assert.Throws<OperationCanceledException>(() => ParametricBootstrapTest.Compare(small, full, 10, 1,
            cancellationToken: new CancellationToken(true)));
        Assert.Throws<ArgumentException>(() => spec.WithResponse(Response.Gaussian([1, 2, 3, 4, 5, 6])));
    }
}
