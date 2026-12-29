// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Bayesian.Samples;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Bayesian;

// Checks the models in samples/CatchRates. ReferenceValues/README.md describes the reference and its limits.
public sealed class CatchModelTests
{
    // The seed, the lengths, the false alarm rate and the limits on mixing were fixed before the first comparison. If a
    // check fails, look for the cause. Another seed would hide it.
    private const ulong Seed = 20261229;
    private const double FalseAlarmRate = 0.001;
    private const double LeastEffectiveSampleSize = 4000;
    private const double LargestRHat = 1.01;
    private const int Seen = 18;

    private static readonly Angler[] s_anglers =
        CatchModel.Read(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "Catches.csv"));
    private static readonly JsonElement s_reference = ReferenceFile.Load("count_mixtures.json");

    [Fact]
    public void TheReferenceUsesTheAnglersInTheSample()
    {
        Assert.Equal(ReferenceFile.Doubles(s_reference.GetProperty("age")), s_anglers.Select(angler => angler.Age));
        Assert.Equal(ReferenceFile.Doubles(s_reference.GetProperty("trips")), s_anglers.Select(angler => (double)angler.Trips));
        Assert.Equal(ReferenceFile.Doubles(s_reference.GetProperty("fish")), s_anglers.Select(angler => (double)angler.Fish));

        // Three anglers landed nothing. Their logarithms do not exist, but their probabilities do.
        Assert.Equal(["3", "12", "19"], s_anglers.Where(angler => angler.Fish == 0).Select(angler => angler.Name));
        Assert.Equal(45, CatchModel.MeanAge(s_anglers));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachFormMatchesTheModelWrittenInYears(bool centered)
    {
        double[] inYears = [-0.5, 0.01, -0.001];
        const double precision = 2.5;
        var sd = 1 / Math.Sqrt(precision);
        double[] effects = [.. s_anglers.Select((_, i) => 0.05 * (i - 11))];

        // Write the density with ages in years and the variance of 1000 that the example states for each coefficient.
        // The gamma function of 0.001 is 999.4237724845955.
        var expected = (0.001 * Math.Log(0.001)) - Math.Log(999.4237724845955) - (0.999 * Math.Log(precision)) - (0.001 * precision);
        expected += inYears.Sum(value => new NormalDistribution(0, Math.Sqrt(1000)).LogDensity(value));
        for (var i = 0; i < s_anglers.Length; i++)
        {
            var (age, trips, fish) = (s_anglers[i].Age - 45, s_anglers[i].Trips, s_anglers[i].Fish);
            var mean = trips * Math.Exp(inYears[0] + (inYears[1] * age) + (inYears[2] * age * age) + effects[i]);
            expected += (fish * Math.Log(mean)) - mean - Enumerable.Range(1, fish).Sum(k => Math.Log(k));
            expected += new NormalDistribution(0, sd).LogDensity(effects[i]);
        }

        // The sampler works with decades, the logarithm of the precision and, in one form, effects divided by their
        // standard deviation. A density changes by the logarithm of each factor.
        expected += Math.Log(precision) - Math.Log(10) - Math.Log(100);
        if (!centered)
        {
            expected += effects.Length * Math.Log(sd);
        }

        double[] position = [inYears[0], 10 * inYears[1], 100 * inYears[2], Math.Log(precision),
            .. effects.Select(effect => centered ? effect : effect / sd)];
        var target = CatchModel.LogNormalRates(CatchModel.Rates(s_anglers), centered).Compile();
        Assert.Equal(["beta", "precision", centered ? "effect" : "z"], target.Parameters.Select(parameter => parameter.Name));
        Assert.Equal(expected, target.Evaluate(position, new double[position.Length]), 1e-10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void ARowWithoutTripsIsRefused(int trips)
    {
        var error = Assert.Throws<ArgumentException>(() =>
            CatchModel.Rates([s_anglers[0], s_anglers[1] with { Trips = trips }, s_anglers[2]]));
        Assert.Contains("positive finite exposure", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AveragingTheProbabilityOverTheEffectMatchesTheIntegral()
    {
        foreach (var row in s_reference.GetProperty("integrated").EnumerateArray().Select(ReferenceFile.Doubles))
        {
            var actual = Values(CatchModel.LogProbabilities(Expr.Constant([row[0]]), row[1], [(int)row[2]]));
            Assert.Equal(row[3], Assert.Single(actual), 1e-9);
        }
    }

    [Theory]
    [InlineData("equal", 0.0)]
    [InlineData("gamma", 2.5)]
    [InlineData("logNormal", 0.6)]
    public void EachLawHasTheMomentsOfItsMixture(string law, double spread)
    {
        // Fix the coefficients and the spread. An angler with effect zero lands half a fish per trip.
        const int trips = 10;
        const double typical = trips * 0.5;
        var rateVariance = law switch
        {
            "gamma" => typical * typical / spread,
            "logNormal" => typical * typical * Math.Exp(spread * spread) * (Math.Exp(spread * spread) - 1),
            _ => 0,
        };
        var mean = law == "logNormal" ? typical * Math.Exp(spread * spread / 2) : typical;
        var chances = Chances(law, typical, spread, 500);
        Assert.Equal(1, chances.Sum(), 1e-12);
        var first = chances.Select((chance, count) => count * chance).Sum();
        var second = chances.Select((chance, count) => (count - first) * (count - first) * chance).Sum();

        // The variance of a count is the mean of the Poisson variance plus the variance of the Poisson mean.
        Assert.Equal(mean, first, 1e-9);
        Assert.Equal(mean + rateVariance, second, 1e-7);
    }

    [Fact]
    public void LawsWithOneMeanAndVarianceDisagreeAboutZeroAndLargeCounts()
    {
        // The gamma and log-normal mixtures both have mean 5 and variance 15.
        var sd = Math.Sqrt(Math.Log(1.4));
        var matched = s_reference.GetProperty("matched");
        foreach (var (law, typical, spread) in new[] {
            ("equal", 5.0, 0.0), ("gamma", 5.0, 2.5), ("logNormal", 5 * Math.Exp(-sd * sd / 2), sd) })
        {
            var expected = ReferenceFile.Doubles(matched.GetProperty(law));
            var chances = Chances(law, typical, spread, 20);
            Assert.Equal(expected[0], chances[0], 1e-10);
            Assert.Equal(expected[1], 1 - chances.Sum(), 1e-10);
        }

        var (gamma, logNormal) = (ReferenceFile.Doubles(matched.GetProperty("gamma")), ReferenceFile.Doubles(matched.GetProperty("logNormal")));
        Assert.True(gamma[0] > 1.4 * logNormal[0]);
        Assert.True(logNormal[1] > 1.4 * gamma[1]);
    }

    [Fact]
    public void AMixedModelWithoutPriorsMaximizesTheIntegratedLikelihood()
    {
        // This fit has no priors and gives one best value for each quantity. Keep it apart from the posterior.
        var spec = CatchModel.Rates(s_anglers);
        string[] names = [.. s_anglers.Select(angler => angler.Name)];
        var groups = GroupIndex.Create(Series.Create(names, name: "angler"), names);
        var varying = spec.WithVarying(groups, new DesignMatrixBuilder(s_anglers.Length).Intercept().Build());
        var fit = GeneralizedLinearMixedModel.Fit(varying, MixedModelMethod.AdaptiveQuadrature, tolerance: 1e-9).GetFitOrThrow();

        var expected = s_reference.GetProperty("maximumLikelihood");
        var beta = ReferenceFile.Doubles(expected.GetProperty("betaInYears"));
        var sd = Math.Sqrt(fit.Varying[0].Covariance[0, 0]);
        Assert.Equal(beta[0], fit.Coefficients[0], 1e-6);
        Assert.Equal(beta[1], fit.Coefficients[1] / 10, 1e-6);
        Assert.Equal(beta[2], fit.Coefficients[2] / 100, 1e-7);
        Assert.Equal(expected.GetProperty("sd").GetDouble(), sd, 1e-6);
        Assert.Equal(expected.GetProperty("logLikelihood").GetDouble(), fit.LogLikelihood, 1e-8);

        // The recipe that scores a new angler adds up to the same likelihood.
        double[] logMeans = [.. s_anglers.Select(angler =>
        {
            var row = CatchModel.Columns(angler.Age - 45);
            return Math.Log(angler.Trips) + row.Select((value, i) => value * fit.Coefficients[i]).Sum();
        })];
        Assert.Equal(fit.LogLikelihood,
            Values(CatchModel.LogProbabilities(Expr.Constant(logMeans), sd, [.. s_anglers.Select(angler => angler.Fish)])).Sum(), 1e-8);

        // The posterior mean averages over larger values too, so it exceeds the most likely one.
        Assert.True(ReferenceFile.Doubles(s_reference.GetProperty("logNormal").GetProperty("sd"))[0] > 1.1 * sd);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Tier", "Slow")]
    public void DrawsMatchTheIntegratedPosterior(bool centered)
    {
        var token = TestContext.Current.CancellationToken;
        var spec = CatchModel.Rates(s_anglers);
        var options = new NutsOptions(Seed) { Chains = 4, Warmup = 1000, Draws = 10_000, TargetAcceptance = 0.95 };
        var fit = CatchModel.LogNormalRates(spec, centered).Sample(options, cancellationToken: token);

        // Ten trips by one angler from the data, and ten by a new angler of the same age.
        var next = fit.BeginUpdate();
        next.RetainAll();
        var sd = next.Fitted("sd");
        var typical = Functions.Sum(CatchModel.Columns(s_anglers[Seen].Age - 45) * next.Fitted("beta"));
        next.Deterministic("typical", Functions.Exp(typical));
        next.Deterministic("known", Functions.Exp(typical + next.Fitted("effect")[Seen]));
        var rate = next.Deterministic("new", Functions.Exp(typical + next.Parameter("newEffect", new Normal(0, sd))));
        next.Outcome("fish", new Poisson(10 * rate), 1);
        var draws = next.Update(seed: Seed + 1, cancellationToken: token);
        var fish = next.Simulate(draws, Seed + 2, token)["fish"];

        var expected = s_reference.GetProperty("logNormal");
        var beta = expected.GetProperty("betaInYears");
        List<(string Name, double Expected, IReadOnlyList<double[]> Values)> checks = [];
        AddMoments("intercept", beta[0], draws["betaInYears"].ByChain(0));
        AddMoments("age", beta[1], draws["betaInYears"].ByChain(1));
        AddMoments("ageSquared", beta[2], draws["betaInYears"].ByChain(2));
        AddMoments("sd", expected.GetProperty("sd"), draws["sd"].ByChain());
        AddMoments("knownRate", expected.GetProperty("knownRate"), draws["known"].ByChain());
        Add("knownNone", draws["known"], value => Math.Exp(-10 * value));
        Add("newNone", fish, value => value == 0 ? 1 : 0);
        Add("newMany", fish, value => value >= 20 ? 1 : 0);
        Add("newRateAtMostHalf", draws["new"], value => value <= 0.5 ? 1 : 0);

        // An angler with effect zero cannot stand for a new one, so these two comparisons must fail.
        var correct = checks.Count;
        Add("newNone", draws["typical"], value => Math.Exp(-10 * value));
        Add("newRateAtMostHalf", draws["typical"], value => value <= 0.5 ? 1 : 0);

        // The two forms share the false alarm rate, and each correct comparison gets an equal part of it.
        var threshold = NormalDistribution.Standard.UpperQuantile(FalseAlarmRate / (2 * correct) / 2);
        var sampled = fit.CheckSampling().Passed;
        List<double> differences = [];
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"Seed {Seed}. Each difference should be at most {threshold:F2} standard errors.");
        foreach (var (name, exact, values) in checks)
        {
            if (differences.Count == correct)
            {
                report.AppendLine("With effect zero in place of a new effect, each difference should be larger.");
            }

            double[] all = [.. values.SelectMany(chain => chain)];
            var size = ChainDiagnostics.EffectiveSampleSize(values);
            var rHat = ChainDiagnostics.RankNormalizedRHat(values);
            var difference = (Stats.Mean<double>(all) - exact) / (Stats.StandardDeviation<double>(all) / Math.Sqrt(size));
            sampled &= size >= LeastEffectiveSampleSize && rHat <= LargestRHat;
            differences.Add(Math.Abs(difference));
            report.AppendLine(CultureInfo.InvariantCulture, $"  {name,-18} {difference,6:F2}  ESS {size,6:F0}  R-hat {rHat:F4}");
        }

        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.True(sampled, report.ToString());
        Assert.True(differences.Take(correct).All(difference => difference <= threshold), report.ToString());
        Assert.True(differences.Skip(correct).All(difference => difference > threshold), report.ToString());

        void AddMoments(string name, JsonElement moments, IReadOnlyList<double[]> values)
        {
            var (mean, deviation) = (moments[0].GetDouble(), moments[1].GetDouble());
            checks.Add((name, mean, values));
            checks.Add(($"{name}^2", (mean * mean) + (deviation * deviation), [.. values.Select(chain => chain.Select(v => v * v).ToArray())]));
        }

        void Add(string name, VariableDraws source, Func<double, double> value) =>
            checks.Add((name, expected.GetProperty(name).GetDouble(), [.. source.ByChain().Select(chain => chain.Select(value).ToArray())]));
    }

    private static double[] Chances(string law, double typical, double spread, int length)
    {
        int[] counts = [.. Enumerable.Range(0, length)];
        var response = Response.Poisson(counts);
        var logs = law switch
        {
            "gamma" => new NegativeBinomial(typical, spread).LogProbabilities(response),
            "logNormal" => CatchModel.LogProbabilities(Expr.Constant([.. counts.Select(_ => Math.Log(typical))]), spread, counts),
            _ => new Poisson(typical).LogProbabilities(response),
        };
        return [.. Values(logs).Select(Math.Exp)];
    }

    // Nothing in the expression depends on the parameter, so one draw from its prior gives the value.
    private static double[] Values(Expr expression)
    {
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Deterministic("value", expression);
        var draws = model.SamplePrior(1, 1, TestContext.Current.CancellationToken)["value"];
        return [.. Enumerable.Range(0, draws.Length).Select(i => draws.Draws(i)[0])];
    }
}
