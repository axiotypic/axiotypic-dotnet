// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class ExactGaussianProcessTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ConstantPlusLinearMatchesGaussianCoefficientPosteriorAndOwnsTrainingState()
    {
        var x = GaussianExample.X.ToArray();
        var y = GaussianExample.Y.ToArray();
        var kernel = Kernels.Constant(variance: 1) + Kernels.Linear(variance: 1);
        var estimator = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1);
        var model = estimator.Fit(Column(x), y, cancellationToken: Token);
        Array.Clear(x);
        Array.Clear(y);

        var query = Column(2);
        var mean = model.Predict(query);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(1, model.FeatureCount);
        Assert.Same(kernel, model.Kernel);
        Assert.Equal(1, model.NoiseVariance);
        Assert.Equal(GaussianExample.MeanAtTwo, Assert.Single(mean), 2e-14);
        Assert.Equal(mean[0], latent.Mean[0]);
        Assert.Equal(mean[0], observed.Mean[0]);
        Assert.Equal(mean[0], joint.Mean[0]);
        Assert.Equal(GaussianExample.MeanVarianceAtTwo, latent.Variance[0], 2e-14);
        Assert.Equal(GaussianExample.ObservationVarianceAtTwo, observed.Variance[0], 2e-14);
        Assert.Equal(latent.Variance[0], joint.Covariance[0, 0]);
        mean[0] = -100;
        Assert.Equal(latent.Mean[0], model.Predict(query)[0]);
    }

    [Fact]
    public void APipelineWithAGaussianProcessCannotBeSaved()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize())
            .Then(GaussianProcessRegressors.Exact(Kernels.Linear(variance: 1), noiseVariance: 1))
            .Fit(Column(GaussianExample.X.ToArray()), GaussianExample.Y.ToArray(), cancellationToken: Token);
        Assert.False(pipeline.TryGetSavedTrainingData(out var value));
        Assert.Equal(SavedTrainingData.None, value);
        Assert.Throws<NotSupportedException>(() => pipeline.TrainingData);
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => pipeline.Save(stream));
        Assert.StartsWith($"UnknownStep. The model '{pipeline.Model.GetType().Name}'", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void ParallelFoldsMatchTheEquivalentPenalizedLinearPipeline()
    {
        var x = Column(-1, 0, 1, 2, 4, 9, 1000);
        double[] y = [1, 4, 4, 5, 7, 15, -9];
        var split = Splits.KFold(3);
        var options = new FitOptions { Seed = 42 };
        var start = Pipeline.Start(Transforms.Standardize());
        var ridge = start.Then(Regressors.Ridge(1, penalizeIntercept: true));
        var gp = start.Then(GaussianProcessRegressors.Exact(Kernels.Constant(1) + Kernels.Linear(1), noiseVariance: 1));
        var reference = Validation.CrossValidate(ridge, x, y, split, options, Token);
        var actual = Validation.CrossValidate(gp, x, y, split, options with { MaxDegreeOfParallelism = 2 }, Token);
        Assert.Equal(reference.FoldAssignments, actual.FoldAssignments);
        for (var i = 0; i < y.Length; i++)
        {
            Assert.Equal(reference.Predictions[i], actual.Predictions[i], 1e-10);
        }
    }

    [Fact]
    public void TwoPointExampleGivesExactJointPosteriorAndLogMarginalLikelihood()
    {
        var kernel = Kernels.SquaredExponential(variance: 1, lengthScale: 1 / Math.Sqrt(2 * Math.Log(2)));
        var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 0.5).Fit(Column(0, 1), [1, -1],
            cancellationToken: Token);
        var query = Column(0, 1, 0);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        var mean = model.Predict(query);

        Assert.Equal(-1 - Math.Log(2) / 2 - Math.Log(2 * Math.PI), model.LogMarginalLikelihood, 1e-14);
        Assert.Equal(0, latent.ClampedVarianceCount);
        Assert.Equal(0, joint.ClampedVarianceCount);
        Assert.Equal(new nint[] { 3, 3 }, joint.Covariance.Lengths.ToArray());
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(i == 1 ? -0.5 : 0.5, mean[i], 1e-14);
            Assert.Equal(mean[i], latent.Mean[i]);
            Assert.Equal(mean[i], observed.Mean[i]);
            Assert.Equal(mean[i], joint.Mean[i]);
            Assert.Equal(5.0 / 16, latent.Variance[i], 1e-14);
            Assert.Equal(13.0 / 16, observed.Variance[i], 1e-14);
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i]);
            for (var j = 0; j < i; j++)
            {
                Assert.Equal(joint.Covariance[i, j], joint.Covariance[j, i]);
                Assert.Equal(i == 2 && j == 0 ? 5.0 / 16 : 1.0 / 16, joint.Covariance[i, j], 1e-14);
            }
        }
    }

    [Fact]
    public void NoiselessFitInterpolatesDistinctTrainingRows()
    {
        var x = Column(-1, 0, 2, 3);
        double[] y = [3, -1, 5, -2];
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(2, 1), 0).Fit(x, y, cancellationToken: Token);
        var latent = model.PredictLatent(x, Token);
        var joint = model.PredictJointLatent(x, Token);
        for (var i = 0; i < y.Length; i++)
        {
            Assert.Equal(y[i], latent.Mean[i], 1e-14);
            Assert.InRange(latent.Variance[i], 0, 1e-14);
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i]);
        }
    }

    [Fact]
    public void NoiselessFitAcceptsASumOfKernelsWithTinyVariances()
    {
        // Two distinct rows. The matrix is singular if each of the 256 terms rounds by itself.
        var kernel = Kernels.SquaredExponential(double.Epsilon, 1);
        for (var i = 0; i < 8; i++)
        {
            kernel += kernel;
        }

        // Targets near the prior standard deviation keep the likelihood finite.
        var scale = Math.ScaleB(1, -533);
        var x = Column(0, 1);
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(x, [scale, 2 * scale], cancellationToken: Token);
        var mean = model.PredictLatent(x, Token).Mean;
        Assert.Equal(1, mean[0] / scale, 1e-14);
        Assert.Equal(2, mean[1] / scale, 1e-14);
    }

    [Fact]
    public void NoiselessMixedKernelInterpolatesAndPreservesNearbyVariation()
    {
        const double x = 1e8;
        var kernel = Kernels.Linear(1) + Kernels.SquaredExponential(1, 1);
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(Column(x), [1], cancellationToken: Token);
        // Both the training diagonal and the cross-covariances round away the
        // squared exponential term. Condition analytically before rounding.
        var query = Column(x + 1, x, x - 1, x);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        var c = Math.Exp(-0.5);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(latent.Variance[i], observed.Variance[i]);
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i]);
            for (var j = 0; j < 4; j++)
            {
                if (query[i, 0] == x || query[j, 0] == x)
                {
                    Assert.Equal(0, joint.Covariance[i, j]);
                    continue;
                }

                var a = query[i, 0];
                var b = query[j, 0];
                var correlation = a == b ? 1 : Math.Exp(-2);
                var expected = (a * b + (x * x + 1) * correlation - x * (a + b) * c - c * c) / (x * x + 1);
                Assert.Equal(expected, joint.Covariance[i, j], 1e-14);
            }
        }
    }

    [Fact]
    public void MixedKernelUsesBothTrainingRowsForUnobservedQueryPairs()
    {
        const double x = 1e8;
        var train = Tensor.Create(new double[] { x, 0, 0, x }, [2, 2]);
        var kernel = Kernels.Linear(1) + Kernels.SquaredExponential(1, 1);
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(train, [1, 1], cancellationToken: Token);
        // The training kernel is diagonal with entries x² + 1. Each query is
        // one unit from its nearest training row and far from the other.
        var query = Tensor.Create(new double[] { x, 1, 1, x }, [2, 2]);
        var joint = model.PredictJointLatent(query, Token);
        var c = Math.Exp(-0.5);
        var variance = (2 * x * x * (1 - c) + 2 - c * c) / (x * x + 1);
        var covariance = 2 * x * (1 - c) / (x * x + 1);
        Assert.Equal(variance, joint.Covariance[0, 0], 1e-14);
        Assert.Equal(variance, joint.Covariance[1, 1], 1e-14);
        Assert.Equal(covariance, joint.Covariance[0, 1], 1e-22);
        Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
    }

    [Fact]
    public void MixedKernelRetainsNoiseAtAnObservedPoint()
    {
        const double x = 1e8;
        const double noise = 512;
        var kernel = Kernels.SquaredExponential(1, 1) + Kernels.Linear(1);
        var model = GaussianProcessRegressors.Exact(kernel, noise).Fit(Column(x), [1], cancellationToken: Token);
        var query = Column(x, x);
        var expected = noise / (1 + noise / (x * x + 1));
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(expected, model.PredictLatent(query, Token).Variance[0], 1e-12);
        Assert.Equal(expected, joint.Covariance[0, 1], 1e-12);
        Assert.Equal(expected + noise, model.PredictObservations(query, Token).Variance[0], 1e-12);
    }

    [Fact]
    public void SquaredExponentialPreservesVarianceBesideATrainingPointAcrossOneLengthScale()
    {
        const double displacement = -1.2e-16;
        var kernel = Kernels.SquaredExponential(1e32, 1);
        var query = Column(displacement, 0, 1);
        foreach (var training in new[] { Column(0, 1), Column(1, 0) })
        {
            var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(training, [0, 0], cancellationToken: Token);
            // Conditioning first on 0 and then on 1 leaves derivative variance
            // σ² (1 - 1/(e - 1)) at 0. Higher terms contribute O(displacement³).
            var expected = 1e32 * displacement * displacement * (1 - 1 / (Math.E - 1));
            var latent = model.PredictLatent(query, Token);
            var joint = model.PredictJointLatent(query, Token);
            Assert.Equal(expected, latent.Variance[0], 1e-15);
            Assert.Equal(latent.Variance[0], joint.Covariance[0, 0]);
            Assert.Equal(0, joint.Covariance[0, 1]);
            Assert.Equal(0, joint.Covariance[0, 2]);
            Assert.Equal(0, latent.ClampedVarianceCount);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1.5)]
    [InlineData(9)]
    public void SquaredExponentialKeepsCrossCovarianceWithADistantQuery(double distant)
    {
        const double near = 1e-16;
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1e16, 1), 0)
            .Fit(Column(0), [0], cancellationToken: Token);
        // Exactly σ² exp(-(near²+distant²)/2) (exp(near*distant)-1).
        // The first two terms of the last factor suffice at these distances.
        var expected = distant * Math.Exp(-0.5 * distant * distant) * (1 + 0.5 * near * distant);
        foreach (var query in new[] { Column(near, distant), Column(distant, near) })
        {
            var joint = model.PredictJointLatent(query, Token);
            Assert.Equal(1, joint.Covariance[0, 1] / expected, 2e-14);
            Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
        }
    }

    [Fact]
    public void SquaredExponentialRefinementRetainsDistinctTrainingCorrelations()
    {
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1e300, 1), 0)
            .Fit(Column(0, 1, 3), [0, 0, 0], cancellationToken: Token);
        // After observing 0 the other two observations have covariance
        // [[a,b],[b,d]] and covariance [p,3q] with the derivative at 0,
        // in units of the prior variance. The displacement cancels its scale.
        var p = Math.Exp(-0.5);
        var q = Math.Exp(-4.5);
        var a = 1 - p * p;
        var b = Math.Exp(-2) - p * q;
        var d = 1 - q * q;
        var expected = 1 - (d * p * p - 6 * b * p * q + 9 * a * q * q) / (a * d - b * b);
        var query = Column(1e-150, -1e-150);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(expected, joint.Covariance[0, 0], 1e-15);
        Assert.Equal(expected, joint.Covariance[1, 1], 1e-15);
        Assert.Equal(-expected, joint.Covariance[0, 1], 1e-15);
    }

    [Fact]
    public void SquaredExponentialPreservesCurvatureBeyondTheFirstDistanceCorrection()
    {
        var kernel = Kernels.SquaredExponential(Math.ScaleB(1, 109), Math.ScaleB(1, 32));
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(Column(0, 1024), [0, 0], cancellationToken: Token);
        var query = Column(1, 1023);
        var marginal = model.PredictLatent(query, Token);
        var joint = model.PredictJointLatent(query, Token);

        // High-precision evaluation of the two-point conditional covariance.
        // For a training correlation r and query correlations a and b, the
        // variance reduction in units of the prior is (a²+b²-2rab)/(1-r²).
        const double variance = 0.998047828674307;
        const double covariance = 0.9980478286742975;
        Assert.Equal(variance, marginal.Variance[0], 2e-15);
        Assert.Equal(variance, marginal.Variance[1], 2e-15);
        Assert.Equal(marginal.Variance[0], joint.Covariance[0, 0]);
        Assert.Equal(marginal.Variance[1], joint.Covariance[1, 1]);
        Assert.Equal(covariance, joint.Covariance[0, 1], 2e-15);
        Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
    }

    [Fact]
    public void SquaredExponentialDistinguishesTinyDisplacementsFromTrainingRows()
    {
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1), 0)
            .Fit(Column(0), [1], cancellationToken: Token);
        var gap = Math.ScaleB(1, -30);
        var query = Column(0, gap, -gap);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(0, joint.Covariance[0, 1]);
        // To double precision 1 - exp(-gap²) equals gap² here.
        Assert.Equal(gap * gap, model.PredictLatent(query, Token).Variance[1]);
        Assert.Equal(gap * gap, joint.Covariance[1, 1]);
        Assert.Equal(-gap * gap, joint.Covariance[1, 2]);
    }

    [Fact]
    public void ASubnormalCrossCovarianceSurvivesTheVarianceSolve()
    {
        var a = Math.ScaleB(1, -528);
        var q = Math.ScaleB(1.1, -510);
        Assert.True(double.IsSubnormal(a * q));
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(Column(a), [a], cancellationToken: Token);
        var query = Column(q, -q);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(1, latent.Mean[0] / q, 2e-14);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(0, latent.Variance[i]);
            Assert.Equal(0, observed.Variance[i]);
            Assert.Equal(0, joint.Covariance[i, 0]);
            Assert.Equal(0, joint.Covariance[i, 1]);
        }
    }

    [Theory]
    [InlineData(3, 1, 100000000.00000003)]
    [InlineData(1, 3, 1e8)]
    [InlineData(-5, 3, -1e100)]
    [InlineData(1.1e-160, 1, 1e8)]
    public void LinearPosteriorPreservesUnobservedAxesAcrossTrainingScales(double scale, double variance,
        double coordinate)
    {
        var train = Tensor.Create(new double[] { scale, 0 }, [1, 2]);
        // Scaling the observed direction does not change the remaining coefficient.
        var query = Tensor.Create(new double[] { coordinate, 1, 0, 1, coordinate, -2 }, [3, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(variance), 0)
            .Fit(train, [scale], cancellationToken: Token);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(variance * query[i, 1] * query[i, 1], latent.Variance[i], 1e-13);
            Assert.Equal(latent.Variance[i], observed.Variance[i]);
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(variance * query[i, 1] * query[j, 1], joint.Covariance[i, j], 1e-13);
            }
        }
    }

    [Fact]
    public void SubnormalTrainingVarianceStillDistinguishesObservedAndIndependentDirections()
    {
        var scale = Math.ScaleB(1.1, -534);
        var train = Tensor.Create(new double[] { scale, 0 }, [1, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(train, [scale], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 1e8, 0, 1e8, 1 }, [2, 2]);
        var latent = model.PredictLatent(query, Token);
        Assert.Equal<double>([0, 1], latent.Variance);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(0, joint.Covariance[0, 0]);
        Assert.Equal(0, joint.Covariance[0, 1]);
        Assert.Equal(1, joint.Covariance[1, 1]);
    }

    [Fact]
    public void SubnormalCrossCovariancePreservesTheUnobservedCoordinate()
    {
        var a = Math.ScaleB(1, -528);
        var q = Math.ScaleB(1.1, -510);
        var tail = Math.ScaleB(1, -530);
        var train = Tensor.Create(new double[] { a, 0 }, [1, 2]);
        var query = Tensor.Create(new double[] { q, tail, -q, tail }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [a], cancellationToken: Token);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(tail * tail, joint.Covariance[0, 0]);
        Assert.Equal(tail * tail, joint.Covariance[0, 1]);
        Assert.Equal(tail * tail, joint.Covariance[1, 1]);
    }

    [Fact]
    public void ConditioningOnALargeInterceptLeavesTheSlopeVariance()
    {
        var kernel = Kernels.Constant(1e16) + Kernels.Linear(1) + Kernels.Linear(2);
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(Column(0), [1], cancellationToken: Token);
        var query = Column(1, -2, 0);
        var latent = model.PredictLatent(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal<double>([3, 12, 0], latent.Variance);
        Assert.Equal(3, joint.Covariance[0, 0]);
        Assert.Equal(-6, joint.Covariance[0, 1]);
        Assert.Equal(12, joint.Covariance[1, 1]);
        Assert.Equal(0, joint.Covariance[2, 0]);
    }

    [Fact]
    public void NoisyPosteriorRetainsBothFeatureAndTrainingNoiseUncertainty()
    {
        const double noise = 1e-11;
        var train = Tensor.Create(new double[] { 3, 0 }, [1, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(3), noise).Fit(train, [3], cancellationToken: Token);
        // Conditioning updates the first coefficient's precision to 1/3 + 9/noise.
        var firstVariance = 3 * noise / (27 + noise);
        foreach (var sign in new[] { 1, -1 })
        {
            var query = Tensor.Create(new double[] { sign * 1e8, 1, -sign * 1e8, 1, 0, 1 }, [3, 2]);
            var latent = model.PredictLatent(query, Token);
            var observed = model.PredictObservations(query, Token);
            var joint = model.PredictJointLatent(query, Token);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(latent.Variance[i], joint.Covariance[i, i]);
                Assert.Equal(latent.Variance[i] + noise, observed.Variance[i]);
                for (var j = 0; j < 3; j++)
                {
                    var expected = 3 + firstVariance * query[i, 0] * query[j, 0];
                    Assert.Equal(1, joint.Covariance[i, j] / expected, 2e-14);
                }
            }
        }
    }

    [Theory]
    [InlineData(1e-6)]
    [InlineData(2e-7)]
    [InlineData(1e-4)]
    public void NearlyParallelTrainingRowsStillObserveTheSecondAxis(double gap)
    {
        var train = Tensor.Create(new double[] { 1, 0, 0, 1, gap, 0 }, [2, 3]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [0, 0], cancellationToken: Token);
        // The first two axes are fully determined, independently of the gap.
        var query = Tensor.Create(new double[] { 0, 1e8, 1, 0, 0, 1, 0, -1e8, -2 }, [3, 3]);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(query[i, 2] * query[i, 2], latent.Variance[i]);
            Assert.Equal(latent.Variance[i], observed.Variance[i]);
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(query[i, 2] * query[j, 2], joint.Covariance[i, j]);
            }
        }
    }

    [Fact]
    public void NearlyParallelTrainingRowsGiveTheSameMeanAlongTheObservedAxis()
    {
        const double gap = 2e-7;
        foreach (var reverse in new[] { false, true })
        {
            double[] rows = reverse ? [1, gap, 1, 0] : [1, 0, 1, gap];
            var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
                .Fit(Tensor.Create(rows, [2, 2]), reverse ? [1, 0] : [0, 1], cancellationToken: Token);
            // Both coordinates are observed, so f(u,v) = v / gap. For
            // u = 0 the rounded prediction exceeded its norm bound.
            foreach (var u in new[] { 0.0, 1.0 })
            {
                var query = Tensor.Create(new double[] { u, gap }, [1, 2]);
                AssertMean(model, query, 1);
                Assert.Equal(0, model.PredictLatent(query, Token).Variance[0]);
                AssertMean(model, Tensor.Create(new double[] { u, 1 }, [1, 2]), 1 / gap);
            }
        }
    }

    [Theory]
    [InlineData(false, 1.0424e-6)]
    [InlineData(true, 1.0424e-6)]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    public void SmallNormalPivotsPreserveTheLikelihoodInEitherOrder(bool reverse, double t)
    {
        const double gap = 2e-7;
        double[] rows = reverse ? [1, gap, 1, 0] : [1, 0, 1, gap];
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(Tensor.Create(rows, [2, 2]), reverse ? [t, 0] : [0, t], cancellationToken: Token);
        // The determinant is gap². With zero targets, only the determinant
        // and normalization remain, independently of the quadratic.
        var expected = -0.5 * (t / gap) * (t / gap) - Math.Log(gap) - Math.Log(2 * Math.PI);
        Assert.Equal(expected, model.LogMarginalLikelihood, 1e-14);
    }

    [Fact]
    public void LikelihoodRetainsTwoSmallNormalPivotsAcrossPermutations()
    {
        const double gap = 4e-7;
        const double t = 2e-6;
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0);
        // Rows [1,0,0], [1,gap,0], [1,0,gap] give determinant gap⁴ for
        // the covariance and two independent slope contributions.
        var expected = -(t / gap) * (t / gap) - 2 * Math.Log(gap) - 1.5 * Math.Log(2 * Math.PI);
        foreach (var order in Permutations(0, 1, -1))
        {
            var rows = new double[9];
            for (var i = 0; i < order.Length; i++)
            {
                rows[3 * i] = 1;
                if (order[i] != 0)
                {
                    rows[3 * i + (order[i] > 0 ? 1 : 2)] = gap;
                }
            }

            var model = estimator.Fit(Tensor.Create(rows, [3, 3]), Array.ConvertAll(order, x => x * t),
                cancellationToken: Token);
            Assert.Equal(expected, model.LogMarginalLikelihood, 2e-14);
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1e-12)]
    [InlineData(true, 1e-12)]
    public void CollectiveNearDependencePreservesThePosteriorAndLikelihood(bool reverse, double noise)
    {
        const int n = 28;
        const double first = 6.556825892948926e-6;
        var query = Tensor.Create(new double[n], [1, n]);
        query[0, n - 1] = 1;

        // For independent unit normal weights, yᵢ = aᵢ wᵢ − sᵢ/2 + noise
        // with sᵢ = Σⱼ<ᵢ aⱼ wⱼ. Condition this scalar state one row at a
        // time, independently of the covariance matrix and its pivots.
        double mean = 0, variance = 0, logLikelihood = 0;
        double lastMean = 0, lastVariance = 0;
        for (var i = 0; i < n; i++)
        {
            var a = Math.Pow(0.865, i);
            var error = (i == 0 ? first : 0) + mean / 2;
            var prior = a * a + variance / 4 + noise;
            logLikelihood -= 0.5 * (Math.Log(2 * Math.PI * prior) + error * error / prior);
            lastMean = a * error / prior;
            lastVariance = (variance / 4 + noise) / prior;

            // Update sᵢ₊₁ = sᵢ + aᵢ wᵢ without subtracting nearly equal variances.
            mean += (a * a - variance / 2) * error / prior;
            variance = (2.25 * a * a * variance + (variance + a * a) * noise) / prior;
        }

        var targets = new double[n];
        targets[reverse ? n - 1 : 0] = first;
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), noise).Fit(TriangularDesign(n, reverse), targets,
            cancellationToken: Token);
        AssertMean(model, query, lastMean);
        Assert.Equal(lastVariance, model.PredictLatent(query, Token).Variance[0], 2e-14);
        Assert.Equal(logLikelihood, model.LogMarginalLikelihood, 1e-13);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CollectiveNearDependenceBelowTheRankToleranceStillFails(bool reverse)
    {
        // Two more rows put the smallest correlation eigenvalue below the
        // acceptance tolerance, even if all relative pivots pass.
        const int n = 30;
        var features = TriangularDesign(n, reverse);
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0);
        Assert.Throws<InvalidOperationException>(() => estimator.Fit(features, new double[n], cancellationToken: Token));
    }

    private static Tensor<double> TriangularDesign(int n, bool reverse)
    {
        var features = Tensor.Create(new double[n * n], [n, n]);
        for (var i = 0; i < n; i++)
        {
            var row = reverse ? n - 1 - i : i;
            for (var j = 0; j <= i; j++)
            {
                features[row, j] = (i == j ? 1 : -0.5) * Math.Pow(0.865, j);
            }
        }

        return features;
    }

    [Fact]
    public void RepeatedProjectionDoesNotCreateUnobservedComponents()
    {
        var train = Tensor.Create(new double[] { 2, 0, 1, 0, 0, 2, 1, 0 }, [2, 4]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [0, 0], cancellationToken: Token);
        foreach (var s in new[] { 1e50, 1e100, 1e150 })
        {
            // [s,s,s,0] is s/2 times the sum of the training rows. The last
            // query is orthogonal to both rows and has squared norm 15.
            var query = Tensor.Create(new double[]
            {
                s, s, s, 1,
                -s, -s, -s, 1,
                s, s, s, 0,
                1, 1, -2, 3,
            }, [4, 4]);
            var latent = model.PredictLatent(query, Token);
            var observed = model.PredictObservations(query, Token);
            var joint = model.PredictJointLatent(query, Token);
            double[] expected = [1, 1, 0, 15];
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], latent.Variance[i]);
                Assert.Equal(expected[i], observed.Variance[i]);
                Assert.Equal(expected[i], joint.Covariance[i, i]);
                for (var j = 0; j < i; j++)
                {
                    Assert.Equal(query[i, 3] * query[j, 3], joint.Covariance[i, j]);
                    Assert.Equal(joint.Covariance[i, j], joint.Covariance[j, i]);
                }
            }
        }
    }

    [Fact]
    public void CorrelatedTrainingRowsLeaveAnOrthogonalQueryComponentUnchanged()
    {
        var train = Tensor.Create(new double[] { 1, 2, 3, 1, 2.001, 3 }, [2, 3]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [0, 0], cancellationToken: Token);
        // The query is 1e8 times the first training row plus [3,0,-1],
        // which is orthogonal to both training rows.
        var query = Tensor.Create(new double[] { 3 + 1e8, 2e8, 3e8 - 1 }, [1, 3]);
        Assert.Equal(10, model.PredictLatent(query, Token).Variance[0], 1e-13);
        Assert.Equal(10, model.PredictJointLatent(query, Token).Covariance[0, 0], 1e-13);
    }

    [Fact]
    public void NonOrthogonalTrainingRowsPreserveIndependentVariation()
    {
        var train = Tensor.Create(new double[] { 3, 1, 0, 1, 7, 0 }, [2, 3]);
        var query = Tensor.Create(new double[] { 1e11, 3e10, 1, 7e10, -2e10, -2 }, [2, 3]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(3), 0)
            .Fit(train, [3, 1], cancellationToken: Token);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(3, joint.Covariance[0, 0], 1e-13);
        Assert.Equal(12, joint.Covariance[1, 1], 1e-13);
        Assert.Equal(-6, joint.Covariance[0, 1], 1e-13);
        Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
    }

    [Fact]
    public void ConditioningPreservesAnIndependentFeatureBelowThePriorRoundingThreshold()
    {
        var train = Tensor.Create(new double[] { 1, 0 }, [1, 2]);
        var query = Tensor.Create(new double[]
        {
            1e8, 1,
            0, 1,
            1e8, -1,
            1e8, 3,
            1e8, 0,
            1e150, 1,
        }, [6, 2]);
        // Only the first coefficient is observed. The covariance left in the
        // posterior is the outer product of the second feature with itself.
        foreach (var kernel in new[] { Kernels.Linear(1), Kernels.Linear(0.5) + Kernels.Linear(0.5) })
        {
            var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(train, [1], cancellationToken: Token);
            var latent = model.PredictLatent(query, Token);
            var observed = model.PredictObservations(query, Token);
            var joint = model.PredictJointLatent(query, Token);
            Assert.Equal(0, latent.ClampedVarianceCount);
            Assert.Equal(0, joint.ClampedVarianceCount);
            for (var i = 0; i < latent.Variance.Length; i++)
            {
                Assert.Equal(query[i, 1] * query[i, 1], latent.Variance[i]);
                Assert.Equal(latent.Variance[i], observed.Variance[i]);
                for (var j = 0; j < latent.Variance.Length; j++)
                {
                    Assert.Equal(query[i, 1] * query[j, 1], joint.Covariance[i, j]);
                }
            }
        }
    }

    [Fact]
    public void RefinedVariancesAndCrossCovariancesUseTheSameObservedDirections()
    {
        var train = Tensor.Create(new double[] { 1, 1, 0, 1, 0, 0 }, [2, 3]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [0, 0], cancellationToken: Token);
        // After conditioning, only the last axis is uncertain. The first two
        // coordinates give orthogonal projections with large individual norms.
        var query = Tensor.Create(new double[] { 1e8, -1e8, 1, 1e8, 1e8, 1 }, [2, 3]);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal<double>([1, 1], model.PredictLatent(query, Token).Variance);
        Assert.Equal(1, joint.Covariance[0, 0]);
        Assert.Equal(1, joint.Covariance[1, 1]);
        Assert.Equal(1, joint.Covariance[0, 1]);
        Assert.Equal(1, joint.Covariance[1, 0]);
    }

    [Theory]
    [InlineData(1e8, 1e8, 0)]
    [InlineData(1e8, 0, 1e8)]
    [InlineData(1e8, 1e8, 1e8)]
    [InlineData(1e16, 1e16, 1e16)]
    [InlineData(1e100, 1e100, 1e100)]
    [InlineData(1e100, 1e94, 1e94)]
    public void OrthogonalProjectionsPreserveSmallCrossTermsEvenWithLargeMarginalVariances(
        double scale, double extraFirst, double extraSecond)
    {
        var train = Tensor.Create(new double[] { 1, 1, 0, 0, 0, 1, 0, 0, 0, 0 }, [2, 5]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [0, 0], cancellationToken: Token);
        // Only the last coordinate contributes to the cross-covariance. Neither
        // of the additional independent coordinates contributes to that term.
        var query = Tensor.Create(new double[]
        {
            scale, -scale, extraFirst, 0, 1,
            scale, scale, 0, extraSecond, 1,
        }, [2, 5]);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(1, joint.Covariance[0, 1]);
        Assert.Equal(1, joint.Covariance[1, 0]);
    }

    [Fact]
    public void JointCovarianceRetainsAnUnderflowedProjectionInEitherQueryOrder()
    {
        var train = Tensor.Create(new double[] { 1e-153, 0 }, [1, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [1e-153], cancellationToken: Token);
        // Only the second axis is uncertain. The first cross entry rounds
        // to zero, but its projection onto the other query contributes 1e-22.
        foreach (var reverse in new[] { false, true })
        {
            double[] rows = reverse ? [1e150, 1e128, 1e-172, 1e-150] : [1e-172, 1e-150, 1e150, 1e128];
            var query = Tensor.Create(rows, [2, 2]);
            var joint = model.PredictJointLatent(query, Token);
            var marginal = model.PredictLatent(query, Token);
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(query[i, 1] * query[i, 1], joint.Covariance[i, i]);
                Assert.Equal(marginal.Variance[i], joint.Covariance[i, i]);
            }

            Assert.Equal(1e-150 * 1e128, joint.Covariance[0, 1]);
            Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
        }
    }

    [Theory]
    [InlineData(1e-20)]
    [InlineData(1e-18)]
    public void JointCovarianceRefinesCrossEntriesThatLoseRangeInTheLowerSolve(double a)
    {
        var train = Tensor.Create(new double[] { a, 1e154, 0 }, [1, 3]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [1e154], cancellationToken: Token);
        // The cross entry is normal, but dividing it by L₀₀ rounds the
        // projection to zero or a subnormal. Only the third coordinate
        // of the second query differs from the observed training row.
        const double q = 1e-150;
        Assert.True(double.IsNormal(q * a));
        Assert.False(double.IsNormal(q * a / 1e154));
        foreach (var reverse in new[] { false, true })
        {
            double[] rows = reverse ? [a, 1e154, a, q, 0, q] : [q, 0, q, a, 1e154, a];
            var query = Tensor.Create(rows, [2, 3]);
            var joint = model.PredictJointLatent(query, Token);
            var latent = model.PredictLatent(query, Token);
            Assert.Equal(2 * q * q, joint.Covariance[reverse ? 1 : 0, reverse ? 1 : 0]);
            Assert.Equal(a * a, joint.Covariance[reverse ? 0 : 1, reverse ? 0 : 1]);
            Assert.Equal(latent.Variance[0], joint.Covariance[0, 0]);
            Assert.Equal(latent.Variance[1], joint.Covariance[1, 1]);
            Assert.Equal(q * a, joint.Covariance[0, 1]);
            Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
        }
    }

    [Theory]
    [InlineData(1e-172)]
    [InlineData(1e-170)]
    public void JointCovarianceRefinesMixedCrossRowsWithLostPrecision(double coordinate)
    {
        var train = Tensor.Create(new double[] { 1e-153, 0, 0, 0, 0, 1e150 }, [2, 3]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [0, 0], cancellationToken: Token);
        // A normal cross term on the third axis cannot restore the missing
        // bits on the first axis. The second query has no third component.
        var query = Tensor.Create(new double[] { coordinate, 1e-150, 1e-180, 1e150, 1e128, 0 }, [2, 3]);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(1e-150 * 1e128, joint.Covariance[0, 1]);
        Assert.Equal(joint.Covariance[0, 1], joint.Covariance[1, 0]);
    }

    [Fact]
    public void JointCovariancePreservesResidualsWhenProjectionProductsCancelEachOther()
    {
        // Six observed axes give a projection dot product and first mean of 4. Reduction order
        // can hide some of those units between the opposing terms of size 1e16.
        var data = new double[6 * 7];
        for (var i = 0; i < 6; i++)
        {
            data[i * 7 + i] = 1;
        }

        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(Tensor.Create(data, [6, 7]), [1e8, 1, 1, 1, 1, 1e8], cancellationToken: Token);
        var query = Tensor.Create(new double[]
        {
            1e8, 1, 1, 1, 1, -1e8, 1,
            1e8, 1, 1, 1, 1,  1e8, 1,
        }, [2, 7]);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(4, joint.Mean[0]);
        Assert.Equal(4, model.Predict(query)[0]);
        Assert.Equal(1, joint.Covariance[0, 0]);
        Assert.Equal(1, joint.Covariance[0, 1]);
        Assert.Equal(1, joint.Covariance[1, 0]);
        Assert.Equal(1, joint.Covariance[1, 1]);
    }

    [Fact]
    public void NearlyCanceledVariancesRespectStridedQueriesAndBlockOffsets()
    {
        var train = Tensor.Create(new double[] { 1, 0 }, [1, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [1], cancellationToken: Token);
        const int count = 67;
        var data = new double[count * 2];
        Array.Fill(data, 1e12, 0, count);
        for (var i = 0; i < count; i++)
        {
            data[count + i] = i + 1;
        }

        var query = Tensor.Create(data, [count, 2], [1, count]);
        var latent = model.PredictLatent(query, Token);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal((i + 1) * (i + 1), latent.Variance[i]);
        }
    }

    [Fact]
    public void MaximalPriorVarianceClampsRoundOffEvenWhenTheSquaredNormOverflows()
    {
        // MaxValue / sqrt(MaxValue) rounds to 2^512, whose square is one ulp above MaxValue.
        var model = GaussianProcessRegressors.Exact(Kernels.Constant(double.MaxValue), 0)
            .Fit(Column(0), [1], cancellationToken: Token);
        var query = Column(0, 1);
        var latent = model.PredictLatent(query, Token);
        var observed = model.PredictObservations(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        Assert.Equal(2, latent.ClampedVarianceCount);
        Assert.Equal(2, observed.ClampedVarianceCount);
        Assert.Equal(2, joint.ClampedVarianceCount);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(1, latent.Mean[i], 2e-15);
            Assert.Equal(0, latent.Variance[i]);
            Assert.Equal(0, observed.Variance[i]);
            Assert.Equal(0, joint.Covariance[i, 0]);
            Assert.Equal(0, joint.Covariance[i, 1]);
        }
    }

    [Fact]
    public void NoiselessConstantKernelHasZeroUncertaintyEvenWhenTheRoundedResidualIsPositive()
    {
        // (2 / sqrt(2))² rounds below 2, leaving a spurious positive residual.
        var fit = GaussianProcessRegressors.Exact(Kernels.Constant(2), 0).Fit(Column(0), [1], cancellationToken: Token);
        var query = Column(0, 1);
        var latent = fit.PredictLatent(query, Token);
        var joint = fit.PredictJointLatent(query, Token);
        Assert.Equal(0, latent.ClampedVarianceCount);
        Assert.Equal<double>([0, 0], latent.Variance);
        Assert.Equal(0, joint.Covariance[0, 1]);
    }

    [Fact]
    public void ReportsRoundOffClampsAndKeepsZeroVarianceRowsConsistent()
    {
        // In double precision (3 / sqrt(3))² is one ulp larger than 3.
        var fit = GaussianProcessRegressors.Exact(Kernels.Constant(3), 0).Fit(Column(0), [1], cancellationToken: Token);
        var query = Column(0, 0);
        var latent = fit.PredictLatent(query, Token);
        var joint = fit.PredictJointLatent(query, Token);
        Assert.Equal(2, latent.ClampedVarianceCount);
        Assert.Equal(2, joint.ClampedVarianceCount);
        Assert.Equal(0, latent.Variance[0]);
        Assert.Equal(0, joint.Covariance[1, 1]);
        Assert.Equal(0, joint.Covariance[0, 1]);
        Assert.Equal(0, joint.Covariance[1, 0]);
    }

    [Fact]
    public void IndependentNoisePermitsDuplicateTrainingRowsAndPreservesRepeatedQueries()
    {
        var kernel = Kernels.SquaredExponential(2, 1);
        var x = Column(1, 1);
        double[] y = [1, 4];
        var error = Assert.Throws<InvalidOperationException>(() =>
            GaussianProcessRegressors.Exact(kernel, 0).Fit(x, y, cancellationToken: Token));
        Assert.Contains("positive definite", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() =>
            GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(Column(0), [1], cancellationToken: Token));

        // Two observations of a single value with prior variance 2 and independent noise variance 1.
        var model = GaussianProcessRegressors.Exact(kernel, 1).Fit(x, y, cancellationToken: Token);
        var joint = model.PredictJointLatent(x, Token);
        Assert.Equal(2, joint.Mean[0], 1e-14);
        Assert.Equal(0.4, joint.Covariance[0, 0], 1e-14);
        Assert.Equal(joint.Covariance[0, 0], joint.Covariance[0, 1]);
        Assert.Equal(1.4, model.PredictObservations(x, Token).Variance[1], 1e-14);
    }

    [Fact]
    public void RejectsSingularCovarianceEvenWhenRoundingLeavesPositiveCholeskyPivots()
    {
        // An intercept and one slope cannot interpolate three non-collinear observations.
        var linear = GaussianProcessRegressors.Exact(Kernels.Constant(1) + Kernels.Linear(1), 0);
        Assert.Throws<InvalidOperationException>(() =>
            linear.Fit(Column(-1, 0, 1), [1, 4, 4], cancellationToken: Token));
    }

    [Theory]
    [InlineData(0, 0.04, 1)]
    [InlineData(0, 1e-6, 1)]
    [InlineData(0.4, 0.2, 0.6)]
    [InlineData(-0.5, -0.9, -0.4)]
    public void ScaledPivotingRejectsRankDeficiencyInEveryOrder(double a, double b, double c)
    {
        var noiseless = GaussianProcessRegressors.Exact(Kernels.Constant(1) + Kernels.Linear(1), 0);
        foreach (var rows in Permutations(a, b, c))
        {
            var x = Column(rows);
            // The first target lies in the linear model's span. The second does not.
            var spike = Array.ConvertAll(rows, value => value == b ? 1.0 : 0.0);
            Assert.Throws<InvalidOperationException>(() => noiseless.Fit(x, rows, cancellationToken: Token));
            Assert.Throws<InvalidOperationException>(() => noiseless.Fit(x, spike, cancellationToken: Token));
        }
    }

    [Theory]
    [InlineData(0.04)]
    [InlineData(1e-6)]
    public void ScaledPivotingPreservesNoisyPosteriorInEveryOrder(double gap)
    {
        var noisy = GaussianProcessRegressors.Exact(Kernels.Constant(1) + Kernels.Linear(1), 1);
        foreach (var rows in Permutations(0, gap, 1))
        {
            var x = Column(rows);
            var spike = Array.ConvertAll(rows, value => value == gap ? 1.0 : 0.0);
            // Independently solve the two-coefficient model with precision I + XᵀX.
            var model = noisy.Fit(x, spike, cancellationToken: Token);
            var joint = model.PredictJointLatent(Column(0, 1), Token);
            var determinant = 7 - 2 * gap + 3 * gap * gap;
            Assert.Equal((2 - gap) / determinant, joint.Mean[0], 1e-14);
            Assert.Equal((1 + 2 * gap) / determinant, joint.Mean[1], 1e-14);
            Assert.Equal((2 + gap * gap) / determinant, joint.Covariance[0, 0], 1e-14);
            Assert.Equal((1 - gap + gap * gap) / determinant, joint.Covariance[0, 1], 1e-14);
            Assert.Equal((4 - 2 * gap + gap * gap) / determinant, joint.Covariance[1, 1], 1e-14);
            var logLikelihood = -0.5 * (5 / determinant + Math.Log(determinant) + 3 * Math.Log(2 * Math.PI));
            Assert.Equal(logLikelihood, model.LogMarginalLikelihood, 1e-14);
        }
    }

    private static double[][] Permutations(double a, double b, double c) =>
        [[a, b, c], [a, c, b], [b, a, c], [b, c, a], [c, a, b], [c, b, a]];

    [Fact]
    public void PivotTestIsRelativeToEachRowsOwnVariance()
    {
        var features = Tensor.Create(new double[] { 1e100, 0, 0, 1e100, 1e100, 0, 0, 0, 1e-100 }, [3, 3]);
        double[] targets = [1, 3, 2];
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0);
        var model = estimator.Fit(features, targets, cancellationToken: Token);
        var predictions = model.Predict(features);
        for (var i = 0; i < targets.Length; i++)
        {
            Assert.Equal(targets[i], predictions[i], 1e-14);
        }
    }

    [Fact]
    public void SubnormalVarianceStillDistinguishesProportionalAndIndependentRows()
    {
        // At this scale even a correctly rounded covariance can lose enough bits to
        // leave a spurious positive residual above the normal double precision cutoff.
        var a = Math.ScaleB(1.0625, -520);
        var b = a * 0.9;
        Assert.True(double.IsSubnormal(a * a));
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0);
        Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(Column(a, b), [a, 0], cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(Column(b, a), [0, a], cancellationToken: Token));

        var x = Tensor.Create(new double[] { a, 0, 0, b }, [2, 2]);
        var predictions = estimator.Fit(x, [a, b], cancellationToken: Token).Predict(x);
        Assert.Equal(1, predictions[0] / a, 1e-9);
        Assert.Equal(1, predictions[1] / b, 1e-9);

        // The smallest subnormal covariance has no significant bits left for the pivot test.
        Assert.Throws<InvalidOperationException>(() =>
            GaussianProcessRegressors.Exact(Kernels.Constant(double.Epsilon), 0).Fit(Column(1), [0], cancellationToken: Token));
    }

    [Fact]
    public void RejectsPositiveNoiseThatRoundsAwayOnAnyTrainingDiagonal()
    {
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), 1);
        var error = Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(Column(1e8), [1], cancellationToken: Token));
        Assert.Contains("noise variance", error.Message, StringComparison.Ordinal);
        var later = Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(Column(1, 1e8), [0, 1], cancellationToken: Token));
        Assert.Contains("row 1", later.Message, StringComparison.Ordinal);

        var noiseless = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(Column(1e8), [1], cancellationToken: Token);
        Assert.Equal(1, noiseless.Predict(Column(1e8))[0], 1e-14);
    }

    [Fact]
    public void RejectsNoiseThatSurvivesAdditionButVanishesInTheFactor()
    {
        const double x = 67_108_864; // 2^26
        var prior = x * x;
        Assert.True(prior + 1 > prior);
        Assert.Equal(x, Math.Sqrt(prior + 1));

        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), noiseVariance: 1);
        var error = Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(Column(x), [1], cancellationToken: Token));
        Assert.Contains("noise variance", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 0", error.Message, StringComparison.Ordinal);

        // Even with independent rows, a single large diagonal can lose its noise.
        var independent = Tensor.Create(new double[] { 1, 0, 0, x }, [2, 2]);
        var later = Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(independent, [1, 2], cancellationToken: Token));
        Assert.Contains("row 1", later.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-500)]
    [InlineData(0)]
    [InlineData(500)]
    public void NoiseResolutionTracksTheCovarianceScale(int exponent)
    {
        var scale = Math.ScaleB(1, exponent);
        var query = Column(67_108_864);
        var kernel = Kernels.Linear(scale);
        var unresolved = GaussianProcessRegressors.Exact(kernel, scale);
        Assert.Throws<InvalidOperationException>(() => unresolved.Fit(query, [1], cancellationToken: Token));

        // With a resolvable noise term, the latent variance is prior * noise / (prior + noise).
        var noise = 256 * scale;
        var model = GaussianProcessRegressors.Exact(kernel, noise).Fit(query, [1], cancellationToken: Token);
        var expected = 1 / (1 + Math.ScaleB(256, -52));
        Assert.Equal(expected, model.PredictLatent(query, Token).Variance[0] / noise, 1e-12);
        Assert.Equal(expected, model.PredictJointLatent(query, Token).Covariance[0, 0] / noise, 1e-12);
        Assert.Equal(1 + expected, model.PredictObservations(query, Token).Variance[0] / noise, 1e-12);
    }

    [Fact]
    public void RepeatedQueriesAgreeAcrossProjectionPanelsAndTheLastSingleQueryBlock()
    {
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(2, 0.8), 0.25)
            .Fit(Column(0, 0.1, 1, 2, 3), [1, -2, 3, 0, 4], cancellationToken: Token);
        var data = new double[65];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (i % 4) * 0.35 + 0.1;
        }

        var query = Column(data);
        var latent = model.PredictLatent(query, Token);
        var joint = model.PredictJointLatent(query, Token);
        var single = model.PredictLatent(Column(data[0]), Token);
        for (var i = 0; i < data.Length; i++)
        {
            Assert.Equal(latent.Mean[i % 4], joint.Mean[i]);
            Assert.Equal(latent.Variance[i % 4], joint.Covariance[i, i]);
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i]);
        }

        Assert.Equal(single.Variance[0], joint.Covariance[0, 64]);
    }

    [Fact]
    public void AVarianceInAJointPredictionAgreesWithTheCovarianceOfTheSameRow()
    {
        // This noise is enough for a variance on its own. The covariances between queries need higher precision, so the
        // variances beside them do too. Otherwise a correlation can be above 1.
        const int Rows = 50;
        double[] x = [.. Enumerable.Range(0, Rows).Select(row => row / (Rows - 1.0))];
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 0.3), 1e-6)
            .Fit(Column(x), Array.ConvertAll(x, Math.Sin), cancellationToken: Token);
        var covariance = model.PredictJointLatent(Column(0.31, 0.31, 0.310001), Token).Covariance;

        Assert.Equal(covariance[0, 0], covariance[0, 1]);
        Assert.Equal(covariance[1, 1], covariance[0, 1]);
        // The variance of the difference between two nearby values of the function.
        Assert.True(covariance[0, 0] + covariance[2, 2] - (2 * covariance[0, 2]) >= 0);
    }

    [Fact]
    public void StridedFitAndBlockedPredictionsUseLogicalRowsAndIndependentWorkspaces()
    {
        double[] x = [1, 0, double.NaN, 0, 1, double.NaN];
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), 1);
        var model = estimator.FitSpan(new(x, [2, 2], [3, 1]), [2, 4], cancellationToken: Token);
        Array.Clear(x);

        const int count = 133;
        var data = new double[count * 2];
        for (var i = 0; i < count; i++)
        {
            data[i] = i;
            data[i + count] = 1;
        }

        // Transposed queries. The two posterior coefficients are independent with variance 1/2.
        var query = Tensor.Create(data, [count, 2], [1, count]);
        var output = new double[count + 1];
        output[^1] = -100;
        model.PredictInto(query.AsReadOnlyTensorSpan(), output.AsSpan(0, count));
        Assert.Equal(-100, output[^1]);
        var settings = new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken };
        Parallel.For(0, 4, settings, _ =>
        {
            var latent = model.PredictLatent(query);
            for (var i = 0; i < count; i++)
            {
                Assert.Equal(i + 2, output[i], 1e-12);
                Assert.Equal(output[i], latent.Mean[i]);
                Assert.Equal((i * i + 1) / 2.0, latent.Variance[i], 1e-11);
            }
        });
    }

    [Fact]
    public void APreCanceledPredictionLeavesTheBuffersAlone()
    {
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1), 0.1)
            .Fit(Column(0, 1), [1, 2], cancellationToken: Token);
        var query = Column(0.5);
        double[] mean = [42];
        double[] variance = [43];
        var canceled = new CancellationToken(canceled: true);
        Check(() => model.Predict(query, canceled));
        Check(() => model.PredictLatent(query, canceled));
        Check(() => model.PredictObservations(query, canceled));
        Check(() => model.PredictJointLatent(query, canceled));
        Check(() => model.PredictInto(query, mean, canceled));
        Check(() => model.PredictLatentInto(query, mean, variance, canceled));
        Check(() => model.PredictObservationsInto(query, mean, variance, canceled));
        Assert.Equal(42, mean[0]);
        Assert.Equal(43, variance[0]);

        void Check(Action predict) =>
            Assert.Equal(canceled, Assert.Throws<OperationCanceledException>(predict).CancellationToken);
    }

    [Fact]
    public void PredictionsIntoBuffersGiveTheSameValuesAsTheOwnedResults()
    {
        // More queries than one block holds, in columns, with a gap after each row.
        const int count = 70;
        var model = GaussianProcessRegressors.Exact(Kernels.Constant(1) + Kernels.SquaredExponential(1, 0.7), 0.1)
            .Fit(Tensor.Create(new double[] { 0, 0, 1, 0, 0, 2, 3, 1 }, [4, 2]), [1, -1, 2, 4], cancellationToken: Token);
        var data = new double[2 * 3 * count];
        Array.Fill(data, double.NaN);
        for (var i = 0; i < count; i++)
        {
            data[3 * i] = 0.05 * i;
            data[3 * i + 1] = 2 - 0.03 * i;
        }

        var query = Tensor.Create(data, [count, 2], [3, 1]);
        var mean = new double[count];
        var variance = new double[count];
        model.PredictInto(query, mean, Token);
        Assert.Equal(model.Predict(query, CancellationToken.None), mean);
        Assert.Equal(model.Predict(query, Token), mean);
        var latent = model.PredictLatent(query, Token);
        Assert.Equal(0, model.PredictLatentInto(query, mean, variance, Token));
        Assert.Equal(latent.Mean, mean);
        Assert.Equal(latent.Variance, variance);
        var observed = model.PredictObservations(query, Token);
        Assert.Equal(0, model.PredictObservationsInto(query, mean, variance, Token));
        Assert.Equal(observed.Mean, mean);
        Assert.Equal(observed.Variance, variance);
        Assert.Equal(latent.Variance[0] + 0.1, variance[0], 1e-15);
        Assert.Equal(0, model.PredictLatentInto(Tensor.Create(Array.Empty<double>(), [0, 2]), [], [], Token));

        var joint = model.PredictJointLatent(query, Token);
        var original = model.PredictJointLatent(query, CancellationToken.None);
        Assert.Equal(latent.Mean, joint.Mean);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i]);
            for (var j = 0; j < count; j++)
            {
                Assert.Equal(original.Covariance[i, j], joint.Covariance[i, j]);
            }
        }

        // Rounding leaves the variance at both queries just below zero.
        var constant = GaussianProcessRegressors.Exact(Kernels.Constant(3), 0).Fit(Column(0), [1], cancellationToken: Token);
        var repeated = Column(0, 0);
        Assert.Equal(2, constant.PredictLatentInto(repeated, mean.AsSpan(0, 2), variance.AsSpan(0, 2), Token));
        Assert.Equal(2, constant.PredictObservationsInto(repeated, mean.AsSpan(0, 2), variance.AsSpan(0, 2), Token));
    }

    [Fact]
    public void PredictionsIntoBuffersRejectAWrongLengthOrAnOverlapBeforeWriting()
    {
        // Two queries of one feature, with a gap of two elements between them.
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1), 0.1)
            .Fit(Column(0, 1), [1, 2], cancellationToken: Token);
        double[] original = [0.5, 7, 7, 1.5, 7, 7, 7];
        var data = original.ToArray();
        Assert.Throws<ArgumentException>("destination",
            () => model.PredictInto(new(data, [2, 1], [3, 0]), data.AsSpan(0, 2), Token));
        Assert.Equal(original, data);
        Check("mean", 4..5, 5..7);
        Check("mean", 4..7, 5..7);
        Check("variance", 1..3, 4..5);
        Check("variance", 1..3, 4..7);
        Check("mean", 0..2, 4..6);
        Check("mean", 2..4, 4..6);
        Check("variance", 4..6, 0..2);
        Check("variance", 4..6, 2..4);
        Check("variance", 4..6, 5..7);
        Check("variance", 5..7, 4..6);
        Check("variance", 5..7, 5..7);
        var wide = Assert.Throws<ArgumentException>("features",
            () => model.PredictLatentInto(Tensor.Create(data, [1, 7]), new double[1], new double[1], Token));
        Assert.Equal(wide.Message, Assert.Throws<ArgumentException>("features",
            () => model.PredictObservationsInto(Tensor.Create(data, [1, 7]), new double[1], new double[1], Token))
            .Message);

        // The means can go into the gap.
        Assert.Equal(0, model.PredictLatentInto(new(data, [2, 1], [3, 0]),
            data.AsSpan(1, 2), data.AsSpan(4, 2), Token));
        var expected = model.PredictLatent(Column(0.5, 1.5), Token);
        Assert.Equal(expected.Mean, data.AsSpan(1, 2));
        Assert.Equal(expected.Variance, data.AsSpan(4, 2));

        void Check(string parameter, Range mean, Range variance)
        {
            Assert.Throws<ArgumentException>(parameter,
                () => model.PredictLatentInto(new(data, [2, 1], [3, 0]), data.AsSpan(mean), data.AsSpan(variance)));
            Assert.Throws<ArgumentException>(parameter,
                () => model.PredictObservationsInto(new(data, [2, 1], [3, 0]), data.AsSpan(mean), data.AsSpan(variance)));
            Assert.Equal(original, data);
        }
    }

    [Fact]
    public void PredictionsIntoBuffersAllocateNothing()
    {
        const int count = 100;
        var train = Column(Enumerable.Range(0, 32).Select(i => i / 32.0).ToArray());
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 0.2), 0.01)
            .Fit(train, Enumerable.Range(0, 32).Select(i => 2 + Math.Sin(i / 5.0)).ToArray(), cancellationToken: Token);
        var query = Column(Enumerable.Range(0, count).Select(i => i / (double)count).ToArray());
        var mean = new double[count];
        var variance = new double[count];
        var token = Token;
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            model.PredictInto(query, mean, token);
            _ = model.PredictLatentInto(query, mean, variance, token);
            return mean;
        }));
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            _ = model.PredictLatentInto(query, mean, variance);
            return mean;
        }));
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            _ = model.PredictObservationsInto(query, mean, variance);
            return mean;
        }));
        Assert.Equal(2, mean[0], 0.1);
        Assert.InRange(variance[0], 0.01, 0.02);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    public void NoiseAndKernelUseVarianceUnitsAcrossScales(double variance)
    {
        var model = GaussianProcessRegressors.Exact(Kernels.Constant(variance), variance).Fit(Column(0), [1],
            cancellationToken: Token);
        var query = Column(3);
        var prediction = model.PredictLatent(query, Token);
        Assert.Equal(0.5, prediction.Mean[0], 1e-14);
        Assert.Equal(0.5, prediction.Variance[0] / variance, 1e-14);
        Assert.Equal(1.5, model.PredictObservations(query, Token).Variance[0] / variance, 1e-14);
        Assert.True(double.IsFinite(model.LogMarginalLikelihood));
    }

    [Fact]
    public void SubnormalTrainingVariancePreservesTheDeterminantWithZeroTarget()
    {
        const double x = 7.25;
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 0)
            .Fit(Column(x), [0], cancellationToken: Token);
        // x² = 52.5625, so forming x² times double.Epsilon first would round to 53 units.
        var expected = -0.5 * (Math.Log(double.Epsilon) + Math.Log(x * x) + Math.Log(2 * Math.PI));
        Assert.Equal(expected, model.LogMarginalLikelihood, 1e-13);
    }

    [Theory]
    [InlineData(7.25, 1e-8)]
    [InlineData(5.75, 2.422252389933598e-7)]
    public void SubnormalTrainingVarianceKeepsAFiniteLogDensityNearOverflow(double x, double target)
    {
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 0)
            .Fit(Column(x), [target], cancellationToken: Token);
        // The log determinant and normalization are smaller than one ulp here.
        // For 5.75, using 33 instead of 33.0625 subnormal units would overflow.
        var scaled = target / x;
        var expected = -0.5 * scaled * scaled / double.Epsilon;
        Assert.Equal(1, model.LogMarginalLikelihood / expected, 1e-15);
    }

    [Fact]
    public void SubnormalTrainingVarianceResolvesTheLastFiniteLikelihood()
    {
        // Even rounding the scaled x² to 53 bits before division would overflow.
        const double target = 2.5289373511991745e-7;
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 0);
        var model = estimator.Fit(Column(6.0003), [target], cancellationToken: Token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        Assert.Throws<OverflowException>(() =>
            estimator.Fit(Column(6.0003), [Math.BitIncrement(target)], cancellationToken: Token));
    }

    [Theory]
    [InlineData(0, double.Epsilon, 4, 5.057621821307283e-7, -1.7976931348623155e308)]
    [InlineData(1, double.Epsilon, 4, 5.057621821307283e-7, -1.7976931348623155e308)]
    [InlineData(0, 1, 6, 3.413070686919303e155, -1.7976931348623153e308)]
    [InlineData(1, 1, 6, 3.413070686919303e155, -1.7976931348623153e308)]
    public void CorrelatedLikelihoodResolvesTheOverflowBoundaryInEitherOrder(int index, double variance,
        double scale, double target, double expected)
    {
        // Either response gives the same half quadratic t² / (18 × scale² × variance).
        // Rounding the multiplier 4/5 or the solve can put it on the wrong side of overflow.
        var train = Tensor.Create(new double[] { 5 * scale, 0, 4 * scale, 3 * scale }, [2, 2]);
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(variance), 0);
        var targets = new double[2];
        targets[index] = target;
        var model = estimator.Fit(train, targets, cancellationToken: Token);
        Assert.Equal(expected, model.LogMarginalLikelihood);

        targets[index] = Math.BitIncrement(target);
        Assert.Throws<OverflowException>(() => estimator.Fit(train, targets, cancellationToken: Token));
        targets[index] = 2 * target;
        Assert.Throws<OverflowException>(() => estimator.Fit(train, targets, cancellationToken: Token));
    }

    [Fact]
    public void SubnormalTrainingVarianceRejectsTrueLikelihoodOverflow()
    {
        // Rounding the variance up from 52.5625 to 53 units would hide this overflow.
        Assert.Throws<OverflowException>(() => GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 0)
            .Fit(Column(7.25), [3.06e-7], cancellationToken: Token));
    }

    [Fact]
    public void SubnormalNoisyLikelihoodMatchesRescalingAfterPivoting()
    {
        // The first two observations are correlated, so the independent third
        // row becomes the second pivot. Scale all covariances by 2^-1074 and
        // responses by 2^-537. Only the determinant term should change.
        var train = Tensor.Create(new double[] { 20.5, 0, 17.25, 0, 0, -22.25 }, [3, 2]);
        double[] targets = [120, -70, 33];
        var reference = GaussianProcessRegressors.Exact(Kernels.Linear(1), 512)
            .Fit(train, targets, cancellationToken: Token);
        var scaled = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 512 * double.Epsilon)
            .Fit(train, Array.ConvertAll(targets, y => Math.ScaleB(y, -537)), cancellationToken: Token);
        var expected = reference.LogMarginalLikelihood - 1.5 * Math.Log(double.Epsilon);
        Assert.Equal(expected, scaled.LogMarginalLikelihood, 5e-13);
    }

    [Fact]
    public void LikelihoodRescalesIndependentRowsSeparatelyAcrossExtremeVariances()
    {
        const double small = 8.25;
        var train = Tensor.Create(new double[] { small, 0, 0, Math.ScaleB(1, 1000) }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 0)
            .Fit(train, [Math.ScaleB(small, -537), Math.ScaleB(1, 463)], cancellationToken: Token);
        // Each response is one standard deviation from zero. The two variances
        // are 8.25² times 2^-1074 and 2^926.
        var logDeterminant = Math.Log(small * small) - 148 * Math.Log(2);
        Assert.Equal(-1 - 0.5 * logDeterminant - Math.Log(2 * Math.PI), model.LogMarginalLikelihood, 1e-13);
    }

    [Fact]
    public void LogNormalizationDecidesWhetherTheLikelihoodOverflowsAtTheMidpoint()
    {
        // 81m = 2^54 - 1, so y = 9m and k = m × 2^-971 give
        // y²/(2k) = 2^1024 - 2^970, exactly the overflow midpoint.
        const double m = 222399981598543;
        const double target = 9 * m;
        var variance = Math.ScaleB(m, -971);
        var x = Column(0);
        var estimator = GaussianProcessRegressors.Exact(Kernels.Constant(variance), 0);
        var model = estimator.Fit(x, [target], cancellationToken: Token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        Assert.Equal(1, Assert.Single(model.Predict(x)) / target, 1e-15);
        Assert.Throws<OverflowException>(() =>
            estimator.Fit(x, [Math.BitIncrement(target)], cancellationToken: Token));

        // Rescaling y and k preserves the quadratic, but now 2πk > 1.
        var scaled = GaussianProcessRegressors.Exact(Kernels.Constant(Math.ScaleB(variance, 924)), 0);
        var scaledTarget = Math.ScaleB(target, 462);
        Assert.Throws<OverflowException>(() => scaled.Fit(x, [scaledTarget], cancellationToken: Token));
        Assert.True(double.IsFinite(scaled.Fit(x, [Math.BitDecrement(scaledTarget)], cancellationToken: Token)
            .LogMarginalLikelihood));
    }

    [Fact]
    public void SmallIndependentResponseCanOutweighTheLogNormalizationAtTheMidpoint()
    {
        // The first row contributes the overflow midpoint. The second has
        // variance just below 32/81. Its quadratic contribution of about 285
        // or 366 competes with the log normalization of about 319.
        const double m = 222399981598543;
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(Math.ScaleB(m, -971)), 0);
        var train = Tensor.Create(new double[] { 1, 0, 0, Math.ScaleB(1, 461) }, [2, 2]);
        var model = estimator.Fit(train, [-9 * m, 15], cancellationToken: Token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        Assert.Throws<OverflowException>(() => estimator.Fit(train, [-9 * m, 17], cancellationToken: Token));
    }

    [Fact]
    public void LogLikelihoodCanFitWhenTheUnhalvedQuadraticOverflows()
    {
        var x = Column(0);
        const double target = 1.4e154;
        var estimator = GaussianProcessRegressors.Exact(Kernels.Constant(1), 0);
        var model = estimator.Fit(x, [target], cancellationToken: Token);
        Assert.Equal(target, model.Predict(x)[0]);
        Assert.Equal(-0.5 * target * target, model.LogMarginalLikelihood);

        // The same problem can arise while adding individually finite terms.
        var identity = Tensor.Create(new double[] { 1, 0, 0, 1 }, [2, 2]);
        var twoRows = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(identity, [1e154, -1e154], cancellationToken: Token);
        Assert.Equal(-1e308, twoRows.LogMarginalLikelihood);
        Assert.Throws<OverflowException>(() => estimator.Fit(x, [2e154], cancellationToken: Token));
    }

    [Theory]
    [InlineData(11, 1, 1e-300, 0)]
    [InlineData(10, -2, 1e-300, 1e-300)]
    [InlineData(40, 1e150, 1, 0)]
    public void GaussianMeanPreservesTinyCrossCovariances(double distance, double target, double variance, double noise)
    {
        // Evaluate in two halves because exp(-800) itself rounds to zero.
        var half = Math.Exp(-0.25 * distance * distance);
        var expected = target * half * half / (1 + noise / variance);
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance, 1), noise)
            .Fit(Column(0), [target], cancellationToken: Token);
        AssertMean(model, Column(distance), expected);
    }

    [Theory]
    [InlineData(1e-25)]
    [InlineData(-1e-17)]
    public void LinearAndSummedKernelMeansPreserveTinyCrossCovariances(double query)
    {
        const double variance = 1e-300;
        var term = Kernels.Linear(variance);
        foreach (var kernel in new[] { term, term + term })
        {
            var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(Column(1), [1], cancellationToken: Token);
            AssertMean(model, Column(query), query);
        }
    }

    [Fact]
    public void AmplifiedSquaredExponentialDifferencesSurviveModelPrediction()
    {
        var length = Math.ScaleB(1, 600);
        var point = Math.ScaleB(1, -600);
        var target = Math.ScaleB(1, 500);
        var kernel = Kernels.SquaredExponential(1, length);
        var model = GaussianProcessRegressors.Exact(kernel, 1)
            .Fit(Column(point, 0), [target, -target], cancellationToken: Token);
        // The antisymmetric training direction has variance 1 to double
        // precision. The correlation difference is 2 exp(-2) × 2^-1200.
        var expected = Math.ScaleB(2 * Math.Exp(-2), -700);
        AssertMean(model, Column(2 * length), expected);
        AssertMean(model, Column(-2 * length), -expected);
    }

    [Theory]
    [InlineData(1e-25)]
    [InlineData(1e-23)]
    public void TinyCrossCovarianceRowsCannotHideARoundedWeight(double q)
    {
        var kernel = Kernels.Linear(1e-300);
        var other = Math.BitDecrement(-q);
        var query = Tensor.Create(new double[] { q, other }, [1, 2]);
        foreach (var reverse in new[] { false, true })
        {
            // y = x₀ + x₁. Both training pivots are normal, but the cross
            // entries either vanish or retain only a few bits.
            var train = Tensor.Create(reverse ? new double[] { 1, 0, 1, 1 } : [1, 1, 1, 0], [2, 2]);
            var model = GaussianProcessRegressors.Exact(kernel, 0)
                .Fit(train, reverse ? [1, 2] : [2, 1], cancellationToken: Token);
            AssertMean(model, query, q + other);
        }
    }

    [Fact]
    public void MeanRefinesWhenNormalCrossEntriesVanishInTheLowerSolve()
    {
        // Up to negligible first-coordinate terms, the responses are the
        // first column of the training covariance. The ideal weights are
        // therefore [1, 0]. A rounded second weight reverses the mean's sign.
        var query = Tensor.Create(new double[] { 1, 0, 0 }, [1, 3]);
        foreach (var reverse in new[] { false, true })
        {
            double[] rows = reverse
                ? [1e-171, 7e153, 0, -1e-187, 7e153, 7e153]
                : [-1e-187, 7e153, 7e153, 1e-171, 7e153, 0];
            var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(Tensor.Create(rows, [2, 3]),
                reverse ? [4.9e307, 9.8e307] : [9.8e307, 4.9e307], cancellationToken: Token);
            AssertMean(model, query, -1e-187);
        }
    }

    [Fact]
    public void AnIndependentNormalCrossEntryCannotHideUnderflowInTheMean()
    {
        const double q = 1e-25;
        var other = Math.BitDecrement(-q);
        var query = Tensor.Create(new double[] { q, other, 1e-40 }, [1, 3]);
        // The third feature has coefficient zero. Its normal cross entry
        // survives even though both entries needed for x₀ + x₁ round to zero.
        foreach (var reverse in new[] { false, true })
        {
            double[] rows = reverse ? [0, 0, 1e40, 1, 0, 0, 1, 1, 0] : [1, 1, 0, 1, 0, 0, 0, 0, 1e40];
            var train = Tensor.Create(rows, [3, 3]);
            var model = GaussianProcessRegressors.Exact(Kernels.Linear(1e-300), 0)
                .Fit(train, reverse ? [0, 1, 2] : [2, 1, 0], cancellationToken: Token);
            AssertMean(model, query, q + other);
        }
    }

    [Fact]
    public void PredictionCombinesTinyAndOrdinaryCovariancesInTheSameRow()
    {
        // The first covariance underflows. Its contribution of 1e-25 must
        // be combined with the second contribution of -3e-25.
        var x = Tensor.Create(new double[] { 1e-150, 0, 0, 1 }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(x, [1, -3e-25], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 1e-175, 1 }, [1, 2]);
        AssertMean(model, query, -2e-25);
    }

    private static void AssertMean(ExactGaussianProcessModel model, Tensor<double> query, double expected)
    {
        var actual = Assert.Single(model.Predict(query));
        Assert.Equal(1, actual / expected, 2e-14);
        var output = new double[1];
        model.PredictInto(query, output);
        Assert.Equal(actual, output[0]);
        Assert.Equal(actual, model.PredictLatent(query).Mean[0]);
        Assert.Equal(actual, model.PredictObservations(query).Mean[0]);
        Assert.Equal(actual, model.PredictJointLatent(query).Mean[0]);
    }

    [Fact]
    public void MixedScaleTrainingRowsRetainBothContributions()
    {
        var x = Tensor.Create(new double[] { 1e100, 0, 0, 1e-100 }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(x, [-1e-200, 1], cancellationToken: Token);
        var mean = model.Predict(x);
        Assert.Equal(-1, mean[0] / 1e-200, 2e-14);
        Assert.Equal(1, mean[1], 2e-14);
        Assert.Equal(-0.5, model.LogMarginalLikelihood / 1e200, 2e-14);
    }

    [Theory]
    [InlineData(1e-120, 0, 1)]
    [InlineData(1e-200, 0, 1)]
    [InlineData(1e-200, 1e200, 0.5)]
    [InlineData(1e-250, 1e200, 0.5)]
    public void AllPredictionPathsKeepTinyTargetsWithLargeKernelVariance(double target, double noise, double fraction)
    {
        // These targets respectively lose low bits in the weight, round it to zero,
        // or underflow even the intermediate forward solve without exponent tracking.
        var x = Column(1);
        foreach (var kernel in new[] { Kernels.Constant(1e200), Kernels.Linear(1e200),
            Kernels.SquaredExponential(1e200, 1) })
        {
            var model = GaussianProcessRegressors.Exact(kernel, noise).Fit(x, [target], cancellationToken: Token);
            var mean = Assert.Single(model.Predict(x));
            Assert.Equal(fraction, mean / target, 2e-14);
            var destination = new double[1];
            model.PredictInto(x, destination);
            Assert.Equal(mean, destination[0]);
            Assert.Equal(mean, model.PredictLatent(x, Token).Mean[0]);
            Assert.Equal(mean, model.PredictObservations(x, Token).Mean[0]);
            Assert.Equal(mean, model.PredictJointLatent(x, Token).Mean[0]);
            Assert.Equal(-0.5 * (Math.Log(1e200 + noise) + Math.Log(2 * Math.PI)),
                model.LogMarginalLikelihood, 1e-12);
        }
    }

    [Fact]
    public void RejectsInvalidConfigurationAndDataAndAllowsEmptyPredictionBatches()
    {
        var kernel = Kernels.Constant(1);
        Assert.Throws<ArgumentNullException>("kernel", () => GaussianProcessRegressors.Exact(null!, 1));
        foreach (var noise in new[] { -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("noiseVariance", () => GaussianProcessRegressors.Exact(kernel, noise));
        }

        var estimator = GaussianProcessRegressors.Exact(kernel, 1);
        Assert.Throws<ArgumentException>("features", () => estimator.Fit(Column(), [], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () =>
            estimator.Fit(Column(double.NaN), [1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () =>
            estimator.Fit(Column(1), [double.PositiveInfinity], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => estimator.Fit(Column(1), [1, 2], cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() =>
            estimator.Fit(Column(1), [1], cancellationToken: new CancellationToken(canceled: true)));
        var model = estimator.Fit(Column(0), [1], cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("features", () => model.PredictLatent(null!, Token));
        Assert.Throws<ArgumentException>("features", () => model.PredictObservations(Column(double.NaN), Token));
        Assert.Throws<ArgumentException>("features", () =>
            model.PredictJointLatent(Tensor.Create(new double[] { 1, 2 }, [1, 2]), Token));
        Assert.Empty(model.Predict(Column()));
        Assert.True(model.PredictLatent(Column(), Token).Variance.IsEmpty);
        Assert.True(model.PredictObservations(Column(), Token).Mean.IsEmpty);
        Assert.Equal(new nint[] { 0, 0 }, model.PredictJointLatent(Column(), Token).Covariance.Lengths.ToArray());
    }

    [Fact]
    public void ChecksMemorySizesAndArithmeticOverflow()
    {
        Assert.Equal(8L * (2 * 9 + 6 + 2 * 3) + 2 * 4 * 3, GaussianProcessRegressors.EstimateExactFitBytes(3, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => GaussianProcessRegressors.EstimateExactFitBytes(1, 0));
        var tooMany = new double[46_341];
        var estimator = GaussianProcessRegressors.Exact(Kernels.Constant(1), 1);
        Assert.Throws<OverflowException>(() => estimator.Fit(Column(tooMany), tooMany, cancellationToken: Token));
        var model = estimator.Fit(Column(1), [2], cancellationToken: Token);
        Assert.Throws<OverflowException>(() => model.PredictJointLatent(Column(tooMany), Token));
        Assert.Throws<OverflowException>(() =>
            GaussianProcessRegressors.Exact(Kernels.Constant(double.MaxValue), double.MaxValue).Fit(Column(1), [1],
                cancellationToken: Token));
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(0, 0, 3)]
    [InlineData(-1041, -10, 1)]
    [InlineData(511, -580, 3)]
    public void MeanRetainsCovarianceRemaindersWhenLargeContributionsCancel(
        int varianceExponent, int targetExponent, double secondCoordinate)
    {
        // The two observations determine the second coefficient and set the first to zero.
        // Each cross-covariance rounds away some or all of the second coordinate. In the
        // last two cases the weights also overflow or underflow when stored as doubles.
        var train = Tensor.Create(new double[] { 1, 1, -1, 1 }, [2, 2]);
        var target = Math.ScaleB(1, targetExponent);
        var kernel = Kernels.Linear(Math.ScaleB(1, varianceExponent));
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(train, [target, target], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 1e16, secondCoordinate }, [1, 2]);
        AssertMean(model, query, target * secondCoordinate);
    }

    [Fact]
    public void MeanRefinesAnAmplifiedZeroWeightInEitherTrainingOrder()
    {
        // y = x₀ + x₁. The weight of the training row [1,0] is exactly zero,
        // but rounding in the solve can leave an error amplified by 1e16.
        var query = Tensor.Create(new double[] { 1e16, -1e16 + 2 }, [1, 2]);
        foreach (var reverse in new[] { false, true })
        {
            var train = Tensor.Create(reverse ? new double[] { 1, 0, 1, 1 } : [1, 1, 1, 0], [2, 2]);
            var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
                .Fit(train, reverse ? [1, 2] : [2, 1], cancellationToken: Token);
            AssertMean(model, query, 2);
        }
    }

    [Theory]
    [InlineData(-560)]
    [InlineData(500)]
    public void MeanRefinementComparesNormsWithoutSquaringThePrediction(int targetExponent)
    {
        var target = Math.ScaleB(1, targetExponent);
        var train = Tensor.Create(new double[] { 1, 1, 1, 0 }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(train, [2 * target, target], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 1e16, -1e16 + 2 }, [1, 2]);
        AssertMean(model, query, 2 * target);
    }

    [Fact]
    public void NegligibleSubnormalCrossEntryKeepsTheOrdinaryPredictionPath()
    {
        // The distant point has a subnormal covariance, but the nearby
        // point alone already gives a projection norm close to one.
        Assert.True(double.IsSubnormal(Math.Exp(-0.5 * 38 * 38)));
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1), 1)
            .Fit(Column(0, 38), [2, 2], cancellationToken: Token);
        var query = Column(0);
        var output = new double[1];
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            model.PredictInto(query, output);
            return output;
        }));
        Assert.Equal(1, output[0], 1e-14);
        Assert.Equal(0.5, model.PredictJointLatent(query, Token).Covariance[0, 0], 1e-14);
    }

    [Fact]
    public void DistantQueriesWithTinyMeansAvoidTheExactKernelRetry()
    {
        const int count = 16;
        var train = Column(Enumerable.Range(0, count).Select(i => (double)i / count).ToArray());
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1), 0.1)
            .Fit(train, Enumerable.Repeat(1.0, count).ToArray(), cancellationToken: Token);
        var query = Column(10, 20);
        var output = new double[2];
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            model.PredictInto(query, output);
            return output;
        }));
        Assert.InRange(output[0], double.Epsilon, 1e-15);
        Assert.InRange(output[1], double.Epsilon, 1e-75);
        Assert.Equal(output[0], model.PredictLatent(query, Token).Mean[0]);
        Assert.Equal(output[1], model.PredictJointLatent(query, Token).Mean[1]);
    }

    [Fact]
    public void JointCovarianceKeepsADistantCorrelationThatALargeFeatureLifts()
    {
        // The training diagonal is 1 + 1 + 2 = 4. The first query's correlation exp(-800.5)
        // is below the range of a double. The second query's covariance 2^511 lifts it.
        var kernel = Kernels.Linear(1) + Kernels.SquaredExponential(1, 1);
        var fit = GaussianProcessRegressors.Exact(kernel, noiseVariance: 2)
            .Fit(Tensor.Create([1.0, 0], [1, 2]), [1.0], cancellationToken: Token);
        var joint = fit.PredictJointLatent(Tensor.Create([0, 40, Math.ScaleB(1, 511), 0], [2, 2]), Token);
        var root = Math.Exp(-400.25);
        var expected = -root * Math.ScaleB(root, 509);
        Assert.Equal(expected, joint.Covariance[0, 1], -1e-12 * expected);
    }

    [Fact]
    public void MeanOnlyPredictionAllowsOverflowingIntermediateCrossCovariances()
    {
        var kernel = Kernels.Linear(1);
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(Column(2), [1], cancellationToken: Token);
        var query = Column(4, 1e308, -1e308, 0);
        double[] expected = [2, 5e307, -5e307, 0];
        Assert.Equal(expected, model.Predict(query));
        var output = new double[expected.Length];
        model.PredictInto(query, output);
        Assert.Equal(expected, output);

        // A caller requesting the covariance itself still needs finite entries.
        Assert.Throws<OverflowException>(() => kernel.Cross(new([1e308], [1, 1]), new([2], [1, 1]), new double[1]));
        Assert.Throws<OverflowException>(() => model.PredictLatent(query, Token));
        var tooLarge = GaussianProcessRegressors.Exact(kernel, 0).Fit(Column(2), [4], cancellationToken: Token);
        Assert.Throws<OverflowException>(() => tooLarge.Predict(query));
    }

    [Fact]
    public void MeanOnlyPredictionCombinesOverflowingCrossTermsBeforeRounding()
    {
        // The observations determine f(x) = x₁. The two large contributions
        // cancel even though neither cross-covariance fits in a double.
        var train = Tensor.Create(new double[] { 2, 1, -2, 1 }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [1, 1], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 1e308, 3, -1e308, -5 }, [2, 2]);
        Assert.Equal<double>([3, -5], model.Predict(query));
    }

    [Fact]
    public void MeanRefinementDoesNotRequireARepresentablePriorVariance()
    {
        var train = Tensor.Create(new double[] { 1, 1, 1, 0 }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [2, 1], cancellationToken: Token);
        var next = Math.BitIncrement(-1e300);
        // Both prior variances overflow. Only the mean was requested.
        var query = Tensor.Create(new double[] { 1e300, -1e300, 1e300, next }, [2, 2]);
        Assert.Equal<double>([0, 1e300 + next], model.Predict(query));
    }

    [Fact]
    public void MeanRetriesOverflowFromASpuriousWeightButRejectsAnUnrepresentablePrediction()
    {
        var train = Tensor.Create(new double[] { 1, 1, 1, 0 }, [2, 2]);
        var target = Math.ScaleB(1, 500);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0)
            .Fit(train, [2 * target, target], cancellationToken: Token);
        var zero = Tensor.Create(new double[] { 1e300, -1e300 }, [1, 2]);
        var overflow = Tensor.Create(new double[] { 1e300, 0 }, [1, 2]);
        Assert.Equal(0, Assert.Single(model.Predict(zero)));
        Assert.Throws<OverflowException>(() => model.Predict(overflow));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void AllPredictionPathsResolveTheLastFiniteMeanDespiteRoundedWeights(double sign)
    {
        // f(q) = y q / x. At q = 2^512 even an exact product with the stored
        // weight gives ±double.MaxValue, while the true magnitude is 2^1024.
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(0.625), 0)
            .Fit(Column(Math.ScaleB(1, 510)), [Math.ScaleB(sign, 1022)], cancellationToken: Token);
        var q = Math.ScaleB(1, 512);
        var finite = Column(Math.BitDecrement(q));
        var expected = sign * double.MaxValue;
        var output = new double[1];
        Assert.Equal(expected, Assert.Single(model.Predict(finite)));
        model.PredictInto(finite, output);
        Assert.Equal(expected, output[0]);
        Assert.Equal(expected, model.PredictLatent(finite, Token).Mean[0]);
        Assert.Equal(expected, model.PredictObservations(finite, Token).Mean[0]);
        Assert.Equal(expected, model.PredictJointLatent(finite, Token).Mean[0]);

        var overflow = Column(q);
        Assert.Throws<OverflowException>(() => model.Predict(overflow));
        Assert.Throws<OverflowException>(() => model.PredictInto(overflow, output));
        Assert.Throws<OverflowException>(() => model.PredictLatent(overflow, Token));
        Assert.Throws<OverflowException>(() => model.PredictObservations(overflow, Token));
        Assert.Throws<OverflowException>(() => model.PredictJointLatent(overflow, Token));
    }

    [Fact]
    public void MeanIsRefinedWhereTheTermsOfACovarianceCancel()
    {
        // The linear term cancels all but a small part of the squared exponential in each covariance, and rounding
        // changes that part. Swapping the first two features swaps the rows and leaves the query unchanged, so the
        // covariances are equal and opposite targets give a zero mean.
        var estimator = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1) + Kernels.Linear(1.8084240588695486e-117), 1);
        var train = Tensor.Create([23.1, 0.1, 1, 0.1, 23.1, 1], [2, 3]);
        var query = Tensor.Create([0.0, 0, -1], [1, 3]);
        Check([1e135, -1e135], 0);

        // From arithmetic with 80 digits.
        Check([1e135, -1e135 * (1 - Math.ScaleB(1, -20))], 86232.36106309245);

        // The covariances are normal, but the mean is not. The model then scales the covariances first.
        estimator = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1) + Kernels.Linear(1.2654836527840454e-211), 1);
        train = Tensor.Create([31.1, 0.1, 1, 0.1, 31.1, 1], [2, 3]);
        Check([1e-87, -1e-87], 0);

        void Check(double[] targets, double expected)
        {
            var model = estimator.Fit(train, targets, cancellationToken: Token);
            Assert.Equal(expected, Assert.Single(model.Predict(query)));
            Assert.Equal(expected, model.PredictLatent(query).Mean[0]);
            Assert.Equal(expected, model.PredictJointLatent(query).Mean[0]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MeanDoesNotDependOnTheOrderOfManyFeatures(bool reverse)
    {
        // Each row has one large feature, first or last but one, and 1,024 small ones. Reversing the targets has the
        // same effect as moving the large features.
        const int count = 1026;
        var train = new double[2 * count];
        Array.Fill(train, 2.3e-7);
        (train[0], train[count - 1], train[^2], train[^1]) = (23.1, 1, 23.1, 1);
        var query = new double[count];
        query[^1] = -1;
        var linear = Math.Exp(-0.5 * (23.1 * 23.1 + 4)) * (1 - 1e-6);
        double[] targets = reverse ? [-0.96 * 1e135, 1e135] : [1e135, -0.96 * 1e135];
        var model = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(1, 1) + Kernels.Linear(linear), 1)
            .Fit(Tensor.Create(train, [2, count]), targets, cancellationToken: Token);
        var point = Tensor.Create(query, [1, count]);

        // From arithmetic with 80 digits. A mean that is accepted without refinement can have an error of 2^-14.
        const double Expected = 36348794609.81128;
        Assert.Equal(Expected, Assert.Single(model.Predict(point)), Expected * 1e-4);
        Assert.Equal(Expected, model.PredictLatent(point, Token).Mean[0], Expected * 1e-4);
        Assert.Equal(Expected, model.PredictJointLatent(point, Token).Mean[0], Expected * 1e-4);
    }

    [Fact]
    public void MeanRefinesRoundedWeightsWhenNonOrthogonalTrainingContributionsCancel()
    {
        // f(x) = x[1]. The two weights should both be 1/3, but solving through
        // Cholesky can leave a one-ulp difference amplified by the first coordinate.
        var train = Tensor.Create(new double[] { 1, 1, -1, 2 }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1), 0).Fit(train, [1, 2], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 1e16, 1 }, [1, 2]);
        AssertMean(model, query, 1);
    }

    [Fact]
    public void MeanRetainsAnInterceptBelowTheRoundedCrossCovariances()
    {
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(1) + Kernels.Constant(1), 0)
            .Fit(Column(1, -1), [1, 1], cancellationToken: Token);
        AssertMean(model, Column(-1e16), 1);
    }

    [Theory]
    [InlineData(7.25, 1e-8, 0)]
    [InlineData(5.75, -1e-12, 0)]
    [InlineData(-7.25, 1e-8, 64)]
    public void SingleObservationMeanUsesTheUnroundedSubnormalTrainingVariance(
        double x, double target, int noiseUnits)
    {
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), noiseUnits * double.Epsilon)
            .Fit(Column(x), [target], cancellationToken: Token);
        // Cancel the common double.Epsilon before evaluating k(q,x)y/(k(x,x) + noise).
        // For example, 7.25² is 52.5625 but the stored diagonal rounds to 53 units.
        var expected = target * (x * x / (x * x + noiseUnits));
        AssertMean(model, Column(x), expected);
        AssertMean(model, Column(1e8 * x), 1e8 * expected);
        // The stored cross-covariance rounds to zero at this query.
        AssertMean(model, Column(-x / 1024), -expected / 1024);
    }

    [Fact]
    public void SubnormalIndependentTrainingRowsRefineEvenWhenTheRoundedCrossCovariancesVanish()
    {
        // Both diagonal entries round from 68.0625 to 68 units of double.Epsilon.
        // Each training row fixes its own coefficient independently.
        const double x = 8.25;
        const double target = 1e-8;
        var train = Tensor.Create(new double[] { x, 0, 0, x }, [2, 2]);
        var model = GaussianProcessRegressors.Exact(Kernels.Linear(double.Epsilon), 0)
            .Fit(train, [target, 0], cancellationToken: Token);
        AssertMean(model, Tensor.Create(new double[] { x, 0 }, [1, 2]), target);
        AssertMean(model, Tensor.Create(new double[] { -x / 1024, 0 }, [1, 2]), -target / 1024);
    }

    private static Tensor<double> Column(params double[] data) => Tensor.Create(data, [data.Length, 1]);
}
