// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

/// <summary>
/// Predictions so far from every training row that the covariances lose range. The expected values come from the
/// exact calculation, which <see cref="Exact"/> always runs.
/// </summary>
public sealed class DistantQueryTests
{
    private const double LengthScale = 0.2;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // In length scales from the nearest row. The covariances first lose range at about 24, the mean rounds to
    // zero at about 39, and the kernel treats a covariance as zero beyond about 67.
    public static TheoryData<double> Distances => [24, 30, 36, 37.5, 38, 38.5, 39.5, 45, 60, 66.9, 67.5, 100];

    [Theory]
    [MemberData(nameof(Distances))]
    public void DistantPredictionsAllocateOnlyTheirResults(double distance)
    {
        // 100 rows over 200 length scales. The covariances with most of them round to zero.
        var (x, y) = Curve(count: 100, range: 40);
        var model = GaussianProcess.Exact(Kernels.SquaredExponential(1, LengthScale), 0.01)
            .Fit(Column(x), y, cancellationToken: Token);
        var query = Column(x[^1] + distance * LengthScale);
        var output = new double[1];
        Assert.Equal(0, Allocated(() =>
        {
            model.PredictInto(query, output);
            return output;
        }));
        Assert.Equal(ResultBytes(), Allocated(() => model.PredictLatent(query)));
        Assert.Equal(ResultBytes(), Allocated(() => model.PredictObservations(query)));
    }

    [Theory]
    [MemberData(nameof(Distances))]
    public void DistantPredictionsMatchTheExactCalculation(double distance)
    {
        var smooth = Kernels.SquaredExponential(1, LengthScale);
        foreach (var kernel in new[] { smooth, smooth + Kernels.SquaredExponential(0.3, 0.45 * LengthScale) })
        {
            // Rows close together, and rows so far apart that most covariances round to zero.
            foreach (var range in new[] { 0.1, 1, 16 })
            {
                foreach (var noise in new[] { 0.01, 1e-5 })
                {
                    var (x, y) = Curve(count: 8, range);
                    Check(kernel, noise, x, y, x[^1] + distance * LengthScale);
                }
            }
        }
    }

    [Theory]
    [InlineData(1e200, 1)]
    [InlineData(1e-100, 1)]
    [InlineData(1e-180, 1)] // The weights lift covariances that round to zero even after scaling.
    [InlineData(1, 1e150)]
    [InlineData(1, 1e-100)]
    public void DistantPredictionsMatchTheExactCalculationAcrossScales(double variance, double targetScale)
    {
        var kernel = Kernels.SquaredExponential(variance, LengthScale);
        foreach (var count in new[] { 1, 8 })
        {
            var (x, y) = Curve(count, range: 16);
            TensorPrimitives.Multiply(y, targetScale, y);
            foreach (var distance in Enumerable.Range(20, 35))
            {
                Check(kernel, 0.01 * variance, x, y, x[^1] + distance * LengthScale);
            }
        }
    }

    [Fact]
    public void DistantMeansThatNearlyCancelAreStillRefined()
    {
        // The query is as far from (1, 0) as from (-1, 0). Their weights differ only in sign, apart from the excess
        // of 2^-40 in one response. The third row is too far away to matter, but its covariance rounds to zero.
        var excess = Math.ScaleB(1, -40);
        var x = Tensor.Create(new double[] { 1, 0, -1, 0, 0, -20 }, [3, 2]);
        var model = GaussianProcess.Exact(Kernels.SquaredExponential(1, 1), 0.5)
            .Fit(x, [1 + excess, -1, 0], cancellationToken: Token);
        var query = Tensor.Create(new double[] { 0, 30 }, [1, 2]);
        var expected = excess * Math.Exp(-450.5) / (1.5 + Math.Exp(-2));
        Assert.Equal(0, Math.Exp(-0.5 * 50 * 50));
        Assert.Equal(1, Assert.Single(model.Predict(query)) / expected, 1e-12);
        Assert.Equal(1, model.PredictLatent(query).Mean[0] / expected, 1e-12);
    }

    [Fact]
    public void DistantMeansWithAWeightThatIsOnlyRoundingErrorAreStillRefined()
    {
        // The responses are the first column of the training covariance, so the exact weight of the nearest row is
        // about zero. Its rounded weight would dominate the mean, because the other covariances are far smaller.
        // The covariance with the third row rounds to zero.
        const double noise = 0.01;
        double[] x = [0, LengthScale, -20 * LengthScale];
        double[] y = [1 + noise, Math.Exp(-0.5), 0];
        Assert.Equal(0, Math.Exp(-0.5 * 51 * 51));
        Check(Kernels.SquaredExponential(1, LengthScale), noise, x, y, 31 * LengthScale, tolerance: 1e-14);
    }

    [Theory]
    [InlineData(1e-9)]
    [InlineData(1e-11)]
    public void IllConditionedFitsRefineAVarianceOnlyWhereItCanDifferFromThePrior(double noise)
    {
        // Responses of zero have a mean of zero, so only the variances can need exact arithmetic, which allocates.
        var (x, _) = Curve(count: 8, range: 0.2);
        var kernel = Kernels.SquaredExponential(1.3, LengthScale);
        var model = GaussianProcess.Exact(kernel, noise).Fit(Column(x), new double[8], cancellationToken: Token);
        foreach (var distance in new[] { 12.0, 24, 38, 50, 80 })
        {
            var query = Column(x[^1] + distance * LengthScale);
            Assert.Equal(1.3, model.PredictLatent(query).Variance[0]);
            Assert.Equal(ResultBytes(), Allocated(() => model.PredictLatent(query)));
        }

        var near = Column(x[^1] + 0.5 * LengthScale);
        Assert.InRange(model.PredictLatent(near).Variance[0], 1e-12, 1);
        Assert.NotEqual(ResultBytes(), Allocated(() => model.PredictLatent(near)));
    }

    [Fact]
    public void IllConditionedFitsRefineADistantMeanUntilItRoundsToZero()
    {
        var (x, y) = Curve(count: 8, range: 0.2);
        var kernel = Kernels.SquaredExponential(1, LengthScale);
        var model = GaussianProcess.Exact(kernel, 1e-9).Fit(Column(x), y, cancellationToken: Token);
        foreach (var distance in new[] { 40.0, 50, 80 })
        {
            var query = Column(x[^1] + distance * LengthScale);
            Assert.Equal(0, model.PredictLatent(query).Mean[0]);
            Assert.Equal(ResultBytes(), Allocated(() => model.PredictLatent(query)));
        }

        Check(kernel, 1e-9, x, y, x[^1] + 30 * LengthScale, tolerance: 1e-14);
        Check(kernel, 1e-9, x, y, x[^1] + 38 * LengthScale, tolerance: 1e-14);
    }

    [Fact]
    public void ALinearFunctionThatTheDataDeterminesKeepsZeroVarianceWhereACovarianceLosesRange()
    {
        // Two noiseless rows fix both slopes, so the whole prior variance is explained however small the query is.
        var x = Tensor.Create(new double[] { 1, 0, 0, 1 }, [2, 2]);
        double[] point = [1e-310, 1e-130];
        var query = Tensor.Create(point, [1, 2]);
        var model = GaussianProcess.Exact(Kernels.Linear(1), 0).Fit(x, [2, 3], cancellationToken: Token);
        var latent = model.PredictLatent(query);
        Assert.Equal(0, latent.Variance[0]);
        Assert.Equal(1, latent.Mean[0] / 3e-130, 1e-14);
        Assert.Equal(latent.Mean[0], Assert.Single(model.Predict(query)));
    }

    [Fact]
    public void MeansFromCovariancesWhoseTermsCancelAreStillRefined()
    {
        // The linear term cancels all but a small part of the squared exponential in the first two rows, and that part
        // is mostly rounding error. Swapping the first two features swaps those rows and leaves the query unchanged, so
        // the mean is zero. The covariance with the third row rounds to zero.
        var kernel = Kernels.SquaredExponential(1, 1) + Kernels.Linear(1.8084240588695486e-117);
        var x = Tensor.Create(new double[] { 23.1, 0.1, 1, 0.1, 23.1, 1, 35, 35, 0 }, [3, 3]);
        double[] point = [0, 0, -1];
        var query = Tensor.Create(point, [1, 3]);
        var model = GaussianProcess.Exact(kernel, 1).Fit(x, [1e135, -1e135, 0], cancellationToken: Token);
        Assert.Equal(0, Assert.Single(model.Predict(query)));
        Assert.Equal(0, model.PredictLatent(query).Mean[0]);
        Assert.Equal(0, model.PredictJointLatent(query).Mean[0]);
    }

    [Fact]
    public void RepeatedQueriesOfALinearKernelShareOneVarianceWhereACovarianceLosesRange()
    {
        // The first feature squared lies halfway between two doubles, and the second adds too little to show.
        var x = Tensor.Create(new double[] { 0, 0, 1 }, [1, 3]);
        double[] point = [134217727, 1e-9, 1e-310];
        var model = GaussianProcess.Exact(Kernels.Linear(1), 0).Fit(x, [1], cancellationToken: Token);
        CheckRepeated(model, Tensor.Create([.. point, .. point], [2, 3]), 18014398241046530);
        Assert.Equal(18014398241046530, model.PredictLatent(Tensor.Create(point, [1, 3])).Variance[0]);
    }

    [Theory]
    [InlineData(0, 0.01, 37.5)]
    [InlineData(0, 1e-9, 12)] // An ill-conditioned fit refines variances that have lost no range.
    [InlineData(700, 1e-9, 12)]
    [InlineData(-700, 1e-9, 12)]
    public void AVarianceJustBelowTheMidpointOfTwoDoublesRoundsDown(int power, double relativeNoise, double nearest)
    {
        // In units of 2^power the exact prior variance is 1.5 + 3 × 2^-53, which rounds up to an even significand. The
        // training data reduce it by far less than one unit in the last place, but still take it below the midpoint.
        var unit = Math.ScaleB(1, power);
        var noise = relativeNoise * unit;
        var kernel = Kernels.SquaredExponential(unit, LengthScale)
            + Kernels.SquaredExponential((0.5 + 3 * Math.ScaleB(1, -53)) * unit, LengthScale);
        var (x, y) = Curve(count: 8, range: 0.2);
        var model = GaussianProcess.Exact(kernel, noise).Fit(Column(x), new double[8], cancellationToken: Token);
        foreach (var distance in new[] { nearest, 38, 45, 50, 51, 52, 53, 54, 60, 66 })
        {
            var point = x[^1] + distance * LengthScale;
            var expected = Exact(kernel, noise, x, y, Column(point), 0, 0).Covariance;

            // A few tens of length scales away, the exact calculation can no longer tell the reduction from zero.
            if (distance == nearest || distance == 66)
            {
                Assert.Equal(distance == 66 ? 2 : 1, (expected / unit - 1.5) * Math.ScaleB(1, 52));
            }

            Assert.Equal(expected, model.PredictLatent(Column(point)).Variance[0]);
            CheckRepeated(model, Column(point, point), expected);
        }

        // Responses of zero have a mean of zero, and this variance needs no exact arithmetic.
        var query = Column(x[^1] + nearest * LengthScale);
        Assert.Equal(ResultBytes(), Allocated(() => model.PredictLatent(query)));
    }

    [Fact]
    public void JointPredictionsOfDistantQueriesMatchTheExactCalculation()
    {
        var (x, y) = Curve(count: 8, range: 16);
        var kernel = Kernels.SquaredExponential(1, LengthScale);
        double[] points = [x[^1] + 30 * LengthScale, x[^1] + 31 * LengthScale, x[^1] + 0.5 * LengthScale];
        var query = Column(points);
        var model = GaussianProcess.Exact(kernel, 0.01).Fit(Column(x), y, cancellationToken: Token);
        var joint = model.PredictJointLatent(query);
        var marginal = model.PredictLatent(query);
        for (var i = 0; i < points.Length; i++)
        {
            Assert.Equal(marginal.Mean[i], joint.Mean[i]);
            Assert.Equal(marginal.Variance[i], joint.Covariance[i, i]);
            for (var j = 0; j < i; j++)
            {
                var expected = Exact(kernel, 0.01, x, y, query, i, j).Covariance;
                Assert.NotEqual(0, expected);
                Assert.Equal(1, joint.Covariance[i, j] / expected, 1e-14);
                Assert.Equal(joint.Covariance[i, j], joint.Covariance[j, i]);
            }
        }
    }

    // The difference of two identical predictions has zero variance only if all four entries agree.
    private static void CheckRepeated(ExactGaussianProcessModel model, Tensor<double> queries, double variance)
    {
        var covariance = model.PredictJointLatent(queries).Covariance;
        Assert.Equal(variance, covariance[0, 0]);
        Assert.Equal(variance, covariance[0, 1]);
        Assert.Equal(variance, covariance[1, 0]);
        Assert.Equal(variance, covariance[1, 1]);
    }

    // A mean from rounded weights carries their error, near the training rows and far from them alike.
    private static void Check(Kernel kernel, double noise, double[] x, double[] y, double point, double tolerance = 1e-10)
    {
        var query = Column(point);
        var model = GaussianProcess.Exact(kernel, noise).Fit(Column(x), y, cancellationToken: Token);
        var (mean, variance) = Exact(kernel, noise, x, y, query, 0, 0);
        var latent = model.PredictLatent(query);

        // Subnormal numbers are double.Epsilon apart.
        Assert.Equal(mean, latent.Mean[0], Math.Max(tolerance * Math.Abs(mean), 2 * double.Epsilon));
        Assert.Equal(variance, latent.Variance[0]);
        Assert.Equal(latent.Mean[0], Assert.Single(model.Predict(query)));
        Assert.Equal(latent.Mean[0], model.PredictJointLatent(query).Mean[0]);
        Assert.Equal(latent.Variance[0] + noise, model.PredictObservations(query).Variance[0]);
    }

    // The mean at the first query row and its covariance with the second.
    private static (double Mean, double Covariance) Exact(Kernel kernel, double noise, double[] x, double[] y,
        Tensor<double> query, int first, int second)
    {
        var n = x.Length;
        var matrix = new double[n * n];
        kernel.Symmetric(Column(x), matrix);
        for (var i = 0; i < n; i++)
        {
            matrix[i * n + i] += noise;
        }

        var (factor, permutation) = CholeskyFactorization.CreatePivoted<double>(new(matrix, [n, n]), 0);
        var training = Array.ConvertAll(permutation, i => x[i]);
        var targets = Array.ConvertAll(permutation, i => y[i]);
        var halfQuadratic = 0.5 * TensorPrimitives.Dot<double>(targets, factor.Solve(targets));
        var system = new TrainingSystem(kernel, noise, training, 1, factor);
        return (system.RefineMean(query, first, targets, Math.ILogB(halfQuadratic) + 1),
            QueryProjection.Covariance(new KernelProjection(system, query, first), new KernelProjection(system, query, second)));
    }

    // The result of one query, from a training row close enough to need no exact arithmetic.
    private static long ResultBytes()
    {
        var model = GaussianProcess.Exact(Kernels.SquaredExponential(1, LengthScale), 0.01)
            .Fit(Column(0), [1], cancellationToken: Token);
        var query = Column(0.1);
        return Allocated(() => model.PredictLatent(query));
    }

    // AllocationCounter protects a count only until the thread allocates. After that, a background collection can add the
    // unused part of the thread's block to it. Exact arithmetic would add to every run, so the smallest count still shows
    // it. It also leaves out the scratch storage that the first run rents. KeepAlive
    // stops the compiler from removing a result that nothing uses.
    private static long Allocated(Func<object> call)
    {
        var least = long.MaxValue;
        for (var i = 0; i < 10; i++)
        {
            var before = AllocationCounter.Start();
            GC.KeepAlive(call());
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return least;
    }

    private static (double[] X, double[] Y) Curve(int count, double range)
    {
        var x = Enumerable.Range(0, count).Select(i => range * i / count).ToArray();
        return (x, Array.ConvertAll(x, v => Math.Sin(2 * Math.PI * v) + 0.5));
    }

    private static Tensor<double> Column(params double[] data) => Tensor.Create(data, [data.Length, 1]);
}
