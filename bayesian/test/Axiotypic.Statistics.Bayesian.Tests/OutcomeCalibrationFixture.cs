// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

namespace Axiotypic.Statistics.Bayesian;

// Calibration of three kinds of data that a regression family does not cover, without groups. CalibrationFixture
// explains the method and holds the seed, the sizes and the threshold. The priors and designs here were also fixed
// before the first run.
internal static class OutcomeCalibrationFixture
{
    private const int Draws = 19;
    private const int Rows = 16;
    private const int Columns = 3;
    private const double ScalePrior = 2;

    // With four degrees of freedom the tails are heavy, and the squared radius is a sum of two exponential values.
    private const double DegreesOfFreedom = 4;

    // The log of the precision of the counts. A precision near 1.65 gives a mean of 3 a variance near 8.5.
    private const double LogPrecisionMean = 0.5;
    private const double LogPrecisionDeviation = 0.75;

    // The exposures differ between rows, so that a density that reads the wrong row is wrong.
    private static readonly double[] s_x = [-1, -1d / 3, 1d / 3, 1];
    private static readonly double[] s_exposures = [1, 8, 4, 2];

    // Every second row lacks one or two of its measurements, in the same places in every dataset.
    private static readonly int[][] s_measured = [[0, 1, 2], [0, 2], [0, 1, 2], [1]];

    /// <summary>A kind of data to fit.</summary>
    internal enum Outcome
    {
        /// <summary>Counts that vary more than Poisson counts.</summary>
        NegativeBinomial,

        /// <summary>Values with heavy tails.</summary>
        StudentT,

        /// <summary>Rows of three correlated values, some of them missing.</summary>
        MultivariateNormal,
    }

    internal static string[] Quantities(Outcome outcome)
    {
        return outcome switch
        {
            Outcome.NegativeBinomial => ["intercept", "slope", "precision", "log likelihood"],
            Outcome.StudentT => ["intercept", "slope", "scale", "log likelihood"],
            _ =>
            [
                "first mean", "second mean", "third mean",
                "first deviation", "second deviation", "third deviation",
                "correlation of 1 and 2", "correlation of 1 and 3", "correlation of 2 and 3", "log likelihood",
            ],
        };
    }

    // Simulates a dataset, fits it with one chain and ranks the true values among the draws. The simpler fit uses a
    // wrong distribution: Poisson counts, normal values or uncorrelated columns. A parameter that it leaves out keeps
    // its prior.
    internal static (int[] Ranks, int Divergences) Rank(Outcome outcome, Settings settings, uint seed, int index,
        bool simpler, CancellationToken token)
    {
        // The regression families use the keys from 0 to 2.
        var rng = new Philox(((UInt128)(16 + (uint)outcome) << 64) | seed, (uint)index);
        var truth = DrawFromPrior(outcome, rng);
        var y = Simulate(outcome, truth, rng);
        var model = Build(outcome, y, simpler);
        var posterior = model.Sample(new NutsOptions(((ulong)seed << 32) | (uint)index)
        {
            Chains = 1,
            Warmup = settings.Warmup,
            Draws = Draws * settings.Thinning,
            MaxDegreeOfParallelism = 1,
        }, cancellationToken: token);

        var expected = LogLikelihood(outcome, truth, y);
        var ranks = new int[truth.Length + 1];
        for (var draw = settings.Thinning - 1; draw < posterior.Draws; draw += settings.Thinning)
        {
            var values = Read(outcome, posterior.GetDraw(0, draw));
            for (var j = 0; j < truth.Length; j++)
            {
                ranks[j] += values[j] < truth[j] ? 1 : 0;
            }

            ranks[^1] += LogLikelihood(outcome, values, y) < expected ? 1 : 0;
        }

        return (ranks, posterior.Divergences);
    }

    // Everything from here to LogLikelihood repeats the model without the library's own priors, generators or
    // densities. An error shared by the simulation and the fit would cancel. Parameters are in the order of Quantities.
    private static double[] DrawFromPrior(Outcome outcome, Philox rng)
    {
        switch (outcome)
        {
            case Outcome.NegativeBinomial:
                return
                [
                    NextNormal(rng), NextNormal(rng),
                    Math.Exp(LogPrecisionMean + (LogPrecisionDeviation * NextNormal(rng))),
                ];
            case Outcome.StudentT:
                return [NextNormal(rng), NextNormal(rng), ScalePrior * Math.Abs(NextNormal(rng))];
            default:
                var values = new double[9];
                for (var j = 0; j < Columns; j++)
                {
                    values[j] = NextNormal(rng);
                    values[Columns + j] = ScalePrior * Math.Abs(NextNormal(rng));
                }

                // The LKJ(2) density is proportional to the determinant, which is at most one. So draw each
                // correlation uniformly and keep the three with that probability.
                double a, b, c, determinant;
                do
                {
                    (a, b, c) = (NextCorrelation(), NextCorrelation(), NextCorrelation());
                    determinant = 1 + (2 * a * b * c) - (a * a) - (b * b) - (c * c);
                }
                while (rng.NextDouble() >= determinant);

                (values[6], values[7], values[8]) = (a, b, c);
                return values;
        }

        double NextCorrelation() => (2 * rng.NextDouble()) - 1;
    }

    private static double[] Simulate(Outcome outcome, double[] truth, Philox rng)
    {
        if (outcome == Outcome.MultivariateNormal)
        {
            var y = new double[Rows * Columns];
            Array.Fill(y, double.NaN);
            for (var i = 0; i < Rows; i++)
            {
                var measured = s_measured[i % s_measured.Length];
                var factor = Factor(truth, measured);
                var z = measured.Select(_ => NextNormal(rng)).ToArray();
                for (var j = 0; j < measured.Length; j++)
                {
                    y[(i * Columns) + measured[j]] =
                        truth[measured[j]] + Enumerable.Range(0, j + 1).Sum(k => factor[j][k] * z[k]);
                }
            }

            return y;
        }

        return [.. Enumerable.Range(0, Rows).Select(i =>
        {
            var line = truth[0] + (truth[1] * s_x[i % s_x.Length]);
            if (outcome == Outcome.StudentT)
            {
                // A normal value over the root of a chi-squared value divided by its degrees of freedom.
                var chiSquared = -2 * (Math.Log(1 - rng.NextDouble()) + Math.Log(1 - rng.NextDouble()));
                return line + (truth[2] * NextNormal(rng) / Math.Sqrt(chiSquared / DegreesOfFreedom));
            }

            // A Poisson count whose rate varies as a gamma value has a negative binomial distribution.
            var mean = s_exposures[i % s_exposures.Length] * Math.Exp(line);
            return NextPoisson(rng, mean * NextGamma(rng, truth[2]) / truth[2]);
        })];
    }

    // Marsaglia and Tsang, doi:10.1145/358407.358414, for a rate of one. A shape below one uses their boost.
    private static double NextGamma(Philox rng, double shape)
    {
        if (shape < 1)
        {
            return NextGamma(rng, shape + 1) * Math.Pow(1 - rng.NextDouble(), 1 / shape);
        }

        var d = shape - (1d / 3);
        var c = 1 / Math.Sqrt(9 * d);
        while (true)
        {
            var z = NextNormal(rng);
            var v = Math.Pow(1 + (c * z), 3);
            if (v > 0 && Math.Log(1 - rng.NextDouble()) < (0.5 * z * z) + d - (d * v) + (d * Math.Log(v)))
            {
                return d * v;
            }
        }
    }

    // The lower Cholesky factor of the covariance of the measured columns.
    private static double[][] Factor(double[] values, int[] measured)
    {
        var factor = measured.Select(_ => new double[measured.Length]).ToArray();
        for (var i = 0; i < measured.Length; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var (p, q) = (measured[i], measured[j]);
                // Correlations 6, 7 and 8 belong to columns (0, 1), (0, 2) and (1, 2), whose indices add up to 1, 2, 3.
                var covariance = values[Columns + p] * values[Columns + q] * (p == q ? 1 : values[5 + p + q]);
                for (var k = 0; k < j; k++)
                {
                    covariance -= factor[i][k] * factor[j][k];
                }

                factor[i][j] = i == j ? Math.Sqrt(covariance) : covariance / factor[j][j];
            }
        }

        return factor;
    }

    // Omits terms that depend only on the data.
    private static double LogLikelihood(Outcome outcome, double[] values, double[] y)
    {
        var total = 0d;
        for (var i = 0; i < Rows; i++)
        {
            if (outcome == Outcome.MultivariateNormal)
            {
                var measured = s_measured[i % s_measured.Length];
                var factor = Factor(values, measured);
                var z = new double[measured.Length];
                for (var j = 0; j < z.Length; j++)
                {
                    z[j] = y[(i * Columns) + measured[j]] - values[measured[j]];
                    for (var k = 0; k < j; k++)
                    {
                        z[j] -= factor[j][k] * z[k];
                    }

                    z[j] /= factor[j][j];
                    total -= Math.Log(factor[j][j]) + (0.5 * z[j] * z[j]);
                }

                continue;
            }

            var line = values[0] + (values[1] * s_x[i % s_x.Length]);
            if (outcome == Outcome.StudentT)
            {
                var z = (y[i] - line) / values[2];
                total -= Math.Log(values[2]) + (0.5 * (DegreesOfFreedom + 1) * Math.Log(1 + (z * z / DegreesOfFreedom)));
                continue;
            }

            // The product of (precision + k) for each k below the count replaces a ratio of gamma functions.
            var (mean, precision) = (s_exposures[i % s_exposures.Length] * Math.Exp(line), values[2]);
            total += (precision * Math.Log(precision / (precision + mean))) + (y[i] * Math.Log(mean / (precision + mean)));
            for (var k = 0; k < y[i]; k++)
            {
                total += Math.Log(precision + k);
            }
        }

        return total;
    }

    private static Model Build(Outcome outcome, double[] y, bool simpler)
    {
        var model = new Model();
        if (outcome == Outcome.MultivariateNormal)
        {
            var columns = new Dimension("column", Columns);
            var mean = model.Parameter("mean", new Normal(0, 1), columns);
            var deviation = model.Parameter("deviation", new HalfNormal(ScalePrior), columns);
            var correlation = model.CorrelationMatrix("correlation", Columns, CorrelationPrior.Lkj(2));
            if (!simpler)
            {
                model.Observe("y", new MultivariateNormal(mean, correlation, deviation),
                    new ReadOnlyTensorSpan<double>(y, [Rows, Columns]));
                return model;
            }

            for (var j = 0; j < Columns; j++)
            {
                var column = new Normal(Functions.Gather(mean, [j]), Functions.Gather(deviation, [j]));
                model.Observe($"y{j}", column, [.. y.Where((v, i) => i % Columns == j && !double.IsNaN(v))]);
            }

            return model;
        }

        var x = Expr.Constant([.. Enumerable.Range(0, Rows).Select(i => s_x[i % s_x.Length])]);
        var line = model.Parameter("intercept", new Normal(0, 1)) + (model.Parameter("slope", new Normal(0, 1)) * x);
        if (outcome == Outcome.StudentT)
        {
            var scale = model.Parameter("scale", new HalfNormal(ScalePrior));
            model.Observe("y", simpler ? new Normal(line, scale) : new StudentT(DegreesOfFreedom, line, scale), y);
            return model;
        }

        var precision = model.Parameter("precision", new LogNormal(LogPrecisionMean, LogPrecisionDeviation));
        var exposure = Expr.Constant([.. Enumerable.Range(0, Rows).Select(i => s_exposures[i % s_exposures.Length])]);
        var rate = exposure * Functions.Exp(line);
        model.Observe("y", simpler ? new Poisson(rate) : new NegativeBinomial(rate, precision),
            Response.Poisson([.. y.Select(v => (int)v)]));
        return model;
    }

    private static double[] Read(Outcome outcome, JointDraw draw)
    {
        return outcome switch
        {
            Outcome.NegativeBinomial => [draw["intercept"], draw["slope"], draw["precision"]],
            Outcome.StudentT => [draw["intercept"], draw["slope"], draw["scale"]],
            _ => [.. Three("mean"), .. Three("deviation"), .. Three("correlation")],
        };

        double[] Three(string name) => [draw[name, 0], draw[name, 1], draw[name, 2]];
    }
}
