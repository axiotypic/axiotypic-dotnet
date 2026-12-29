// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class LinearTrendTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // van Oijen, Bayesian Compendium, second edition, Section 15.3. The first two pairs are the rounded values in the
    // issue. A 50-digit solution of the same three equations gave the other two.
    [Fact]
    public void AnUncertainLineMatchesABatchSolutionBeforeRounding()
    {
        double[] x = [10, 20, 30];
        double[] y = [6.09, 8.81, 10.66];
        double[] sites = [10.1, 15];
        double[] roundedMean = [6.117023, 7.437081];
        double[] roundedVariance = [0.05926102, 1.410466];
        double[] mean = [6.1170232076680195, 7.4370807937130623];
        double[] variance = [0.059261016826096091, 1.4104661717692484];

        var trend = LinearTrend.Independent([0, 0], [10_000, 10_000]);
        var model = GaussianProcessRegressors.Exact(Kernels.Exponential(3, 10), 0, trend)
            .Fit(Rows(1, x), y, cancellationToken: Token);
        var queries = Rows(1, sites);
        var joint = model.PredictJointLatent(queries, Token);
        var latent = model.PredictLatent(queries, Token);

        // The same prior as one covariance, solved as a dense system without the library.
        static double Covariance(double a, double b) => 10_000 * (1 + a * b) + 3 * Math.Exp(-Math.Abs(a - b) / 10);
        for (var i = 0; i < sites.Length; i++)
        {
            var site = sites[i];
            double[] cross = [.. x.Select(value => Covariance(value, site))];
            var weights = Solve([.. x.Select(a => x.Select(b => Covariance(a, b)).ToArray())], cross);
            Assert.Equal(Dot(weights, y), latent.Mean[i], 1e-5);
            Assert.Equal(Covariance(site, site) - Dot(weights, cross), latent.Variance[i], 1e-5);

            Assert.Equal(roundedMean[i], latent.Mean[i], 1e-5);
            Assert.Equal(roundedVariance[i], latent.Variance[i], 1e-5);
            Assert.Equal(mean[i], latent.Mean[i], 1e-13);
            Assert.Equal(variance[i], latent.Variance[i], 1e-13);

            // Each query alone gives the same answer as both together.
            var alone = Rows(1, site);
            var single = model.PredictLatent(alone, Token);
            Assert.Equal(latent.Mean[i], single.Mean[0]);
            Assert.Equal(latent.Variance[i], single.Variance[0]);
            Assert.Equal(latent.Mean[i], model.Predict(alone)[0]);
            Assert.Equal(latent.Mean[i], joint.Mean[i]);
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i], 1e-15);
        }
    }

    // Section 16.9. The mean is known, so every coefficient has variance zero.
    [Fact]
    public void AKnownMeanMatchesTheFourthSite()
    {
        var trend = LinearTrend.Independent([2, 0, 0], [0, 0, 0]);
        var kernel = Kernels.Exponential(variance: 1.47, lengthScale: 1.9115);
        var sites = Rows(2, 0, 3, 4, 0, 4, 3);
        double[] y = [0.7, 3.1, 2.2];
        var model = GaussianProcessRegressors.Exact(kernel, 0, trend).Fit(sites, y, cancellationToken: Token);
        var query = Rows(2, 0, 0);
        var latent = model.PredictLatent(query, Token);
        Assert.Equal(1.862632, latent.Mean[0], 1e-6);
        Assert.Equal(1.387985, latent.Variance[0], 1e-6);
        Assert.Equal(1.862631854786563, latent.Mean[0], 1e-14);
        Assert.Equal(1.387984798097601, latent.Variance[0], 1e-14);
        Assert.Same(kernel, model.Kernel);
        Assert.Same(trend, model.Trend);

        // The variances do not depend on the known mean, and the means move with it.
        var centered = GaussianProcessRegressors.Exact(kernel, 0)
            .Fit(sites, [.. y.Select(value => value - 2)], cancellationToken: Token);
        Assert.Null(centered.Trend);
        Assert.Equal(latent.Variance[0], centered.PredictLatent(query, Token).Variance[0]);
        Assert.Equal(latent.Mean[0], 2 + centered.Predict(query)[0], 1e-15);
        Assert.Equal(centered.LogMarginalLikelihood, model.LogMarginalLikelihood, 1e-14);
    }

    // The reference keeps the coefficients and the process around the trend as separate unknowns. It conditions them
    // together on the observations with exact arithmetic, and only then adds them up at each query.
    [Theory]
    [InlineData("equal", "exponential", 0.3)]
    [InlineData("equal", "exponential", 0)]
    [InlineData("unequal", "exponential", 0.3)]
    [InlineData("unequal", "exponential", 0)]
    [InlineData("correlated", "exponential", 0.3)]
    [InlineData("correlated", "exponential", 0)]
    [InlineData("correlated", "squared exponential", 0.05)]
    [InlineData("correlated", "none", 0.3)]
    [InlineData("singular", "exponential", 0.3)]
    [InlineData("singular", "exponential", 0)]
    public void PredictionsMatchTheGeneralGaussianConditional(string prior, string family, double noise)
    {
        double[] mean = [1.5, -0.75, 2];
        double[] covariance = prior switch
        {
            "equal" => [4, 0, 0, 0, 0.5, 0, 0, 0, 0.5],
            "unequal" => [4, 0, 0, 0, 0.5, 0, 0, 0, 9],
            "correlated" => [4, -1, 0.5, -1, 2, 0.25, 0.5, 0.25, 1],
            // The second slope is twice the first one, whatever their values are.
            "singular" => [1, 0, 0, 0, 1, 2, 0, 2, 4],
            _ => throw new ArgumentOutOfRangeException(nameof(prior)),
        };
        var kernel = family switch
        {
            "exponential" => Kernels.Exponential(1.2, 0.8),
            "squared exponential" => Kernels.SquaredExponential(1.2, 0.8),
            _ => Kernels.Constant(0),
        };
        double[] x = [-1, 0.5, 0.25, 2, 1.5, -1, 3, 0.75, -2, -0.5];
        double[] y = [3.5, 6, -2.25, 4, 1];
        // The third query repeats the first, and the last one lies outside the data.
        double[] q = [0, 0, 1.25, 1, 0, 0, 8, -6];
        var trend = LinearTrend.Correlated(mean, Tensor.Create(covariance, [3, 3]));
        var model = GaussianProcessRegressors.Exact(kernel, noise, trend).Fit(Rows(2, x), y, cancellationToken: Token);

        var (expectedMean, expectedCovariance, logDensity) = Condition(mean, covariance, kernel, noise, x, y, q);
        Assert.Equal(logDensity, model.LogMarginalLikelihood, 1e-11);
        var queries = Rows(2, q);
        var joint = model.PredictJointLatent(queries, Token);
        var latent = model.PredictLatent(queries, Token);
        var observed = model.PredictObservations(queries, Token);
        for (var i = 0; i < expectedMean.Length; i++)
        {
            Assert.Equal(expectedMean[i], joint.Mean[i], 1e-11);
            Assert.Equal(joint.Mean[i], latent.Mean[i]);
            Assert.Equal(joint.Mean[i], observed.Mean[i]);
            Assert.Equal(latent.Variance[i], joint.Covariance[i, i], 1e-12);
            // A new measurement has noise of its own. The curve does not.
            Assert.Equal(latent.Variance[i] + noise, observed.Variance[i], 1e-14);
            for (var j = 0; j < expectedMean.Length; j++)
            {
                Assert.Equal(expectedCovariance[i][j], joint.Covariance[i, j], 1e-10);
            }
        }

        // A repeated query is one value of the curve, so its two copies vary together without exception.
        Assert.Equal(joint.Mean[0], joint.Mean[2]);
        Assert.Equal(joint.Covariance[0, 0], joint.Covariance[0, 2]);
        Assert.Equal(joint.Covariance[0, 0], joint.Covariance[2, 2]);
    }

    [Fact]
    public void AZeroMeanTrendWithEqualSlopesEqualsConstantAndLinearKernels()
    {
        var x = Rows(2, -1, 0.5, 0.25, 2, 1.5, -1, 3, 0.75);
        double[] y = [3.5, 6, -2.25, 4];
        var queries = Rows(2, 0.1, 0.2, 5, 5);
        var residual = Kernels.Exponential(1.2, 0.8);
        var trend = LinearTrend.Independent([0, 0, 0], [4, 0.3, 0.3]);
        var first = GaussianProcessRegressors.Exact(residual, 0.1, trend).Fit(x, y, cancellationToken: Token);
        var second = GaussianProcessRegressors.Exact(residual + Kernels.Constant(4) + Kernels.Linear(0.3), 0.1)
            .Fit(x, y, cancellationToken: Token);
        Assert.Equal(second.LogMarginalLikelihood, first.LogMarginalLikelihood);
        var a = first.PredictJointLatent(queries, Token);
        var b = second.PredictJointLatent(queries, Token);
        Assert.Equal(b.Mean, a.Mean);
        Assert.Equal(b.Covariance[0, 1], a.Covariance[0, 1]);
        Assert.Equal(b.Covariance[1, 1], a.Covariance[1, 1]);
    }

    // Without another kernel or noise the responses must lie on a plane, which three rows fix.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 3)]
    [InlineData(1e-160, 3e-160)]
    [InlineData(1e150, 1e-150)]
    public void ANoiselessTrendAloneRejectsDependentRowsAndIsKnownAfterEnoughRows(double first, double second)
    {
        var trend = LinearTrend.Independent([0.5, 0, 0], [1, first, second]);
        var estimator = GaussianProcessRegressors.Exact(Kernels.Constant(0), 0, trend);
        // Brings every row to a similar prior variance.
        var (a, b) = (1 / Math.Sqrt(first), 1 / Math.Sqrt(second));
        double[] rows = [a, 2 * b, -a, b, 2 * a, -b];
        double Plane(double u, double v) => 1 + 2 * u / a - 3 * v / b;
        double[] y = [Plane(a, 2 * b), Plane(-a, b), Plane(2 * a, -b)];

        var model = estimator.Fit(Rows(2, rows), y, cancellationToken: Token);
        var queries = Rows(2, 0, 0, 5 * a, 7 * b);
        var latent = model.PredictLatent(queries, Token);
        Assert.Equal(Plane(0, 0), latent.Mean[0], 1e-12);
        Assert.Equal(Plane(5 * a, 7 * b), latent.Mean[1], 1e-12);
        Assert.Equal([0, 0], latent.Variance);
        Assert.Equal(0, model.PredictJointLatent(queries, Token).Covariance[0, 1]);

        // A fourth row, a repeated row and a row on the line through two others all leave a singular covariance.
        foreach (var dependent in new double[][] { [.. rows, 3 * a, b], [a, 2 * b, a, 2 * b], [a, b, 2 * a, 2 * b, 3 * a, 3 * b] })
        {
            var error = Assert.Throws<InvalidOperationException>(() =>
                estimator.Fit(Rows(2, dependent), new double[dependent.Length / 2], cancellationToken: Token));
            Assert.Contains("positive definite", error.Message, StringComparison.Ordinal);
        }
    }

    // A power of two changes no digit, so a change of units must scale every result.
    [Theory]
    [InlineData(200, 0)]
    [InlineData(-250, 0)]
    [InlineData(-500, 0)]
    [InlineData(0, 300)]
    [InlineData(0, -300)]
    [InlineData(-400, 90)]
    [InlineData(400, -100)]
    public void UnitsScaleTheResults(int responsePower, int featurePower)
    {
        double[] x = [-1, 0.5, 0.25, 2, 1.5, -1, 3, 0.75];
        double[] y = [3.5, 6, -2.25, 4];
        double[] q = [0.1, 0.2, 5, 5];
        double[] covariance = [4, -1, 0.5, -1, 2, 0.25, 0.5, 0.25, 1];
        var (expected, plain) = Fit(0, 0);
        var (actual, scaled) = Fit(responsePower, featurePower);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(1, Math.ScaleB(actual.Mean[i], -responsePower) / expected.Mean[i], 1e-13);
            for (var j = 0; j < 2; j++)
            {
                Assert.Equal(1, Math.ScaleB(Math.ScaleB(actual.Covariance[i, j], -responsePower), -responsePower)
                    / expected.Covariance[i, j], 1e-12);
            }
        }

        Assert.Equal(plain - y.Length * responsePower * Math.Log(2), scaled, 1e-9);

        (JointGaussianPrediction Prediction, double LogDensity) Fit(int response, int feature)
        {
            double[] means = [Response(1.5), Slope(-0.75), Slope(2)];
            var prior = new double[9];
            for (var i = 0; i < 9; i++)
            {
                prior[i] = Math.ScaleB(covariance[i], 2 * response - (i / 3 == 0 ? 0 : feature) - (i % 3 == 0 ? 0 : feature));
            }

            var kernel = Kernels.Exponential(Math.ScaleB(1.2, 2 * response), Math.ScaleB(0.8, feature));
            var trend = LinearTrend.Correlated(means, Tensor.Create(prior, [3, 3]));
            var model = GaussianProcessRegressors.Exact(kernel, Math.ScaleB(0.1, 2 * response), trend)
                .Fit(Rows(2, [.. x.Select(Feature)]), [.. y.Select(Response)], cancellationToken: Token);
            return (model.PredictJointLatent(Rows(2, [.. q.Select(Feature)]), Token), model.LogMarginalLikelihood);

            double Response(double value) => Math.ScaleB(value, response);
            double Slope(double value) => Math.ScaleB(value, response - feature);
            double Feature(double value) => Math.ScaleB(value, feature);
        }
    }

    [Fact]
    public void ALargeKnownTrendKeepsTheDigitsOfWhatItLeaves()
    {
        // The products cancel down to the responses. Rounding each product first would lose all their digits.
        const double Large = 1e17;
        var trend = LinearTrend.Independent([0, Large, -Large], [0, 0, 0]);
        var x = Rows(2, 1, 1, 3, 3, 1.5, 1.5);
        double[] y = [0.25, -0.75, 0.5];
        var model = GaussianProcessRegressors.Exact(Kernels.Exponential(1, 1), 0, trend).Fit(x, y, cancellationToken: Token);
        var plain = GaussianProcessRegressors.Exact(Kernels.Exponential(1, 1), 0).Fit(x, y, cancellationToken: Token);
        Assert.Equal(plain.Predict(x), model.Predict(x));
        Assert.Equal(-0.75, model.Predict(x)[1], 1e-15);
        var query = Rows(2, 2, 2);
        Assert.Equal(plain.Predict(query), model.Predict(query));
    }

    [Fact]
    public void EveryPredictionMethodIncludesTheTrend()
    {
        // More than one block of queries.
        var q = new double[200];
        for (var i = 0; i < q.Length; i++)
        {
            q[i] = i / 16.0 - 3;
        }

        var trend = LinearTrend.Independent([10, 3], [0.5, 0.25]);
        var model = GaussianProcessRegressors.Exact(Kernels.Exponential(1, 2), 0.1, trend)
            .Fit(Rows(1, -1, 0, 2), [6, 11, 15], cancellationToken: Token);
        var queries = Rows(1, q);
        var expected = model.Predict(queries);
        var mean = new double[q.Length];
        var variance = new double[q.Length];
        Assert.Equal(expected, model.Predict(queries, Token));
        model.PredictInto(queries, mean);
        Assert.Equal(expected, mean);
        Array.Clear(mean);
        model.PredictInto(queries, mean, Token);
        Assert.Equal(expected, mean);
        Array.Clear(mean);
        model.PredictLatentInto(queries, mean, variance, Token);
        Assert.Equal(expected, mean);
        Array.Clear(mean);
        model.PredictObservationsInto(queries, mean, variance, Token);
        Assert.Equal(expected, mean);
        Assert.Equal(expected, model.PredictLatent(queries, Token).Mean);
        Assert.Equal(expected, model.PredictObservations(queries, Token).Mean);
        Assert.Equal(expected, model.PredictJointLatent(queries, Token).Mean);

        // Far from the data only the trend remains, with its remaining uncertainty.
        var far = model.PredictLatent(Rows(1, 1000), Token);
        Assert.InRange(far.Mean[0], 1000, 5000);
        Assert.True(far.Variance[0] > 1000);
    }

    [Fact]
    public void ATrendWorksInAPipelineAndInCrossValidation()
    {
        var x = Rows(1, -1, 0, 1, 2, 4, 9);
        double[] y = [1, 4, 4, 5, 7, 15];
        // Ridge regression with a penalized intercept is the same model as this trend with noise 1.
        var split = Splits.KFold(3);
        var start = Pipeline.Start(Transforms.Standardize());
        var trend = LinearTrend.Independent([0, 0], [1, 1]);
        var expected = Validation.CrossValidate(start.Then(Regressors.Ridge(1, penalizeIntercept: true)), x, y, split,
            new FitOptions { Seed = 42 }, Token);
        var actual = Validation.CrossValidate(start.Then(GaussianProcessRegressors.Exact(Kernels.Constant(0), 1, trend)),
            x, y, split, new FitOptions { Seed = 42 }, Token);
        for (var i = 0; i < y.Length; i++)
        {
            Assert.Equal(expected.Predictions[i], actual.Predictions[i], 1e-12);
        }
    }

    [Fact]
    public void ATrendOwnsItsPrior()
    {
        double[] mean = [1, 2];
        double[] values = [3, 1, 1, 4];
        var trend = LinearTrend.Correlated(mean, Tensor.Create(values, [2, 2]));
        Array.Clear(mean);
        Array.Clear(values);
        Assert.Equal(1, trend.FeatureCount);
        Assert.Equal([1, 2], trend.Mean);
        Assert.Equal(new nint[] { 2, 2 }, trend.Covariance.Lengths.ToArray());
        Assert.Equal(3, trend.Covariance[0, 0]);
        Assert.Equal(1, trend.Covariance[0, 1]);
        Assert.Equal(1, trend.Covariance[1, 0]);
        Assert.Equal(4, trend.Covariance[1, 1]);
        var independent = LinearTrend.Independent([1, 2], [3, 4]);
        Assert.Equal(3, independent.Covariance[0, 0]);
        Assert.Equal(0, independent.Covariance[0, 1]);
        Assert.Equal(4, independent.Covariance[1, 1]);
    }

    [Fact]
    public void InvalidPriorsAreRejected()
    {
        Assert.Throws<ArgumentException>("means", () => LinearTrend.Independent([1], [1]));
        Assert.Throws<ArgumentException>("means", () => LinearTrend.Independent([1, double.NaN], [1, 1]));
        Assert.Throws<ArgumentException>("variances", () => LinearTrend.Independent([1, 2], [1]));
        Assert.Throws<ArgumentOutOfRangeException>("variances", () => LinearTrend.Independent([1, 2], [1, -1]));
        // An infinite variance would be an improper prior.
        Assert.Throws<ArgumentOutOfRangeException>("variances",
            () => LinearTrend.Independent([1, 2], [double.PositiveInfinity, 1]));

        Assert.Throws<ArgumentNullException>("covariance", () => LinearTrend.Correlated([0, 0], null!));
        Assert.Throws<ArgumentException>("means", () => LinearTrend.Correlated([0], Rows(1, 1)));
        foreach (var (columns, values) in new (int, double[])[]
        {
            (1, [1, 1]), (3, [1, 0, 0, 0, 1, 0, 0, 0, 1]), // Wrong shapes.
            (2, [1, 0.5, 0.25, 1]), // Not symmetric.
            (2, [1, 2, 2, 1]), (2, [-1, 0, 0, 1]), (2, [0, 1, 1, 1]), // Not a covariance.
            (2, [1, double.NaN, double.NaN, 1]), (2, [double.PositiveInfinity, 0, 0, 1]),
        })
        {
            Assert.Throws<ArgumentException>("covariance", () => LinearTrend.Correlated([0, 0], Rows(columns, values)));
        }
    }

    [Fact]
    public void AFitChecksTheTrendAgainstTheFeatures()
    {
        var trend = LinearTrend.Independent([0, 0], [1, 1]);
        Assert.Throws<ArgumentNullException>("trend", () => GaussianProcessRegressors.Exact(Kernels.Constant(1), 1, null!));
        Assert.Throws<ArgumentNullException>("kernel", () => GaussianProcessRegressors.Exact(null!, 1, trend));
        Assert.Throws<ArgumentOutOfRangeException>("noiseVariance",
            () => GaussianProcessRegressors.Exact(Kernels.Constant(1), -1, trend));
        var estimator = GaussianProcessRegressors.Exact(Kernels.Constant(1), 1, trend);
        Assert.Same(trend, estimator.Trend);
        Assert.Null(GaussianProcessRegressors.Exact(Kernels.Constant(1), 1).Trend);
        var error = Assert.Throws<ArgumentException>(() =>
            estimator.Fit(Rows(2, 1, 2, 3, 4), [1, 2], cancellationToken: Token));
        Assert.Contains("1 slopes", error.Message, StringComparison.Ordinal);

        // A response less the trend, and a prediction, can each leave the range of a double.
        var steep = GaussianProcessRegressors.Exact(Kernels.Constant(1), 1, LinearTrend.Independent([0, 1e300], [0, 0]));
        Assert.Throws<OverflowException>(() => steep.Fit(Rows(1, 1e10), [0], cancellationToken: Token));
        var model = steep.Fit(Rows(1, 0), [1], cancellationToken: Token);
        Assert.Throws<OverflowException>(() => model.Predict(Rows(1, 1e10)));
        Assert.Throws<OverflowException>(() => model.PredictLatent(Rows(1, 1e10), Token));
    }

    private static (double[] Mean, double[][] Covariance, double LogDensity) Condition(double[] mean,
        double[] covariance, Kernel kernel, double noise, double[] x, double[] y, double[] q)
    {
        var p = mean.Length;
        var n = y.Length;
        var width = p - 1;
        double[] rows = [.. x, .. q];
        var total = rows.Length / width;
        var size = p + total;
        var around = new double[total * total];
        kernel.Symmetric(new ReadOnlyTensorSpan<double>(rows, [total, width]), around);
        var prior = new double[size * size];
        for (var i = 0; i < size; i++)
        {
            for (var j = 0; j < size; j++)
            {
                prior[i * size + j] = i < p && j < p ? covariance[i * p + j]
                    : i >= p && j >= p ? around[(i - p) * total + j - p] : 0;
            }
        }

        // Row i of the design selects the trend and the process at one site.
        double[] Select(int site)
        {
            var row = new double[size];
            row[0] = row[p + site] = 1;
            rows.AsSpan(site * width, width).CopyTo(row.AsSpan(1));
            return row;
        }

        double[] design = [.. Enumerable.Range(0, n).SelectMany(Select)];
        var errors = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            errors[i * n + i] = noise;
        }

        var update = GaussianConditioning.Linear([.. mean, .. new double[total]], new(prior, [size, size]),
            new(design, [n, size]), new double[n], new(errors, [n, n]), y);
        Assert.Equal(GaussianConditioningStatus.Success, update.Status);

        var count = total - n;
        var latentMean = new double[count];
        var latentCovariance = new double[count][];
        for (var i = 0; i < count; i++)
        {
            var left = Select(n + i);
            latentMean[i] = Dot(left, update.Mean.ToArray());
            latentCovariance[i] = new double[count];
            for (var j = 0; j < count; j++)
            {
                var right = Select(n + j);
                for (var k = 0; k < size; k++)
                {
                    for (var l = 0; l < size; l++)
                    {
                        latentCovariance[i][j] += left[k] * update.Covariance[k, l] * right[l];
                    }
                }
            }
        }

        return (latentMean, latentCovariance, update.LogDensity);
    }

    // Gaussian elimination with row exchanges.
    private static double[] Solve(double[][] matrix, double[] right)
    {
        var a = matrix.Select((row, i) => (double[])[.. row, right[i]]).ToArray();
        var n = right.Length;
        for (var k = 0; k < n; k++)
        {
            var pivot = Enumerable.Range(k, n - k).MaxBy(i => Math.Abs(a[i][k]));
            (a[k], a[pivot]) = (a[pivot], a[k]);
            for (var i = k + 1; i < n; i++)
            {
                var factor = a[i][k] / a[k][k];
                for (var j = k; j <= n; j++)
                {
                    a[i][j] -= factor * a[k][j];
                }
            }
        }

        var solution = new double[n];
        for (var i = n - 1; i >= 0; i--)
        {
            solution[i] = (a[i][n] - Enumerable.Range(i + 1, n - i - 1).Sum(j => a[i][j] * solution[j])) / a[i][i];
        }

        return solution;
    }

    private static double Dot(double[] left, double[] right) => left.Zip(right, (a, b) => a * b).Sum();

    private static Tensor<double> Rows(int columns, params double[] values) =>
        Tensor.Create(values, [values.Length / columns, columns]);
}
