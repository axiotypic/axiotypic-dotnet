// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Compares our draws with reference draws that Stan produced and posteriordb published. The seed, the chain lengths,
// the target acceptance, the depth limits, the false alarm rate and the limits on mixing were fixed before the first
// comparison. The threshold follows from the rate and the number of comparisons. If a check fails, look for the cause.
// Another seed would hide it.
public sealed class PublishedPosteriorTests
{
    private const ulong Seed = 20261223;

    // The nominal chance that a correct sampler fails any comparison. Every mean and mean square gets an equal share.
    // With 94 comparisons a share is 0.001 / 94, and a normal value exceeds 4.40 in size with that probability.
    private const double FalseAlarmRate = 0.001;

    // With this many effective draws and the 10,000 of the reference, the threshold is a shift of 0.07 posterior
    // standard deviations.
    private const double LeastEffectiveSampleSize = 8000;
    private const double LargestRHat = 1.01;

    private const string LatentCurve = "gp_pois_regr-gp_pois_regr";

    private static readonly JsonElement s_cases = JsonElement.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "published_posteriors.json"))).GetProperty("cases");

    // The comparisons run over what the file lists, so a case or parameter missing from it would go unnoticed.
    private static readonly (string Name, string[] Parameters)[] s_expected =
    [
        ("eight_schools-eight_schools_noncentered",
        [
            "theta[1]", "theta[2]", "theta[3]", "theta[4]", "theta[5]", "theta[6]", "theta[7]", "theta[8]", "mu", "tau",
        ]),
        ("sblrc-blr", ["beta[1]", "beta[2]", "beta[3]", "beta[4]", "beta[5]", "sigma"]),
        ("kidiq-kidscore_momiq", ["beta[1]", "beta[2]", "sigma"]),
        ("radon_mn-radon_pooled", ["alpha", "beta", "sigma_y"]),
        ("wells_data-wells_dist100_model", ["alpha", "beta[1]"]),
        ("nes_logit_data-nes_logit_model", ["alpha", "beta[1]"]),
        ("gp_pois_regr-gp_regr", ["rho", "alpha", "sigma"]),
        (LatentCurve,
        [
            "rho", "alpha", "f[1]", "f[2]", "f[3]", "f[4]", "f[5]", "f[6]", "f[7]", "f[8]", "f[9]", "f[10]", "f[11]",
        ]),
        ("low_dim_gauss_mix-low_dim_gauss_mix", ["mu[1]", "mu[2]", "sigma[1]", "sigma[2]", "theta"]),
    ];

    private static readonly int s_comparisons =
        s_cases.EnumerateArray().Sum(c => 2 * c.GetProperty("parameters").GetArrayLength());

    private static readonly double s_threshold =
        NormalDistribution.Standard.UpperQuantile(FalseAlarmRate / s_comparisons / 2);

    public static TheoryData<string> Names =>
        [.. s_cases.EnumerateArray().Select(c => c.GetProperty("name").GetString()!)];

    [Fact]
    public void TheReferenceFileIsComplete()
    {
        Assert.Equal(s_expected.Select(c => c.Name), s_cases.EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        foreach (var (name, parameters) in s_expected)
        {
            var reference = s_cases.EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
            Assert.Equal(parameters, reference.GetProperty("parameters").EnumerateArray().Select(p => p.GetString()));
            Assert.All(["mean", "meanError", "meanSquare", "meanSquareError"], summary =>
                Assert.Equal(parameters.Length, reference.GetProperty(summary).GetArrayLength()));
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Names))]
    public void DrawsMatchThePublishedPosterior(string name)
    {
        var result = Run(name, data => Build(name, data));
        Assert.True(result.Sampled, result.Report);
        Assert.True(result.Matches, result.Report);
    }

    // Reweighting the reference draws to this prior moves the mean of tau by a third of its standard deviation.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AWrongPriorScaleFails()
    {
        var result = Run("eight_schools-eight_schools_noncentered", data => EightSchools(data, tauScale: 2.5));
        Assert.True(result.Sampled, result.Report);
        Assert.False(result.Matches, result.Report);
    }

    // The name sigma suggests a standard deviation, but Stan's program adds the value itself to the diagonal of the
    // covariance.
    [Fact]
    [Trait("Tier", "Slow")]
    public void ASquaredNoiseTermFails()
    {
        var result = Run("gp_pois_regr-gp_regr", data => MarginalCurve(data, squareNoise: true));
        Assert.True(result.Sampled, result.Report);
        Assert.False(result.Matches, result.Report);
    }

    private static Result Run(string name, Func<JsonElement, Model> build)
    {
        var token = TestContext.Current.CancellationToken;
        var reference = s_cases.EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
        var options = new NutsOptions(Seed)
        {
            Chains = 4,
            Warmup = 1000,
            Draws = 20_000,
            // Short steps. At 0.95, one of 30 trial runs of Eight Schools had a divergence.
            TargetAcceptance = 0.99,
            // In a trial of this model with another seed, 8 of 60,000 trajectories reached the default limit of 10. The
            // reference run allowed 15.
            MaxDepth = name == LatentCurve ? 12 : 10,
        };
        var clock = Stopwatch.StartNew();
        var posterior = build(reference.GetProperty("data")).Sample(options, cancellationToken: token);
        var result = Compare(name, posterior, reference, clock.Elapsed);
        TestContext.Current.TestOutputHelper?.WriteLine(result.Report);
        return result;
    }

    internal static Model Build(string name, JsonElement data)
    {
        return name switch
        {
            "eight_schools-eight_schools_noncentered" => EightSchools(data, tauScale: 5),
            "sblrc-blr" => LinearRegression(data),
            "kidiq-kidscore_momiq" => KidScore(data),
            PublishedRadon.Name => PublishedRadon.Build(data),
            "wells_data-wells_dist100_model" => Logistic(data, "switched", "dist", 100),
            "nes_logit_data-nes_logit_model" => Logistic(data, "vote", "income", 1),
            "gp_pois_regr-gp_regr" => MarginalCurve(data),
            LatentCurve => PoissonCurve(data),
            "low_dim_gauss_mix-low_dim_gauss_mix" => Mixture(data),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No model for this posterior."),
        };
    }

    // Each model repeats the Stan program that the reference file links to. Stan names a parameter as we do, and counts
    // its elements from one.
    private static Model EightSchools(JsonElement data, double tauScale, bool manual = false)
    {
        var y = Doubles(data.GetProperty("y"));
        var schools = new Dimension("school", y.Length);
        var model = new Model();
        var z = model.Parameter("theta_trans", new Normal(0, 1), schools);
        var mu = model.Parameter("mu", new Normal(0, 5));

        var tau = HalfCauchy(model, "tau", tauScale, manual);

        var theta = model.Deterministic("theta", mu + (tau * z), schools);
        model.Observe("y", new Normal(theta, Expr.Constant(Doubles(data.GetProperty("sigma")))), y);
        return model;
    }

    internal static Model LinearRegression(JsonElement data, double priorFactor = 1, bool omitJacobian = false)
    {
        var y = Doubles(data.GetProperty("y"));
        double[] x = [.. data.GetProperty("X").EnumerateArray().SelectMany(Doubles)];
        var columns = x.Length / y.Length;
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 10 * priorFactor), new Dimension("column", columns));
        var sigma = model.Parameter("sigma", new HalfNormal(10 * priorFactor));
        if (omitJacobian)
        {
            PublishedRadon.OmitJacobian(model, sigma);
        }

        var mean = Functions.Dot(new ReadOnlyTensorSpan<double>(x, [y.Length, columns]), beta);
        model.Observe("y", new Normal(mean, sigma), y);
        return model;
    }

    internal static Model KidScore(JsonElement data, bool manual = false, double priorFactor = 1,
        bool omitJacobian = false)
    {
        var model = new Model();

        // The coefficients have flat priors.
        var beta = model.FreeParameter("beta", new Dimension("coefficient", 2));
        var sigma = HalfCauchy(model, "sigma", 2.5 * priorFactor, manual);
        if (omitJacobian)
        {
            PublishedRadon.OmitJacobian(model, sigma);
        }

        var mean = Functions.Gather(beta, [0])
            + (Functions.Gather(beta, [1]) * Expr.Constant(Doubles(data.GetProperty("mom_iq"))));
        model.Observe("kid_score", new Normal(mean, sigma), Doubles(data.GetProperty("kid_score")));
        return model;
    }

    private static Expr HalfCauchy(Model model, string name, double scale, bool manual)
    {
        if (!manual)
        {
            return model.Parameter(name, new HalfStudentT(1, scale));
        }

        // The original factor omits log(2 / (π scale)). The logarithm adds the change of variables.
        var log = model.FreeParameter("log_" + name);
        var value = model.Deterministic(name, Functions.Exp(log));
        var ratio = value / scale;
        model.AddLogDensity(log - Functions.Log(1 + (ratio * ratio)));
        return value;
    }

    [Theory]
    [InlineData("eight_schools-eight_schools_noncentered", 5)]
    [InlineData("kidiq-kidscore_momiq", 2.5)]
    public void HalfStudentTAddsOnlyTheMissingConstant(string name, double scale)
    {
        var data = s_cases.EnumerateArray().Single(c => c.GetProperty("name").GetString() == name).GetProperty("data");
        var before = (scale == 5 ? EightSchools(data, scale, manual: true) : KidScore(data, manual: true)).Compile();
        var after = Build(name, data).Compile();
        var left = new double[before.CoordinateCount];
        var right = new double[after.CoordinateCount];
        var point = Enumerable.Repeat(0.5, left.Length).ToArray();
        foreach (var log in new[] { -0.3, 1.0, 3.0 })
        {
            point[^1] = log;
            var expected = before.Evaluate(point, left) + Math.Log(2 / (Math.PI * scale));
            Assert.Equal(expected, after.Evaluate(point, right), 2e-14 * Math.Abs(expected));
            for (var j = 0; j < left.Length; j++)
            {
                Assert.Equal(left[j], right[j], 2e-14 * Math.Max(1, Math.Abs(left[j])));
            }
        }
    }

    // Logistic regression on one predictor, with flat priors.
    private static Model Logistic(JsonElement data, string response, string predictor, double unit)
    {
        var y = Expr.Constant(Doubles(data.GetProperty(response)));
        var model = new Model();
        var alpha = model.FreeParameter("alpha");
        var beta = model.FreeParameter("beta");
        var eta = alpha + (beta * (Expr.Constant(Doubles(data.GetProperty(predictor))) / unit));
        model.AddLogDensity(Functions.Sum((y * Functions.LogLogistic(eta)) + ((1 - y) * Functions.Log1mLogistic(eta))));
        return model;
    }

    // A Gaussian process with the curve integrated out.
    private static Model MarginalCurve(JsonElement data, bool squareNoise = false)
    {
        var model = new Model();
        var rho = model.Parameter("rho", new Gamma(25, 4));
        var alpha = model.Parameter("alpha", new HalfNormal(2));
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        model.ObserveGaussianProcess("y", Doubles(data.GetProperty("x")), Doubles(data.GetProperty("y")), rho,
            alpha * alpha, noiseVariance: squareNoise ? sigma * sigma : sigma);
        return model;
    }

    // A Gaussian process as the logarithm of a Poisson rate. The sampler moves the independent values behind the curve.
    private static Model PoissonCurve(JsonElement data)
    {
        var model = new Model();
        var rho = model.Parameter("rho", new Gamma(25, 4));
        var alpha = model.Parameter("alpha", new HalfNormal(2));
        var f = model.GaussianProcess("f", Doubles(data.GetProperty("x")), rho, alpha * alpha, jitter: 1e-10);
        var counts = data.GetProperty("k").Deserialize<int[]>();
        model.Observe("k", new Poisson(Functions.Exp(f.Values)), Response.Poisson(counts));
        return model;
    }

    // Two normal distributions with their means in order.
    private static Model Mixture(JsonElement data)
    {
        var y = Doubles(data.GetProperty("y"));
        var component = new Dimension("component", 2);
        var model = new Model();

        // The upper mean is the lower one plus a positive gap. The first term is the change of variables for the
        // logarithm of the gap. The second gives each mean a normal prior with a standard deviation of 2.
        var low = model.FreeParameter("low");
        var logGap = model.FreeParameter("log_gap");
        var mu = model.Deterministic("mu", low + (Functions.Exp(logGap) * Expr.Constant([0, 1])), component);
        model.AddLogDensity(logGap - (Functions.Sum(mu * mu) / 8));

        var sigma = model.Parameter("sigma", new HalfNormal(2), component);
        var theta = model.Parameter("theta", new Beta(5, 5));
        model.AddLogDensity(Functions.Sum(Functions.LogAddExp(
            Functions.Log(theta) + Component(0), Functions.Log(1 - theta) + Component(1))));
        return model;

        Expr Component(int index) =>
            new Normal(Functions.Gather(mu, [index]), Functions.Gather(sigma, [index])).LogDensities(y);
    }

    private static Result Compare(string name, Posterior posterior, JsonElement reference, TimeSpan time)
    {
        var parameters = reference.GetProperty("parameters");
        var quantities = new List<Quantity>();
        for (var i = 0; i < parameters.GetArrayLength(); i++)
        {
            // A name such as theta[3], or tau.
            var label = parameters[i].GetString()!;
            var parts = label.Split('[', ']');
            var element = parts.Length == 1 ? 0 : int.Parse(parts[1], CultureInfo.InvariantCulture) - 1;
            var chains = posterior[parts[0]].ByChain(element);
            Add(label, chains, "mean", "meanError");
            Add($"{label}^2", [.. chains.Select(c => c.Select(v => v * v).ToArray())], "meanSquare", "meanSquareError");

            void Add(string quantity, IReadOnlyList<double[]> values, string mean, string error)
            {
                double[] all = [.. values.SelectMany(c => c)];
                var size = ChainDiagnostics.EffectiveSampleSize(values);
                var ours = Stats.StandardDeviation<double>(all) / Math.Sqrt(size);
                var theirs = reference.GetProperty(error)[i].GetDouble();
                var difference = Stats.Mean<double>(all) - reference.GetProperty(mean)[i].GetDouble();
                quantities.Add(new(quantity, difference / Math.Sqrt((ours * ours) + (theirs * theirs)), size,
                    ChainDiagnostics.RankNormalizedRHat(values)));
            }
        }

        return new(name, posterior.Divergences, posterior.MaximumDepthHits, time, quantities);
    }

    private static double[] Doubles(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(e => e.GetDouble())];
    }

    /// <summary>One mean or mean square. The difference is in combined Monte Carlo standard errors.</summary>
    private sealed record Quantity(string Name, double Difference, double EffectiveSampleSize, double RHat);

    private sealed record Result(string Name, int Divergences, int DepthHits, TimeSpan Time, List<Quantity> Quantities)
    {
        // The comparison means little unless the chains mixed. These checks do not use the reference.
        internal bool Sampled => Divergences == 0 && DepthHits == 0
            && Quantities.TrueForAll(q => q.EffectiveSampleSize >= LeastEffectiveSampleSize && q.RHat <= LargestRHat);

        internal bool Matches => Quantities.TrueForAll(q => Math.Abs(q.Difference) <= s_threshold);

        internal string Report
        {
            get
            {
                var report = new StringBuilder();
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"{Name}. Seed {Seed}. {Time.TotalSeconds:F1} s.");
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"{Divergences} divergences. {DepthHits} trajectories at the depth limit.");
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"Each difference should be at most {s_threshold:F2} combined standard errors.");
                foreach (var q in Quantities)
                {
                    report.AppendLine(CultureInfo.InvariantCulture,
                        $"  {q.Name,-12} {q.Difference,6:F2}  ESS {q.EffectiveSampleSize,6:F0}  R-hat {q.RHat:F4}");
                }

                return report.ToString();
            }
        }
    }
}
