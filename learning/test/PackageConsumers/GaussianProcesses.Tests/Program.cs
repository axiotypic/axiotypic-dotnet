// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;

// Fits, predicts and reads the variances. The package checks also publish this program trimmed, with Native AOT and for
// the browser, and every form must print the same lines. The last bits of a sum can depend on the vector instructions
// that a form uses, so a result is checked to a tolerance and printed with six decimals.

// The case "constant+linear+squared-exponential, medium noise, three-columns" from exact_gaussian_process.json in the
// tests of the library. scikit-learn calculated the expected values. The README beside that file derives the tolerances.
// The second and fourth queries are the same.
var x = Matrix([
    -1.06, 1.23, 0.22, -1.56, 0.12, 1.58, 1.63, -2.17, 2.09, -2.74, -2.69, 0.99, -2.91, -1.86, 1.98,
    2.64, 1.34, 1.11, 0.38, -1.2, -1.56, -1.73, 2.24, -2.34, -0.85, 0.13, 0.36, 1.21, -0.28, 0.42,
    1.95, -0.85, 2.71, 1.57, -2.04, 0.9, -1.64, 0.43, -2.79, -0.75, 2.62, 2.64], 3);
double[] y = [2, 0.85, 3.26, 1.47, 0.39, 3.89, -0.06, -0.71, 1.86, 2.79, 1.71, 2.09, 0.7, 1.71];
var queries = Matrix([-1.06, 1.23, 0.22, 0.16, -1.77, 1.95, -2.95, 0.72, -2.44, 0.16, -1.77, 1.95, 4.5, 4.5, 4.5], 3);

double[] mean = [1.8802065142234747, 2.066991252341083, -0.257445082614459, 2.066991252341083, 4.2643640581929665];
double[] meanTolerance = [1.51e-12, 1.84e-12, 2.35e-12, 1.84e-12, 4.16e-12];
double[] latentVariance =
    [0.2540459090193448, 1.9370090216763762, 2.1359964138083303, 1.9370090216763762, 5.2827675130229395];
double[] latentTolerance = [1.56e-12, 2.32e-12, 3.77e-12, 2.32e-12, 1.18e-11];
double[] observationVariance =
    [0.5540459090193446, 2.2370090216763767, 2.4359964138083314, 2.2370090216763767, 5.582767513022937];
double[] observationTolerance = [1.64e-12, 2.4e-12, 3.85e-12, 2.4e-12, 1.19e-11];
double[][] covariance =
[
    [0.25404590901934476, -0.0018288367043806097, 0.02878086860418705, -0.0018288367043806097, 0.05186438910643787],
    [-0.0018288367043806097, 1.937009021676376, -0.016705330424819476, 1.937009021676376, -0.017708031053503603],
    [0.02878086860418705, -0.016705330424819476, 2.1359964138083303, -0.016705330424819476, -0.6163550788170902],
    [-0.0018288367043806097, 1.937009021676376, -0.016705330424819476, 1.937009021676376, -0.017708031053503603],
    [0.05186438910643787, -0.017708031053503603, -0.6163550788170902, -0.017708031053503603, 5.282767513022925],
];

var kernel = Kernels.Constant(variance: 2.5) + Kernels.Linear(variance: 0.7)
    + Kernels.SquaredExponential(variance: 1.8, lengthScale: 0.9);
var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 0.3).Fit(x, y);
Near("log marginal likelihood", [-25.756948316093943], [model.LogMarginalLikelihood], [2.64e-12]);
Near("mean", mean, model.Predict(queries), meanTolerance);

var latent = model.PredictLatent(queries);
Near("latent mean", mean, latent.Mean, meanTolerance);
Near("latent variance", latentVariance, latent.Variance, latentTolerance);

var observations = model.PredictObservations(queries);
Near("observation mean", mean, observations.Mean, meanTolerance);
Near("observation variance", observationVariance, observations.Variance, observationTolerance);

var joint = model.PredictJointLatent(queries);
Near("joint mean", mean, joint.Mean, meanTolerance);
for (var i = 0; i < covariance.Length; i++)
{
    var row = new double[covariance.Length];
    for (var j = 0; j < row.Length; j++)
    {
        row[j] = joint.Covariance[i, j];
    }

    Near($"joint covariance {i}", covariance[i], row,
        [.. latentTolerance.Select(tolerance => Math.Sqrt(tolerance * latentTolerance[i]))]);
}

// With a constant kernel of variance 1 and noise s, three responses leave the variance s / (3 + s). Here s is 2^-40, so
// the subtraction 1 - 3 / (3 + s) loses about 12 of 16 digits. The model then uses its higher-precision arithmetic.
var noise = Math.ScaleB(1, -40);
var level = GaussianProcessRegressors.Exact(Kernels.Constant(variance: 1), noise).Fit(Matrix([0, 1, 2], 1), [1, 2, 6]);
Near("variance with little noise, per unit of noise", [1 / (3 + noise)],
    [level.PredictLatent(Matrix([5], 1)).Variance[0] / noise], [1e-12]);

// A line whose intercept and slope have prior variances of 10,000, with an exponential covariance around it. The tests of
// the library derive the values.
var trend = LinearTrend.Independent(means: [0, 0], variances: [10_000, 10_000]);
var line = GaussianProcessRegressors.Exact(Kernels.Exponential(variance: 3, lengthScale: 10), noiseVariance: 0, trend)
    .Fit(Matrix([10, 20, 30], 1), [6.09, 8.81, 10.66]);
var trended = line.PredictLatent(Matrix([10.1, 15], 1));
Near("uncertain trend mean", [6.11702320766802, 7.437080793713062], trended.Mean, [1e-12, 1e-12]);
Near("uncertain trend variance", [0.05926101682609609, 1.4104661717692484], trended.Variance, [1e-12, 1e-12]);

// The same call accepts coefficients that are correlated or known.
var related = LinearTrend.Correlated([2, 0], Matrix([1, 0.5, 0.5, 1], 2));
var slope = GaussianProcessRegressors.Exact(Kernels.Constant(variance: 0), noiseVariance: 1, related).Fit(Matrix([0], 1), [4]);
Near("correlated trend mean", [3.5], slope.Predict(Matrix([1], 1)), [1e-12]);
Near("correlated trend variance", [15 / 8d], slope.PredictLatent(Matrix([1], 1)).Variance, [1e-12]);

// An unknown overall variance and three length scales. Numerical integration in Python with 30 digits gave the values.
var prior = new VarianceScalePrior(degreesOfFreedom: 4, scale: 1);
var places = Matrix([1, 2, 3, 5, 8, 9], 1);
double[] differences = [0.8, 1.1, 0.3, -1.2, -0.4, 0.2];
var newPlaces = Matrix([4, 12], 1);
Kernel[] candidates = [Kernels.Exponential(1, 1), Kernels.Exponential(1, 3), Kernels.Exponential(1, 10)];
var averaged = GaussianProcessRegressors.UnknownScale(candidates, [1, 1, 1], relativeNoiseVariance: 0.1, prior)
    .Fit(places, differences);
Near("averaged masses", [0.38138244936464693, 0.42675855658762239, 0.19185899404773068],
    averaged.Candidates.Select(candidate => candidate.PosteriorMass).ToArray(), [1e-12, 1e-12, 1e-12]);
Near("averaged likelihood", [-7.4068332202809209], [averaged.LogMarginalLikelihood], [1e-12]);
var measured = averaged.PredictJointObservations(newPlaces);
Near("averaged mean", [-0.29932534252236078, 0.026565399263412441], measured.Mean, [1e-12, 1e-12]);
Near("averaged covariance", [0.562660570567912, -0.00037834549426618138, 0.95826005352993909],
    [measured.Covariance[0, 0], measured.Covariance[0, 1], measured.Covariance[1, 1]], [1e-12, 1e-12, 1e-12]);
var draws = measured.Sample(count: 1000, new Philox(1));
Near("averaged draws", [1000, 2], [draws.Count, draws.Draw(999).Length], [0, 0]);

// The prior matters with six rows: four times the scale widens the interval. In other units nothing else changes.
var (lower, upper) = averaged.PredictLatent(newPlaces).GetInterval(query: 0, level: 0.9);
var wide = GaussianProcessRegressors.UnknownScale(candidates, [1, 1, 1], 0.1, new VarianceScalePrior(4, 4))
    .Fit(places, differences).PredictLatent(newPlaces).GetInterval(0, 0.9);
Near("prior sensitivity", [2.183, 2.936], [upper - lower, wide.Upper - wide.Lower], [5e-4, 5e-4]);
var tiny = GaussianProcessRegressors.UnknownScale(candidates, [1, 1, 1], 0.1, new VarianceScalePrior(4, 1e-300))
    .Fit(places, [.. differences.Select(value => value * 1e-150)]).PredictLatent(newPlaces).GetInterval(0, 0.9);
Near("other units", [lower, upper], [tiny.Lower / 1e-150, tiny.Upper / 1e-150], [1e-12, 1e-12]);

// The length scale with the highest likelihood. scikit-learn 1.10.0 gave the values, at a root of its derivative.
double[] hours = [0, 1, 2, 3, 4, 5, 6, 7];
var wave = GaussianProcessRegressors
    .EstimatedLengthScale(Kernels.SquaredExponential(variance: 1, lengthScale: 1), noiseVariance: 0.01)
    .Fit(Matrix(hours, 1), [.. hours.Select(Math.Sin)]);
var estimate = wave.LengthScaleEstimate ?? throw new InvalidOperationException("The fit has no estimate.");
if (!estimate.Converged)
{
    throw new InvalidOperationException("The search did not converge.");
}

Near("estimated length scale", [1.7986119959747415], [estimate.LengthScale], [4e-7]);
Near("estimated likelihood", [-6.735730647069149, -3.901575651105034],
    [estimate.InitialLogMarginalLikelihood, estimate.LogMarginalLikelihood], [1e-11, 1e-11]);

// The check in docs/machine-learning-plan.md, after a standardizer. It divides the inputs by √(2/3), so a linear variance
// of 2/3 gives the kernel 1 + ab of that check.
var pipeline = Pipeline.Start(Transforms.Standardize())
    .Then(GaussianProcessRegressors.Exact(Kernels.Constant(variance: 1) + Kernels.Linear(variance: 2 / 3d), noiseVariance: 1))
    .Fit(Matrix([-1, 0, 1], 1), [1, 4, 4]);
var query = Matrix([2], 1);
var standardized = pipeline.Standardizer.Transform(query);
Near("pipeline mean", [4.25], pipeline.Predict(query), [1e-12]);
Near("pipeline latent variance", [19 / 12d], pipeline.Model.PredictLatent(standardized).Variance, [1e-12]);
Near("pipeline observation variance", [31 / 12d], pipeline.Model.PredictObservations(standardized).Variance, [1e-12]);

// A model keeps its training rows and has no saved form yet.
using var file = new MemoryStream();
try
{
    pipeline.Save(file);
}
catch (NotSupportedException)
{
    if (file.Length != 0)
    {
        throw new InvalidOperationException("save: wrote part of a file.");
    }

    Console.WriteLine("save: refused");
    return;
}

throw new InvalidOperationException("save: accepted a Gaussian process.");

static void Near(string label, double[] expected, ReadOnlySpan<double> actual, double[] tolerance)
{
    if (actual.Length != expected.Length)
    {
        throw new InvalidOperationException($"{label}: expected {expected.Length} values, found {actual.Length}.");
    }

    for (var i = 0; i < expected.Length; i++)
    {
        // The comparison is false for NaN, so NaN fails too.
        if (!(Math.Abs(actual[i] - expected[i]) <= tolerance[i]))
        {
            throw new InvalidOperationException(
                $"{label}: expected element {i} to be {expected[i]:R}, found {actual[i]:R}.");
        }
    }

    Console.WriteLine($"{label}: {string.Join(", ", actual.ToArray().Select(Text))}");
}

static string Text(double value) => value.ToString("F6", CultureInfo.InvariantCulture);

static Tensor<double> Matrix(double[] values, int columns) => Tensor.Create(values, [values.Length / columns, columns]);
