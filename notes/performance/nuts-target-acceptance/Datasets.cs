// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace NutsAcceptance;

// Each reference is the marginal posterior of the first (unconstrained) coordinate.
internal sealed record MarginalReference(double Mean, double Second, double Lower, double Upper)
{
    internal static MarginalReference Gaussian(double mean, double variance)
    {
        var offset = NormalDistribution.Standard.Quantile(0.975) * Math.Sqrt(variance);
        return new(mean, variance + mean * mean, mean - offset, mean + offset);
    }

    // Integrate the marginal density in the log parameter. Interpolate within a midpoint cell for quantiles.
    internal static MarginalReference Integrate(Func<double, double> logDensity, bool refine = false)
    {
        var (bound, cells) = refine ? (24d, 96000) : (20d, 40000);
        var width = 2 * bound / cells;
        double Point(int i) => (i + 0.5) * width - bound;
        var logWeights = Enumerable.Range(0, cells).Select(i => logDensity(Point(i))).ToArray();
        var max = logWeights.Max();
        var weights = logWeights.Select(x => Math.Exp(x - max)).ToArray();
        var sum = weights.Sum();
        double Quantile(double p)
        {
            var remaining = p * sum;
            for (var i = 0; i < cells; i++)
            {
                if (remaining <= weights[i])
                {
                    return Point(i) + width * (remaining / weights[i] - 0.5);
                }

                remaining -= weights[i];
            }

            throw new InvalidOperationException("No finite reference quantile.");
        }

        return new(weights.Select((w, i) => w * Point(i)).Sum() / sum,
            weights.Select((w, i) => w * Point(i) * Point(i)).Sum() / sum, Quantile(0.025), Quantile(0.975));
    }
}

internal sealed record Dataset(CompiledModel Model, MarginalReference Reference)
{
    internal static readonly string[] Names = ["regression", "centered", "noncentered", "curve", "gp"];
    internal const int Count = 6;
    internal const int Seeds = 6;
    internal const string Columns = ",dataset,refMean,refSecond,q025,q975,meanMcse,secondMcse,below,above";

    internal static int FirstSeed(int id) => 7032000 + (id - 1) * Seeds + 1;

    // The two parameterizations see the same observations. Sampling streams are separate from data generation.
    internal static Dataset Create(string name, int id, bool refine = false)
    {
        Func<double> Noise(int family)
        {
            var rng = new Philox((ulong)(703000 + 100 * family + id));
            return () => NormalDistribution.Standard.Sample(rng);
        }

        return name switch
        {
            "regression" => Regression(Noise(1)),
            "centered" or "noncentered" => Hierarchy(Noise(2), name == "centered", refine),
            "curve" => Curve(Noise(3), refine),
            "gp" => GaussianProcess(Noise(4)),
            _ => throw new ArgumentException("Unknown model.", nameof(name))
        };
    }

    private static Dataset Regression(Func<double> noise)
    {
        var model = new Model();
        // Centered predictor, independent standard normal coefficients, known unit residual SD.
        var x = Enumerable.Range(-12, 25).Select(i => i / 8.0).ToArray();
        var response = x.Select(t => 0.5 - 0.75 * t + noise()).ToArray();
        var slope = model.Parameter("slope", new Normal(0, 1));
        var intercept = model.Parameter("intercept", new Normal(0, 1));
        model.Observe("y", new Normal(intercept + slope * Expr.Constant(x), 1), response);
        var variance = 1 / (1 + x.Sum(t => t * t));
        return new(model.Compile(), MarginalReference.Gaussian(variance * x.Select((t, i) => t * response[i]).Sum(), variance));
    }

    private static Dataset Hierarchy(Func<double> noise, bool centered, bool refine)
    {
        var model = new Model();
        // One noisy measurement per group. Integrating out the effects gives variance 1 + exp(2s).
        var observed = Enumerable.Range(0, 8).Select(_ => 0.3 * noise() + noise()).ToArray();
        var logSpread = model.Parameter("logSpread", new Normal(-1, 1.5));
        var spread = Functions.Exp(logSpread);
        var effects = model.Parameter("effect", centered ? new Normal(0, spread) : new Normal(0, 1),
            new Dimension("group", observed.Length));
        model.Observe("y", new Normal(centered ? effects : spread * effects, 1), observed);
        var squares = observed.Sum(y => y * y);
        return new(model.Compile(), MarginalReference.Integrate(s =>
        {
            var v = 1 + Math.Exp(2 * s);
            return -0.5 * (Math.Pow((s + 1) / 1.5, 2) + observed.Length * Math.Log(v) + squares / v);
        }, refine));
    }

    private static Dataset Curve(Func<double> noise, bool refine)
    {
        var model = new Model();
        // Saturating response with unknown amplitude and log half-saturation. Marginalize the
        // N(2,1) amplitude by completing the square in its deviation from 2.
        const double NoiseSd = 0.2;
        var dose = Enumerable.Range(1, 20).Select(i => i / 20.0).ToArray();
        var data = dose.Select(t => 2.5 * t / (0.8 + t) + NoiseSd * noise()).ToArray();
        var logHalf = model.Parameter("logHalf", new Normal(0, 1));
        var amplitude = model.Parameter("amplitude", new Normal(2, 1));
        var d = Expr.Constant(dose);
        model.Observe("y", new Normal(amplitude * d / (Functions.Exp(logHalf) + d), NoiseSd), data);
        return new(model.Compile(), MarginalReference.Integrate(s =>
        {
            var half = Math.Exp(s);
            double precision = 1, cross = 0, residual = 0;
            for (var i = 0; i < dose.Length; i++)
            {
                var basis = dose[i] / (half + dose[i]);
                var error = (data[i] - 2 * basis) / NoiseSd;
                var scaled = basis / NoiseSd;
                precision += scaled * scaled;
                cross += scaled * error;
                residual += error * error;
            }

            return -0.5 * (s * s + Math.Log(precision) + residual - cross * cross / precision);
        }, refine));
    }

    private static Dataset GaussianProcess(Func<double> noise)
    {
        var model = new Model();
        // Stationary Gaussian process with covariance rho^|i-j|. Condition in reverse order
        // with a scalar Kalman filter to recover the exact posterior at the first site.
        const double Rho = 0.9;
        const double ObservationVariance = 0.25;
        const double InnovationVariance = 1 - Rho * Rho;
        var innovation = Math.Sqrt(InnovationVariance);
        var truth = noise();
        var latent = model.Parameter("f0", new Normal(0, 1));
        var observations = new double[12];
        for (var i = 0; i < observations.Length; i++)
        {
            if (i > 0)
            {
                truth = Rho * truth + innovation * noise();
                latent = model.Parameter($"f{i}", new Normal(Rho * latent, innovation));
            }

            observations[i] = truth + 0.5 * noise();
            model.Observe($"y{i}", new Normal(latent, 0.5), [observations[i]]);
        }

        double mean = 0, prediction = 1;
        for (var i = observations.Length - 1; i >= 0; i--)
        {
            var prior = Rho * Rho * prediction + InnovationVariance;
            var gain = prior / (prior + ObservationVariance);
            mean = (1 - gain) * Rho * mean + gain * observations[i];
            prediction = (1 - gain) * prior;
        }

        return new(model.Compile(), MarginalReference.Gaussian(mean, prediction));
    }
}
