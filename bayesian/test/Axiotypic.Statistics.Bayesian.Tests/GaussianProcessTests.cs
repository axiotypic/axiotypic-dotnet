// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GaussianProcessTests
{
    private static double Scale => 1 / Math.Sqrt(2 * Math.Log(2));

    [Fact]
    public void ALengthScaleDerivativeSurvivesAnUnderflowingCorrelation()
    {
        const double Scale = 1e-240;
        var node = new GaussianProcessNode("f", [0, 9e-238], GaussianProcessKernel.Exponential, 0, latent: true);
        double[] x = [1, 0];
        double[] parameters = [Scale, 1e300];
        var work = new double[node.WorkspaceLength];
        var output = new double[2];
        node.Forward(x, parameters, work, output);
        var dp = new double[2];
        node.Reverse(x, parameters, work, [0, 1], new double[node.WorkspaceLength], new double[2], dp);

        var expected = 900 * output[1] / Scale;
        Assert.InRange(expected, 122.80, 122.81);
        Assert.Equal(expected, dp[0], expected * 1e-13);

        const double Step = Scale * 1e-8;
        node.Forward(x, [Scale + Step, parameters[1]], work, output);
        var above = output[1];
        node.Forward(x, [Scale - Step, parameters[1]], work, output);
        var difference = (above - output[1]) / (2 * Step);
        Assert.Equal(difference, dp[0], expected * 1e-7);
    }

    [Fact]
    public void AVarianceDerivativeSurvivesAnUnderflowingCorrelation()
    {
        var node = new GaussianProcessNode("f", [0, 800], GaussianProcessKernel.Exponential, 0, latent: true);
        double[] x = [1, 0];
        double[] parameters = [1, 1e-200];
        var work = new double[node.WorkspaceLength];
        var output = new double[2];
        node.Forward(x, parameters, work, output);
        var dp = new double[2];
        node.Reverse(x, parameters, work, [0, 1], new double[node.WorkspaceLength], new double[2], dp);

        Assert.Equal(0, output[1]);
        var half = Math.Exp(-400);
        var expected = half * (half / Math.Sqrt(parameters[1]));
        Assert.Equal(expected, dp[1], expected * 1e-14);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0.25, -0.5)]
    public void ALargeFiniteLogLikelihoodHasFiniteDerivatives(double variance, double weight)
    {
        var node = new GaussianProcessNode("f", [0], GaussianProcessKernel.Exponential, 0, latent: false);
        double[] x = [1.5e154 * variance];
        double[] parameters = [1, variance, 0];
        var work = new double[node.WorkspaceLength];
        var output = new double[1];
        node.Forward(x, parameters, work, output);
        var dx = new double[1];
        var dp = new double[3];
        node.Reverse(x, parameters, work, [weight], new double[node.WorkspaceLength], dx, dp);

        // For one observation the score is (alpha² - 1 / variance) / 2.
        // The second term is too small to affect this result.
        var alpha = x[0] / variance;
        var score = 0.5 * alpha * alpha;
        Assert.Equal(-variance * score, output[0]);
        Assert.Equal(-weight * alpha, dx[0]);
        Assert.Equal<double[]>([0, weight * score, weight * score], dp);
    }

    [Theory]
    [InlineData(4e-309, 1)]
    [InlineData(0.5, 1.5e308)]
    public void TheDiagonalScoreIncludesTheHalfBeforeRestoringItsScale(double variance, double weight)
    {
        var node = new GaussianProcessNode("f", [0], GaussianProcessKernel.Exponential, 0, latent: false);
        double[] parameters = [1, variance, 0];
        var work = new double[node.WorkspaceLength];
        var output = new double[1];
        node.Forward([0], parameters, work, output);
        Assert.True(double.IsFinite(output[0]));
        var dp = new double[3];
        node.Reverse([0], parameters, work, [weight], new double[node.WorkspaceLength], new double[1], dp);

        var expected = -0.5 * weight / variance;
        Assert.Equal(0, dp[0]);
        Assert.Equal(expected, dp[1], Math.Abs(expected) * 1e-14);
        Assert.Equal(dp[1], dp[2]);
    }

    [Fact]
    public void AScaledMarginalScorePreservesOffDiagonalContributions()
    {
        // Across a block boundary the first and last points are correlated.
        // At this magnitude only the quadratic part of the score affects the result.
        var node = new GaussianProcessNode("f", [0, 50, 100, 150, 1], GaussianProcessKernel.Exponential, 0, latent: false);
        double[] parameters = [1, 1, 0];
        double[] Gradient(double residual)
        {
            double[] x = [residual, 0, 0, 0, 0];
            var work = new double[node.WorkspaceLength];
            var output = new double[1];
            node.Forward(x, parameters, work, output);
            Assert.True(double.IsFinite(output[0]));
            var dp = new double[3];
            node.Reverse(x, parameters, work, [1], new double[node.WorkspaceLength], new double[x.Length], dp);
            return dp;
        }

        var large = Gradient(1.35e154);
        var smaller = Gradient(Math.ScaleB(1.35e154, -10));
        for (var i = 0; i < large.Length; i++)
        {
            Assert.True(double.IsFinite(large[i]));
            Assert.NotEqual(0, large[i]);
            Assert.Equal(Math.ScaleB(smaller[i], 20), large[i]);
        }
    }

    [Fact]
    public void OnlyJointPredictionsProvideCovarianceAndSamples()
    {
        var fit = GaussianProcess.Condition([0, 1], [1, -1], Scale, 1, 0.5);
        double[] query = [0, 1];
        foreach (var marginal in new[] { fit.PredictLatent(query), fit.PredictObservations(query) })
        {
            Assert.False(marginal.HasCovariance);
            Assert.Throws<InvalidOperationException>(() => marginal.Covariance[0, 0]);
            Assert.Throws<InvalidOperationException>(() => marginal.Sample(new Philox(81)));
        }

        foreach (var joint in new[] { fit.PredictJointLatent(query), fit.PredictJointObservations(query) })
        {
            Assert.True(joint.HasCovariance);
            Assert.Equal(joint.Variance[0], joint.Covariance[0, 0]);
            Assert.Equal(query.Length, joint.Sample(new Philox(81)).Length);
        }
    }

    [Fact]
    public void BothSignsOfZeroReferToTheSameTrainingPoint()
    {
        double[] inputs = [1, -0.0, 0.0, 1];
        var model = new Model();
        var curve = model.GaussianProcess("trend", inputs, 1, 1);
        model.Deterministic("pair", curve.At([0.0, -0.0]));
        var draws = model.SamplePrior(4, 23, TestContext.Current.CancellationToken);
        Assert.Equal(2, draws["trend.z"].Length);
        Assert.Equal(draws["trend"].Draws(1), draws["pair"].Draws(0));
        Assert.Equal(draws["trend"].Draws(2), draws["pair"].Draws(1));
        Assert.Throws<ArgumentException>("inputs", () => GaussianProcess.Condition([0.0, -0.0], [1, 1], 1, 1, 0));
        Assert.Throws<ArgumentException>("inputs", () => model.ObserveGaussianProcess("y", [0.0, -0.0], [1, 1], 1, 1, 0));
    }

    [Fact]
    public void ATrainingPointBetweenNewQueriesKeepsBothCrossCovariances()
    {
        // With one noisy training point, the covariance correction is k(x, 0) k(0, y) / 1.5.
        var fit = GaussianProcess.Condition([0], [1], Scale, 1, 0.5);
        var ordinary = fit.PredictJointLatent([-1, 1]);
        var mixed = fit.PredictJointLatent([-1, 0, 1, 0]);
        const double Tolerance = 1e-15;
        Assert.Equal(1.0 / 16 - 0.25 / 1.5, ordinary.Covariance[0, 1], Tolerance);
        Assert.Equal(ordinary.Covariance[0, 1], mixed.Covariance[0, 2]);
        Assert.Equal(1.0 / 6, mixed.Covariance[0, 1], Tolerance);
        Assert.Equal(mixed.Covariance[0, 1], mixed.Covariance[1, 2]);
        Assert.Equal(mixed.Variance[1], mixed.Covariance[1, 3]);
    }

    [Fact]
    public void TwoPointConditioningSeparatesNoiseAndJitter()
    {
        double[] x = [0, 1];
        double[] y = [1, -1];
        var fit = GaussianProcess.Condition(x, y, Scale, 1, 0.5);
        x[1] = 10;
        y[0] = 50;
        double[] query = [0, 1];
        Assert.Equal(-1 - Math.Log(2) / 2 - Math.Log(2 * Math.PI), fit.LogMarginalLikelihood, 12);
        Assert.Equal(0.5, fit.Predict(query)[0], 12);
        var latent = fit.PredictJointLatent(query);
        var noisy = fit.PredictJointObservations(query);
        Assert.Equal(-0.5, latent.Mean[1], 12);
        Assert.Equal(5.0 / 16, latent.Variance[1], 12);
        Assert.Equal(1.0 / 16, latent.Covariance[0, 1], 12);
        Assert.Equal(13.0 / 16, noisy.Covariance[0, 0], 12);
        Assert.Equal(latent.Covariance[0, 1], noisy.Covariance[0, 1]);
        var stabilized = GaussianProcess.Condition(query, [1, -1], Scale, 1, 0.125, jitter: 0.375);
        Assert.Equal(0.375, stabilized.Jitter);
        Assert.Equal(fit.LogMarginalLikelihood, stabilized.LogMarginalLikelihood);
        Assert.Equal(7.0 / 16, stabilized.PredictObservations(query).Variance[0], 12);
    }

    // scikit-learn 1.10.0 GaussianProcessRegressor(1.4 * kernel, alpha=0.15, optimizer=None)
    // fitted to y - 0.3. predict(return_cov=True) and log_marginal_likelihood
    // with eval_gradient=True give the latent moments and log-parameter scores.
    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential, -6.341206827019578, -0.405866806776411,
        0.0671481866538464, 0.0244880711458996, -0.836622448351177, 0.526973429930987)]
    [InlineData(GaussianProcessKernel.Matern32, -6.408173752103506, -0.249716737271378,
        0.0691348652455135, 0.0035676573209097, -0.919920029516052, 0.260193915258807)]
    [InlineData(GaussianProcessKernel.Matern52, -6.386711143641575, -0.315824663196719,
        0.0685756699979745, 0.0116867606094188, -0.893939883266201, 0.327341424188736)]
    [InlineData(GaussianProcessKernel.Exponential, -6.4666298703159, -0.06299401471247135,
        0.07022467431633683, 0.0003717533608908752, -0.9737042431898766, 0.10182165774198237)]
    public void ConditioningAndMarginalScoresMatchReference(GaussianProcessKernel kernel, double likelihood,
        double prediction, double variance, double cross, double varianceScore, double scaleScore)
    {
        double[] x = [-1.5, -0.2, 0.4, 0.4, 2];
        double[] y = [0.2, -0.5, 0.8, 0.1, 1.7];
        double[] q = [-0.7, 0.4, 1.5];
        var fit = GaussianProcess.Condition(x, y, 0.8, 1.4, 0.15, 0.3, kernel);
        var joint = fit.PredictJointLatent(q);
        Assert.Equal(likelihood, fit.LogMarginalLikelihood, 11);
        Assert.Equal(prediction, joint.Mean[0], 11);
        Assert.Equal(variance, joint.Variance[1], 11);
        Assert.Equal(cross, joint.Covariance[0, 2], 11);
        Assert.Equal(joint.Covariance[0, 2], joint.Covariance[2, 0]);
        Assert.Equal(joint.Variance.ToArray(), fit.PredictLatent(q).Variance.ToArray());
        Assert.Equal(joint.Mean.ToArray(), fit.Predict(q));

        var model = new Model();
        var length = Functions.Exp(model.FreeParameter("logLength"));
        var magnitude = Functions.Exp(model.FreeParameter("logVariance"));
        var noise = model.FreeParameter("noise");
        var mean = model.FreeParameter("mean");
        model.ObserveGaussianProcess("y", x, y, length, magnitude, noise, mean, kernel);
        var compiled = model.Compile();
        x[0] = y[1] = double.NaN;
        double[] point = [Math.Log(0.8), Math.Log(1.4), 0.15, 0.3];
        var gradient = new double[point.Length];
        Assert.Equal(likelihood, compiled.Evaluate(point, gradient), 11);
        Assert.Equal(scaleScore, gradient[0], 11);
        Assert.Equal(varianceScore, gradient[1], 11);
        GraphTests.CheckGradient(compiled, point, 2e-7);
        point[2] = 0;
        Assert.Equal(double.NegativeInfinity, compiled.Evaluate(point, gradient));
        Assert.All(gradient, value => Assert.True(double.IsNaN(value)));
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
    [InlineData(GaussianProcessKernel.Exponential)]
    public void LatentCurveSharesPointsAndDifferentiatesThroughCholesky(GaussianProcessKernel kernel)
    {
        var model = new Model();
        var length = model.Parameter("length", new HalfNormal(1));
        var variance = model.Parameter("variance", new HalfNormal(2));
        var curve = model.GaussianProcess("f", [2, 0, 2, 0.5], length, variance, kernel, jitter: 1e-6);
        var selected = curve.At([0.5, 2, 2, 0]);
        model.Observe("y", new Normal(selected, 0.6), [0.5, 1, 1.5, 0]);
        model.Deterministic("selected", selected);
        Assert.Throws<ArgumentException>("inputs", () => curve.At([1]));
        Assert.Throws<ArgumentException>("inputs", () => curve.At([]));
        Assert.Throws<ArgumentException>("inputs", () => curve.At<int>([]));
        var graph = model.Compile();
        Assert.Equal(5, graph.CoordinateCount);
        GraphTests.CheckGradient(graph, [-0.1, 0.2, -1.2, 0.7, 0.45], 2e-7);
        var prior = graph.SamplePrior(6, 123, TestContext.Current.CancellationToken);
        Assert.Equal(prior["f"].Draws(0), prior["f"].Draws(2));
        Assert.Equal(prior["f"].Draws(3), prior["selected"].Draws(0));
        Assert.Equal(prior["f"].Draws(0), prior["selected"].Draws(2));
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
    [InlineData(GaussianProcessKernel.Exponential)]
    public void GradientsOfALongCurveMatchFiniteDifferences(GaussianProcessKernel kernel)
    {
        // Rows of 16 or more values use vector instructions. Twenty points give rows on both sides of that length.
        const int Points = 20;
        var x = Enumerable.Range(0, Points).Select(i => 0.11 * i).ToArray();
        var y = x.Select(Math.Sin).ToArray();
        var marginal = new Model();
        marginal.ObserveGaussianProcess("y", x, y, Functions.Exp(marginal.FreeParameter("logLength")),
            Functions.Exp(marginal.FreeParameter("logVariance")), marginal.FreeParameter("noise"), marginal.FreeParameter("mean"), kernel);
        GraphTests.CheckGradient(marginal.Compile(), [Math.Log(0.8), Math.Log(1.4), 0.15, 0.3], 2e-7);

        // Points further apart keep the covariance of a curve without noise away from a singular matrix.
        x = [.. Enumerable.Range(0, Points).Select(i => (double)i)];
        var latent = new Model();
        var curve = latent.GaussianProcess("f", x, latent.Parameter("length", new HalfNormal(1)),
            latent.Parameter("variance", new HalfNormal(2)), kernel, jitter: 1e-6);
        latent.Observe("y", new Normal(curve.At(x), 0.6), y);
        double[] point = [-0.1, 0.2, .. x.Select(Math.Cos)];
        GraphTests.CheckGradient(latent.Compile(), point, 2e-7);
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
    [InlineData(GaussianProcessKernel.Exponential)]
    public void DerivativesHaveTheBitsOfThePlainRecurrence(GaussianProcessKernel kernel)
    {
        // The lengths give every size of the first block and vectors with every remainder.
        var random = new Philox(29);
        foreach (var points in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 14, 19, 37 })
        {
            foreach (var latent in new[] { true, false })
            {
                // The last point is so far from the others that its correlations round to zero.
                double[] inputs = [.. Enumerable.Range(1, points)
                    .Select(i => i == points ? 1e4 : 0.7 * i + random.NextDouble())];
                double[] parameters = latent ? [1.3, 0.8] : [1.3, 0.8, 0.2];
                double[] x = [.. inputs.Select(_ => random.NextDouble() - 0.5)];
                double[] upstream = [.. Enumerable.Range(0, latent ? points : 1).Select(_ => random.NextDouble() - 0.3)];
                var node = new GaussianProcessNode("f", inputs, kernel, 1e-6, latent);
                var work = new double[node.WorkspaceLength];
                node.Forward(x, parameters, work, new double[upstream.Length]);
                var (dx, dp) = (new double[points], new double[parameters.Length]);
                node.Reverse(x, parameters, work, upstream, new double[node.WorkspaceLength], dx, dp);

                double[][] lower = [.. work[..(points * points)].Chunk(points)];
                var (values, factor) = CurveDerivatives(lower, x, upstream, work[^points..], latent);
                Assert.Equal(values, dx);
                Assert.Equal(ParameterDerivatives(lower, factor, inputs, kernel, parameters), dp);
            }
        }
    }

    // The derivatives for the values of the curve or the residuals, and for each element of the factor.
    private static (double[] Values, double[][] Factor) CurveDerivatives(double[][] lower, double[] x, double[] upstream,
        double[] whitened, bool latent)
    {
        var n = x.Length;
        var solution = whitened.ToArray();
        for (var i = n - 1; i >= 0; i--)
        {
            solution[i] /= lower[i][i];
            for (var j = 0; j < i; j++)
            {
                solution[j] = Math.FusedMultiplyAdd(lower[i][j], -solution[i], solution[j]);
            }
        }

        var values = new double[n];
        double[][] factor = [.. lower.Select(row => new double[n])];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                values[j] += latent ? lower[i][j] * upstream[i] : 0;
                factor[i][j] = latent ? upstream[i] * x[j]
                    : upstream[0] * (solution[i] * whitened[j] - (i == j ? 1 / lower[i][i] : 0));
            }

            values[i] -= latent ? 0 : upstream[0] * solution[i];
        }

        return (values, factor);
    }

    // Reverses the factorization one pair of points at a time. See Murray (2016), arXiv:1602.07527.
    private static double[] ParameterDerivatives(double[][] lower, double[][] factor, double[] inputs,
        GaussianProcessKernel kernel, double[] parameters)
    {
        var result = new double[parameters.Length];
        for (var i = inputs.Length - 1; i >= 0; i--)
        {
            for (var j = i; j >= 0; j--)
            {
                var sensitivity = factor[i][j] / lower[j][j] * (i == j ? 0.5 : 1);
                for (var k = 0; k <= j; k++)
                {
                    factor[i][k] -= sensitivity * lower[j][k];
                    factor[j][k] -= sensitivity * lower[i][k];
                }

                var (correlation, slope) = Correlation(kernel, Math.Abs((inputs[i] - inputs[j]) / parameters[0]));
                result[0] += sensitivity * slope * parameters[1] / parameters[0];
                result[1] += sensitivity * correlation;
                if (i == j && result.Length == 3)
                {
                    result[2] += sensitivity;
                }
            }
        }

        return result;
    }

    // The correlation at a distance in length scales, and its derivative for the logarithm of the length scale.
    private static (double Value, double Slope) Correlation(GaussianProcessKernel kernel, double distance)
    {
        var t = distance * (kernel == GaussianProcessKernel.Matern32 ? Math.Sqrt(3) : Math.Sqrt(5));
        var decay = Math.Exp(-t);
        var gaussian = Math.Exp(-0.5 * distance * distance);
        return kernel switch
        {
            GaussianProcessKernel.SquaredExponential => (gaussian, distance * distance * gaussian),
            GaussianProcessKernel.Exponential => (Math.Exp(-distance), distance * Math.Exp(-distance)),
            GaussianProcessKernel.Matern32 => (Math.Min(1, (1 + t) * decay), t * t * decay),
            _ => (Math.Min(1, (1 + t + t * t / 3) * decay), t * t * (1 + t) * decay / 3),
        };
    }

    [Fact]
    public void RepeatedPointsShareADrawOnALongCurve()
    {
        // A row of 20 values uses vector instructions. The second half repeats the points of the first.
        double[] query = [.. Enumerable.Range(0, 20).Select(i => 0.5 * (i % 10))];
        var draw = GaussianProcess.Condition([0, 1], [1, -1], Scale, 1, 0.5).PredictJointLatent(query).Sample(new Philox(81));
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(draw[i], draw[i + 10], 1e-9);
        }
    }

    [Fact]
    public void JointDrawsPreserveCovarianceAndNoiselessInterpolation()
    {
        var exact = GaussianProcess.Condition([0, 1], [1, -1], Scale, 1, 0);
        var known = exact.PredictJointLatent([0, 1, 0.5, 0.5]);
        Assert.Equal(1, known.Mean[0], 12);
        Assert.Equal(-1, known.Mean[1], 12);
        Assert.Equal(0, known.Variance[0]);
        var random = new Philox(123);
        var draw = known.Sample(random);
        Assert.Equal(known.Mean[1], draw[1]);
        Assert.Equal(draw[2], draw[3]);

        var joint = GaussianProcess.Condition([0, 1], [1, -1], Scale, 1, 0.5).PredictJointLatent([0, 1]);
        var total = 0.0;
        for (var i = 0; i < 10000; i++)
        {
            var pair = joint.Sample(random);
            total += (pair[0] - 0.5) * (pair[1] + 0.5);
        }

        Assert.InRange(total / 10000, 0.049, 0.076);
    }

    [Fact]
    public void ObservationNoiseLeavesNoCovarianceWithAKnownLatentValue()
    {
        double[] x = [1.746238282297849, 2.2891039644782913, 1.7462401673734682];
        double[] query = [1.7486967413128236, 2.2891039644782913, 1.746250447565267, 2.2891039644782913];
        var fit = GaussianProcess.Condition(x, x.Select(Math.Sin).ToArray(), 1, 1, 3.2522123965196306E-16,
            kernel: GaussianProcessKernel.Matern52);
        var latent = fit.PredictJointLatent(query);
        var observed = fit.PredictJointObservations(query);
        Assert.Equal(0, latent.Variance[2]);
        Assert.True(observed.Variance[2] > 0);
        for (var i = 0; i < query.Length; i++)
        {
            for (var j = 0; j < query.Length; j++)
            {
                if (i != j && (latent.Variance[i] == 0 || latent.Variance[j] == 0))
                {
                    Assert.Equal(latent.Covariance[i, j], observed.Covariance[i, j]);
                }
            }
        }

        Assert.Equal(0, observed.Covariance[0, 2]);
        Assert.All(observed.Sample(new Philox(81)), value => Assert.True(double.IsFinite(value)));
    }

    [Fact]
    public void MarginalPosteriorPredictionPairsEachDrawWithItsParameters()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        model.ObserveGaussianProcess("y", [0, 1], [1, -1], Scale, 1, 0.5, mean);
        var posterior = model.Sample(new NutsOptions(924) { Chains = 2, Warmup = 120, Draws = 60 }, cancellationToken: token);
        var log = model.LogLikelihood(posterior, "y", token);
        Assert.Single(log.Units);
        var predictions = model.PredictGaussianProcess("y", posterior, [0, 1, 0], seed: 81, cancellationToken: token);
        var again = model.PredictGaussianProcess("y", posterior, [0, 1, 0], seed: 81, cancellationToken: token);
        Assert.Same(posterior, predictions.Source);
        Assert.Equal(predictions["latent"].Draws(0), predictions["latent"].Draws(2));
        Assert.Equal(predictions["observed"].Draws(0), again["observed"].Draws(0));
        Assert.NotEqual(predictions["observed"].Draws(0), predictions["observed"].Draws(2));
        for (var c = 0; c < posterior.Chains; c++)
        {
            for (var d = 0; d < posterior.Draws; d++)
            {
                var intercept = posterior["mean"].ChainValues(c)[d, 0];
                Assert.Equal(0.5 + intercept / 4, predictions["mean"].ChainValues(c)[d, 0], 11);
                Assert.Equal(5.0 / 16, predictions["latentVariance"].ChainValues(c)[d, 0], 11);
                Assert.Equal(13.0 / 16, predictions["observationVariance"].ChainValues(c)[d, 0], 11);
                var fit = GaussianProcess.Condition([0, 1], [1, -1], Scale, 1, 0.5, intercept);
                Assert.Equal(fit.LogMarginalLikelihood, log.AsTensorSpan()[c, d, 0], 11);
            }
        }

        var weighted = posterior.Reweight(draw => -Math.Abs(draw["mean"]), smooth: false, cancellationToken: token);
        var updated = model.PredictGaussianProcess("y", weighted, [0.5], cancellationToken: token);
        Assert.Equal(weighted.Weights(), updated.Weights());
    }

    [Fact]
    public void MarginalProcessesReplicateJointResponsesAlongsideOtherOutcomes()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 1));
        model.ObserveGaussianProcess("y", [0, 1], [100, -100], Scale, 1, 0.25,
            intercept + Expr.Constant([0, 2]), jitter: 0.25);
        model.Observe("z", new Normal(intercept, 1), [3]);
        var prior = model.SamplePrior(12, 123, token);
        var means = model.PredictExpectedResponse(prior, token);
        var replicas = model.Simulate(prior, 81, token);

        // Reconstruct the lower factor of [[1.5, 0.5], [0.5, 1.5]] and replay the chain stream.
        var rng = new Philox(((UInt128)5 << 96) | 81, 0);
        var root = Math.Sqrt(1.5);
        for (var d = 0; d < prior.Draws; d++)
        {
            var mean = prior["intercept"].ChainValues(0)[d, 0];
            Assert.Equal(mean, means["y"].ChainValues(0)[d, 0]);
            Assert.Equal(mean + 2, means["y"].ChainValues(0)[d, 1]);
            var first = NormalDistribution.Standard.Sample(rng);
            var second = NormalDistribution.Standard.Sample(rng);
            Assert.Equal(mean + root * first, replicas["y"].ChainValues(0)[d, 0], 12);
            Assert.Equal(mean + 2 + 0.5 / root * first + Math.Sqrt(4.0 / 3) * second,
                replicas["y"].ChainValues(0)[d, 1], 12);
            Assert.Equal(mean + NormalDistribution.Standard.Sample(rng), replicas["z"].ChainValues(0)[d, 0], 12);
        }
    }

    [Fact]
    public void IndependentProcessesHaveSeparateReplayablePredictionStreams()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 1));
        model.ObserveGaussianProcess("a", [0], [0], 1, 1, 0.5, intercept);
        model.ObserveGaussianProcess("b", [0], [0], 1, 1, 0.5, intercept);
        var source = model.SamplePrior(16, 72, token);
        var b = model.PredictGaussianProcess("b", source, [100], seed: 81, cancellationToken: token);
        var a = model.PredictGaussianProcess("a", source, [100], seed: 81, cancellationToken: token);
        var again = model.PredictGaussianProcess("b", source, [100], seed: 81, cancellationToken: token);
        Assert.Equal(b["observed"].Draws(), again["observed"].Draws());
        Assert.NotEqual(a["latent"].Draws(), b["latent"].Draws());
        for (var d = 0; d < source.Draws; d++)
        {
            var rng = new Philox(((UInt128)10 << 96) | 81, (uint)d);
            rng.AdvanceBlocks(0, high: 1);
            var latent = source["intercept"].ChainValues(0)[d, 0] + NormalDistribution.Standard.Sample(rng);
            Assert.Equal(latent, b["latent"].ChainValues(0)[d, 0], 12);
            Assert.Equal(latent + Math.Sqrt(0.5) * NormalDistribution.Standard.Sample(rng),
                b["observed"].ChainValues(0)[d, 0], 12);
        }
    }

    [Fact]
    public void SeededPredictionSkipsUnderflowBeforeFactoringTheTrainingCovariance()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var noise = model.Parameter("noise", new Normal(0, 1));
        model.ObserveGaussianProcess("y", [0, 0], [0, 1], 1, 1, noise);
        var prior = model.SamplePrior(40, 91, token);
        var weighted = prior.Reweight(draw => draw["noise"] > 0 ? 0 : -2000, smooth: false, cancellationToken: token);
        var prediction = model.PredictGaussianProcess("y", weighted, [0], seed: 1, cancellationToken: token);
        var simulated = model.Simulate(weighted, 1, token);
        var skipped = 0;
        for (var d = 0; d < prior.Draws; d++)
        {
            var skip = prior["noise"].ChainValues(0)[d, 0] <= 0;
            skipped += skip ? 1 : 0;
            Assert.Equal(skip, double.IsNaN(simulated["y"].ChainValues(0)[d, 0]));
            foreach (var variable in prediction.Variables)
            {
                Assert.Equal(skip, double.IsNaN(variable.ChainValues(0)[d, 0]));
            }
        }

        Assert.InRange(skipped, 1, prior.Draws - 1);
    }

    [Fact]
    public void FailedLatentFactorNamesTheProcessAndSuggestsJitter()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var trend = model.GaussianProcess("trend", [0, 1e-12], 1, 1);
        model.Observe("y", new Normal(trend.Values, 1), [0, 0]);
        var graph = model.Compile();
        Assert.Equal(double.NegativeInfinity, graph.Evaluate([0, 0], new double[2]));
        var prior = Assert.Throws<ArithmeticException>(() => graph.SamplePrior(1, 42, token));
        var initial = Assert.Throws<ArgumentException>(() => graph.Sample(new NutsOptions(42), cancellationToken: token));
        foreach (var message in new[] { prior.Message, initial.Message })
        {
            Assert.Contains("trend", message, StringComparison.Ordinal);
            Assert.Contains("covariance", message, StringComparison.Ordinal);
            Assert.Contains("jitter", message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void FailedConditioningNamesTheProcessAndTheDraw()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var noise = model.Parameter("noise", new Normal(0, 1));
        model.ObserveGaussianProcess("noisy", [0, 1], [0, 1], 1, 1, noise);
        model.ObserveGaussianProcess("smooth", [0, 1e-12], [0, 1], 1, 1, 0);
        var prior = model.SamplePrior(40, 91, token);
        var negative = Array.FindIndex(prior["noise"].Draws(), value => value < 0);
        Assert.InRange(negative, 1, prior.Draws - 1);
        foreach (var (name, draw, reason) in new[] { ("noisy", negative, "noiseVariance"), ("smooth", 0, "jitter") })
        {
            var error = Assert.Throws<ArithmeticException>(() => model.PredictGaussianProcess(name, prior, [0.5], cancellationToken: token));
            Assert.Contains($"'{name}'", error.Message, StringComparison.Ordinal);
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            Assert.Contains($"chain 0, draw {draw}.", error.Message, StringComparison.Ordinal);
            Assert.NotNull(error.InnerException);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInfiniteMeanNamesTheProcessAndTheDraw(bool training)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        // The wide prior gives moderate means before the first one that overflows.
        var level = model.Parameter("level", new Normal(0, 1000));
        model.ObserveGaussianProcess("curve", [0, 0.7, 2], [1, 2, 0.5], 1.3, 2, 0.4, mean: training ? Functions.Exp(level) : null);
        var prior = model.SamplePrior(30, 11, token);
        var draw = Array.FindIndex(prior["level"].Draws(), value => double.IsInfinity(Math.Exp(value)));
        Assert.InRange(draw, 1, prior.Draws - 1);

        var error = Assert.Throws<ArithmeticException>(() =>
            model.PredictGaussianProcess("curve", prior, [0.3], training ? null : Functions.Exp(level), cancellationToken: token));
        Assert.Contains("'curve'", error.Message, StringComparison.Ordinal);
        Assert.Contains($"chain 0, draw {draw}.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("jitter", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.InnerException);
    }

    [Theory]
    [InlineData(20, 0.2, 25, 0.0, 1.0)]
    [InlineData(10, 0.5, 200, -0.5, 1.5)]
    public void NoiselessSmoothGridsAccountForInterpolationConditioning(int n, double scale, int q, double start, double end)
    {
        var x = Enumerable.Range(0, n).Select(i => (double)i / (n - 1)).ToArray();
        var query = Enumerable.Range(0, q).Select(i => start + (end - start) * i / (q - 1)).ToArray();
        var fit = GaussianProcess.Condition(x, x.Select(Math.Sin).ToArray(), scale, 1, 0);
        var marginal = fit.PredictLatent(query);
        var joint = fit.PredictJointLatent(query);
        Assert.Equal(marginal.Variance.ToArray(), joint.Variance.ToArray());
        Assert.All(marginal.Variance.ToArray(), v => Assert.InRange(v, 0, 1));
        Assert.All(joint.Sample(new Philox(81)), value => Assert.True(double.IsFinite(value)));
        Assert.Throws<InvalidOperationException>(() => marginal.Sample(new Philox(81)));

        // The data have no noise, so the mean follows the curve between the training points. The matrix is close to
        // singular, so rounding takes most of the digits, and how many depends on the processor.
        for (var i = 0; i < q; i++)
        {
            if (query[i] is >= 0 and <= 1)
            {
                Assert.Equal(Math.Sin(query[i]), marginal.Mean[i], 1e-3);
            }
        }

        Assert.InRange(marginal.ClampedVariances, 0, marginal.Variance.Count(0.0));
        Assert.Equal(marginal.ClampedVariances, joint.ClampedVariances);
    }

    [Fact]
    public void AVarianceThatRoundsBelowZeroIsClampedAndCounted()
    {
        // The variance at a point without noise is zero. Rounding decides the sign of what the calculation leaves, so
        // some of a hundred different curves come out below zero.
        var clamped = 0;
        for (var variance = 1; variance <= 100; variance++)
        {
            var prediction = GaussianProcess.Condition([0], [1], 1, variance, 0).PredictLatent([0]);
            Assert.InRange(prediction.Variance[0], 0, 1e-14 * variance);
            Assert.InRange(prediction.ClampedVariances, 0, prediction.Variance[0] == 0 ? 1 : 0);
            clamped += prediction.ClampedVariances;
        }

        Assert.InRange(clamped, 1, 99);
    }

    [Fact]
    public void PredictiveUncertaintyCanBeTinyRelativeToTheTrainingVariance()
    {
        var fit = GaussianProcess.Condition([0], [0], 1, 1e15, 1);
        foreach (var joint in new[] { fit.PredictJointLatent([0]), fit.PredictJointObservations([0]) })
        {
            Assert.True(joint.Variance[0] > 0);
            var expected = Math.Sqrt(joint.Variance[0]) * NormalDistribution.Standard.Sample(new Philox(42));
            Assert.Equal(expected, joint.Sample(new Philox(42))[0], 12);
        }
    }

    [Fact]
    public void SmallObservationNoiseSurvivesConditioningAtATrainingPoint()
    {
        // With one training point, kernel variance V and noise variance 1, the latent variance there is
        // V / (V + 1). Its covariance with a point one unit away is half as large. V + 1 rounds to V here.
        var fit = GaussianProcess.Condition([0], [0], Scale, Math.ScaleB(1, 100), 1);
        double[] query = [0, 1, 0];
        var latent = fit.PredictJointLatent(query);
        var observed = fit.PredictJointObservations(query);
        Assert.Equal(1, latent.Variance[0]);
        Assert.Equal(2, observed.Variance[2]);
        Assert.Equal(1, observed.Covariance[0, 2]);
        Assert.Equal(0.5, latent.Covariance[0, 1], 1e-14);
        Assert.Equal(0.5, observed.Covariance[1, 2], 1e-14);
        Assert.Equal(latent.Variance.ToArray(), fit.PredictLatent(query).Variance.ToArray());
        Assert.Equal(observed.Variance.ToArray(), fit.PredictObservations(query).Variance.ToArray());
    }

    [Fact]
    public void RepeatedTrainingRowsHaveThePrecisionOfTheirAverage()
    {
        // Five independent measurements of the same value are equivalent to one with variance d / 5.
        // The point at 100 is independent. At 1 the correlation with the repeated point is one half.
        const double D = 1e-12;
        var fit = GaussianProcess.Condition([100, 0, 0, -0.0, 0, 0], new double[6], Scale, 1, D / 4, jitter: 3 * D / 4);
        double[] query = [1, 0, 100, -0.0, 1];
        var latent = fit.PredictJointLatent(query);
        var observed = fit.PredictJointObservations(query);
        var expected = D / (5 + D);
        Assert.Equal(expected, latent.Variance[1], 2e-14 * expected);
        Assert.Equal(expected + D / 4, observed.Variance[3], 2e-14 * expected);
        Assert.Equal(expected / 2, latent.Covariance[0, 1], 2e-14 * expected);
        Assert.Equal(latent.Covariance[0, 1], observed.Covariance[3, 4]);
        Assert.Equal(latent.Variance[1], observed.Covariance[1, 3]);
        Assert.Equal(latent.Variance.ToArray(), fit.PredictLatent(query).Variance.ToArray());
        Assert.Equal(observed.Variance.ToArray(), fit.PredictObservations(query).Variance.ToArray());
    }

    [Fact]
    public void SmallNoisePreservesCovarianceBetweenDistinctTrainingPoints()
    {
        // For a two-point kernel with variance V, correlation 1/2 and noise 1, the posterior covariance
        // is (V / 2) / ((V + 1)^2 - V^2 / 4). Here V + 1 rounds to V.
        var variance = Math.ScaleB(1, 100);
        var fit = GaussianProcess.Condition([0, 1], [0, 0], Scale, variance, 1);
        double[] query = [1, 0, 1];
        var joint = fit.PredictJointLatent(query);
        var expected = (2.0 / 3) / variance;
        Assert.Equal(expected, joint.Covariance[0, 1], 2e-14 * expected);
        Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 2]);
        Assert.Equal(joint.Variance.ToArray(), fit.PredictLatent(query).Variance.ToArray());
    }

    [Theory]
    [InlineData(1e-14)]
    [InlineData(1e-12)]
    [InlineData(4e-12)]
    public void IdenticalKernelColumnsHaveTheSameCovariance(double noise)
    {
        // The correlation rounds to 1. The two training rows therefore measure the same latent
        // value, with posterior precision 1 + 2 / d. The factor loses digits in its second pivot.
        double[] inputs = [0, 1e-15];
        var fit = GaussianProcess.Condition(inputs, [0, 0], 1, 1, noise);
        var joint = fit.PredictJointLatent(inputs);
        var expected = noise / (2 + noise);
        Assert.Equal(expected, joint.Variance[0], 2e-14 * expected);
        Assert.Equal(joint.Variance[0], joint.Variance[1]);
        Assert.Equal(joint.Variance[0], joint.Covariance[0, 1]);
        Assert.Equal(joint.Covariance[0, 1], fit.PredictJointObservations(inputs).Covariance[0, 1]);
        Assert.Equal(joint.Variance.ToArray(), fit.PredictLatent(inputs).Variance.ToArray());
    }

    [Fact]
    public void UnitCorrelationDoesNotMakeDifferentColumnsInterchangeable()
    {
        // The first two points have correlation one after rounding, but the second is
        // closer to the third. Their covariances with that point must remain distinct.
        double[] inputs = [0, 1e-9, 1];
        var fit = GaussianProcess.Condition(inputs, new double[3], 1, 1, 0.25);
        Assert.Equal(1, fit.Covariance.Evaluate(inputs[0], inputs[1]));
        var joint = fit.PredictJointLatent(inputs);
        Assert.True(joint.Covariance[1, 2] > joint.Covariance[0, 2]);
        Assert.Equal(joint.Variance.ToArray(), fit.PredictLatent(inputs).Variance.ToArray());
    }

    [Fact]
    public void AHighlyUncertainQueryCannotSuppressNoiseAtAnotherPoint()
    {
        // The distant point is independent of the training point and has variance 10^15. At the training
        // point the variance is about 1, so a cutoff relative to the distant point would erase its draw.
        var fit = GaussianProcess.Condition([0], [0], 1, 1e15, 1);
        foreach (var joint in new[] { fit.PredictJointLatent([0, 100]), fit.PredictJointObservations([0, 100]) })
        {
            Assert.Equal(0, joint.Covariance[0, 1]);
            Assert.InRange(joint.Variance[0], 0.5, 2.5);
            var random = new Philox(42);
            var distant = Math.Sqrt(joint.Variance[1]) * NormalDistribution.Standard.Sample(random);
            var near = Math.Sqrt(joint.Variance[0]) * NormalDistribution.Standard.Sample(random);
            var sample = joint.Sample(new Philox(42));
            Assert.Equal(distant, sample[1], 1e-7);
            Assert.Equal(near, sample[0], 1e-12);
        }
    }

    [Fact]
    public void ValidationAndKernelDestinations()
    {
        var kernel = new StationaryCovariance(Scale, 2);
        var storage = Enumerable.Repeat(-1.0, 10).ToArray();
        var destination = new TensorSpan<double>(storage, [2, 2], [1, 4]);
        kernel.Fill([0, 1], destination);
        Assert.Equal(1, destination[0, 1], 12);
        Assert.Equal(2, destination[1, 1]);
        kernel.Cross([1, 0], [0, 1], destination);
        Assert.Equal(2, destination[1, 0]);
        Assert.Equal(-1, storage[2]);
        kernel.Diagonal([1, 2], storage);
        Assert.Equal(2, storage[0]);
        Assert.Equal(2, storage[1]);
        Assert.Equal(Math.Exp(-2), new StationaryCovariance(double.MaxValue, 1)
            .Evaluate(-double.MaxValue, double.MaxValue), 12);
        Assert.Throws<ArgumentException>(() => GaussianProcess.Condition([0, 0], [1, 1], 1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GaussianProcess.Condition([0], [1], 1, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StationaryCovariance(0, 1));
        var model = new Model();
        var other = new Model().FreeParameter("other");
        Assert.Throws<ArgumentException>(() => model.GaussianProcess("f", [0, 1], other, 1));
        Assert.Throws<ArgumentException>(() => model.ObserveGaussianProcess("y", [1], [0], 1, 1, 1, other));
        Assert.Throws<ArgumentException>(() => model.ObserveGaussianProcess("y", [1, 1], [0, 0], 1, 1, 0));
    }
}
