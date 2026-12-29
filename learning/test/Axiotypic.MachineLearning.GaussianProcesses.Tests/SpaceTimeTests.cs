// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;
using static Axiotypic.MachineLearning.GaussianProcesses.DenseSystem;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>A covariance in space times one in time, against two references that use neither kernels nor this fit.</summary>
public sealed class SpaceTimeTests
{
    private const double Variance = 1.7;
    private const double SpaceScale = 4;
    private const double TimeScale = 2.5;
    private const double Noise = 0.3;
    private static readonly double[][] s_sites = [[0, 0], [3, 4], [-1, 2]];
    private static readonly double[] s_times = [0, 1, 2.5, 3, 6];
    private static readonly string[] s_names = ["east", "north", "day"];
    private static readonly string[] s_space = ["east", "north"];
    private static readonly string[] s_day = ["day"];

    // One response per site at each time.
    private static readonly double[][] s_y =
        [[0.4, -1.1, 0.9], [1.3, -0.2, 1.8], [0.1, 0.6, -0.7], [-0.9, 0.3, 0.2], [2.1, -1.4, 0.5]];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Kernel Separable =>
        Kernels.Exponential(Variance, SpaceScale).OnColumns([0, 1]) * Kernels.Exponential(1, TimeScale).OnColumns([2]);

    // On a complete grid the training matrix is Kₜ ⊗ Kₛ + σ²I. The reference builds both small matrices and multiplies
    // them out. The new points lie at new sites and times as well as at old ones.
    [Fact]
    public void ACompleteGridMatchesAKroneckerReference()
    {
        var (n, m) = (s_times.Length, s_sites.Length);
        double[] y = [.. s_y.SelectMany(row => row)];
        double[][] newSites = [s_sites[1], [2, 2]];
        double[] newTimes = [2.5, 4, 7];
        var training = Kronecker(InTime(s_times, s_times), InSpace(s_sites, s_sites));
        for (var i = 0; i < n * m; i++)
        {
            training[i][i] += Noise;
        }

        var cross = Kronecker(InTime(newTimes, s_times), InSpace(newSites, s_sites));
        var prior = Kronecker(InTime(newTimes, newTimes), InSpace(newSites, newSites));
        var (weights, logDeterminant) = Eliminate(training, y);
        double[][] solved = [.. cross.Select(row => Solve(training, row))];

        var model = GaussianProcessRegressors.Exact(Separable, Noise).Fit(Grid(s_sites, s_times), y, cancellationToken: Token);
        var joint = model.PredictJointLatent(Grid(newSites, newTimes), Token);
        Assert.Equal(-0.5 * (Dot(weights, y) + logDeterminant + n * m * Math.Log(2 * Math.PI)),
            model.LogMarginalLikelihood, 1e-12);
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(Dot(cross[i], weights), joint.Mean[i], 1e-13);
            for (var j = 0; j < 6; j++)
            {
                Assert.Equal(prior[i][j] - Dot(cross[i], solved[j]), joint.Covariance[i, j], 1e-13);
            }
        }
    }

    // The columns can move and so can the rows, if every kernel is told where its columns are.
    [Fact]
    public void RowAndColumnOrderDoNotMatter()
    {
        var x = Split(Grid(s_sites, s_times));
        double[] y = [.. s_y.SelectMany(row => row)];
        var expected = Fit(Separable, x, y).PredictLatent(Rows(3, 1, 1, 4, 3, 4, 9), Token);
        int[] order = [7, 2, 14, 0, 11, 5, 9, 1, 13, 4, 8, 3, 12, 6, 10];
        double[][] shuffled = [.. order.Select(i => (double[])[x[i][2], 99 - i, x[i][1], x[i][0]])];
        string[] moved = ["day", "batch", "north", "east"];
        var named = Kernels.Exponential(Variance, SpaceScale).OnColumns(s_space, moved)
            * Kernels.Exponential(1, TimeScale).OnColumns(s_day, moved);
        Assert.Equal(moved, named.FeatureNames);

        // No kernel reads the batch, so its value has no effect.
        var actual = Fit(named, shuffled, [.. order.Select(i => y[i])])
            .PredictLatent(Rows(4, 4, 0, 1, 1, 9, -5, 4, 3), Token);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(expected.Mean[i], actual.Mean[i], 1e-14);
            Assert.Equal(expected.Variance[i], actual.Variance[i], 1e-14);
        }
    }

    // An exponential covariance in time makes the sites a first-order autoregression: between times a and b, with
    // φ = exp(-(b - a) / ℓ), the next state is φ times the last one plus noise with covariance (1 - φ²) Kₛ. A filter
    // that knows only that must agree with the Gaussian process at every step.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExponentialInTimeMatchesAMatrixFilter(bool irregular)
    {
        // Site 0 is missing at one time, two sites at another, and every site at the time 3.
        bool Observed(int time, int site) => !irregular
            || (time, site) is not ((1, 0) or (2, 1) or (2, 2) or (3, 0) or (3, 1) or (3, 2));

        var kernel = InSpace(s_sites, s_sites);
        var mean = new double[3];
        var covariance = Matrix(3, 3, (i, j) => kernel[i][j]);
        var logDensity = 0.0;
        var (x, y) = (new List<double[]>(), new List<double>());
        for (var t = 0; t < s_times.Length; t++)
        {
            if (t > 0)
            {
                var decay = Math.Exp(-(s_times[t] - s_times[t - 1]) / TimeScale);
                mean = [.. mean.Select(value => decay * value)];
                var last = covariance;
                covariance = Matrix(3, 3, (i, j) => decay * decay * last[i][j] + (1 - decay * decay) * kernel[i][j]);
            }

            if (x.Count > 0)
            {
                Check(mean, covariance, t);
            }

            int[] sites = [.. Enumerable.Range(0, 3).Where(site => Observed(t, site))];
            if (sites.Length > 0)
            {
                (mean, covariance, var density) = Update(mean, covariance, sites, [.. sites.Select(site => s_y[t][site])]);
                logDensity += density;
                x.AddRange(sites.Select(site => (double[])[.. s_sites[site], s_times[t]]));
                y.AddRange(sites.Select(site => s_y[t][site]));
            }

            var model = Check(mean, covariance, t);
            Assert.Equal(logDensity, model.LogMarginalLikelihood, 1e-12);
        }

        Assert.Equal(irregular ? 9 : 15, y.Count);

        // Compares every site at one time with the Gaussian process fitted to the measurements so far.
        ExactGaussianProcessModel Check(double[] mean, double[][] covariance, int time)
        {
            var model = Fit(Separable, [.. x], [.. y]);
            var joint = model.PredictJointLatent(Grid(s_sites, [s_times[time]]), Token);
            var observed = model.PredictObservations(Grid(s_sites, [s_times[time]]), Token);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(mean[i], joint.Mean[i], 1e-13);
                Assert.Equal(covariance[i][i] + Noise, observed.Variance[i], 1e-13);
                for (var j = 0; j < 3; j++)
                {
                    Assert.Equal(covariance[i][j], joint.Covariance[i, j], 1e-13);
                }
            }

            return model;
        }
    }

    // Two rows at one place and time, and a product that is far below the range of a double for distant rows.
    [Fact]
    public void RankChecksAndDistantQueriesStillWork()
    {
        double[][] repeated = [[0, 0, 0], [3, 4, 1], [0, 0, 0]];
        Assert.Throws<InvalidOperationException>(() => GaussianProcessRegressors.Exact(Separable, 0)
            .Fit(Rows(3, [.. repeated.SelectMany(row => row)]), [1, 2, 1], cancellationToken: Token));
        var noisy = Fit(Separable, repeated, [1, 2, 1.5]);
        var joint = noisy.PredictJointLatent(Rows(3, 1, 1, 1, 1, 1, 1), Token);
        Assert.Equal(joint.Covariance[0, 0], joint.Covariance[0, 1]);
        Assert.Equal(joint.Mean[0], joint.Mean[1]);

        // Without noise the curve passes through the measurements.
        var exact = GaussianProcessRegressors.Exact(Separable, 0)
            .Fit(Grid(s_sites, s_times), [.. s_y.SelectMany(row => row)], cancellationToken: Token);
        var at = exact.PredictLatent(Rows(3, 3, 4, 2.5), Token);
        Assert.Equal(s_y[2][1], at.Mean[0], 1e-15);
        Assert.Equal(0, at.Variance[0]);

        // Each factor is e^-500 at this distance from the nearest row, and their product is e^-1000.
        var single = Fit(Separable, [[0, 0, 0]], [1e150]);
        var far = single.PredictLatent(Rows(3, 500 * SpaceScale, 0, 500 * TimeScale), Token);
        Assert.Equal(Math.Exp(Math.Log(1e150 * Variance / (Variance + Noise)) - 1000), far.Mean[0], 1e-10 * far.Mean[0]);
        Assert.Equal(Variance, far.Variance[0], 1e-15);
    }

    [Fact]
    public void ProductsWorkWithATrendAndAnUnknownScale()
    {
        // The trend uses every column. Its kernel form selects the columns one by one.
        var x = Split(Grid(s_sites, s_times));
        double[] y = [.. s_y.SelectMany(row => row)];
        double[] means = [0, 0, 0, 0];
        double[] variances = [2, 0.1, 0.2, 0.3];
        var trend = LinearTrend.Independent(means, variances);
        var combined = Separable + Kernels.Constant(2) + Kernels.Linear(0.1).OnColumns([0])
            + Kernels.Linear(0.2).OnColumns([1]) + Kernels.Linear(0.3).OnColumns([2]);
        var query = Rows(3, 1, 1, 4, -300, 250, 900);
        var expected = Fit(combined, x, y);
        var actual = GaussianProcessRegressors.Exact(Separable, Noise, trend)
            .Fit(Grid(s_sites, s_times), y, cancellationToken: Token);
        Assert.Equal(expected.LogMarginalLikelihood, actual.LogMarginalLikelihood, 1e-12);
        var (first, second) = (expected.PredictJointLatent(query, Token), actual.PredictJointLatent(query, Token));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(1, second.Mean[i] / first.Mean[i], 1e-11);
            Assert.Equal(1, second.Covariance[i, i] / first.Covariance[i, i], 1e-11);
        }

        var scaled = GaussianProcessRegressors.UnknownScale([Separable, Kernels.Exponential(1, 2)], [1, 1], 0.2,
            new VarianceScalePrior(4, 1)).Fit(Grid(s_sites, s_times), y, cancellationToken: Token);
        Assert.Equal(1, scaled.Candidates.Sum(candidate => candidate.PosteriorMass), 1e-15);
    }

    [Fact]
    public void AFitRejectsAMatrixWithoutTheColumns()
    {
        var narrow = Assert.Throws<ArgumentException>("features", () => GaussianProcessRegressors.Exact(Separable, Noise)
            .Fit(Rows(2, 0, 0, 1, 1), [1, 2], cancellationToken: Token));
        Assert.Contains("column 2", narrow.Message, StringComparison.Ordinal);
        var named = Kernels.Exponential(1, 1).OnColumns(s_day, s_names);
        var wide = Assert.Throws<ArgumentException>("features", () => GaussianProcessRegressors.Exact(named, Noise)
            .Fit(Rows(4, 0, 0, 1, 1), [1], cancellationToken: Token));
        Assert.Contains("east, north, day", wide.Message, StringComparison.Ordinal);
    }

    private static ExactGaussianProcessModel Fit(Kernel kernel, double[][] x, double[] y) =>
        GaussianProcessRegressors.Exact(kernel, Noise)
            .Fit(Rows(x[0].Length, [.. x.SelectMany(row => row)]), y, cancellationToken: Token);

    private static double[][] Split(Tensor<double> matrix) => [.. matrix.Chunk(3)];

    // Every site at the first time, then every site at the next.
    private static Tensor<double> Grid(double[][] sites, double[] times) =>
        Rows(3, [.. times.SelectMany(time => sites.SelectMany(site => (double[])[.. site, time]))]);

    private static double[][] InSpace(double[][] a, double[][] b) => Matrix(a.Length, b.Length, (i, j) => Variance
        * Math.Exp(-Math.Sqrt(Math.Pow(a[i][0] - b[j][0], 2) + Math.Pow(a[i][1] - b[j][1], 2)) / SpaceScale));

    private static double[][] InTime(double[] a, double[] b) =>
        Matrix(a.Length, b.Length, (i, j) => Math.Exp(-Math.Abs(a[i] - b[j]) / TimeScale));

    private static double[][] Kronecker(double[][] a, double[][] b)
    {
        var (rows, columns) = (b.Length, b[0].Length);
        return Matrix(a.Length * rows, a[0].Length * columns,
            (i, j) => a[i / rows][j / columns] * b[i % rows][j % columns]);
    }

    // One measurement step of a Kalman filter that observes some of the coordinates with independent noise.
    private static (double[] Mean, double[][] Covariance, double LogDensity) Update(double[] mean, double[][] covariance,
        int[] sites, double[] y)
    {
        var innovation = Matrix(sites.Length, sites.Length,
            (i, j) => covariance[sites[i]][sites[j]] + (i == j ? Noise : 0));
        double[] residual = [.. sites.Select((site, i) => y[i] - mean[site])];
        var (weights, logDeterminant) = Eliminate(innovation, residual);
        double[][] cross = [.. covariance.Select(row => sites.Select(site => row[site]).ToArray())];
        double[][] gain = [.. cross.Select(row => Solve(innovation, row))];
        return ([.. mean.Select((value, i) => value + Dot(cross[i], weights))],
            Matrix(mean.Length, mean.Length, (i, j) => covariance[i][j] - Dot(gain[i], cross[j])),
            -0.5 * (Dot(weights, residual) + logDeterminant + sites.Length * Math.Log(2 * Math.PI)));
    }
}
