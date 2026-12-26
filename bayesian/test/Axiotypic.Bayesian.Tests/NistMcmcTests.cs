// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

// Compares our draws with the posteriors that NIST certifies. nist_mcmc.py sets the digits to require from the data and
// the exact posterior. The seeds, the chain lengths, the target acceptance and the limits on mixing were fixed before
// the first comparison. If a check fails, look for the cause. Another seed would hide it.
public sealed class NistMcmcTests
{
    private const ulong Seed = 20261224;
    private const double LargestRHat = 1.01;

    // The tests name every dataset and statistic, so one that is missing from the file is an error.
    private static readonly string[] s_datasets = ["mcmc01", "mcmc02", "mcmc03", "mcmc04", "mcmc05", "mcmc06"];
    private static readonly string[] s_parameters = ["mu", "sigma"];
    private static readonly string[] s_statistics = ["mean", "standardDeviation", "lower", "median", "upper"];

    private static readonly JsonElement s_reference = ReferenceFile.Load("nist_mcmc.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");

    // The digits allow for the Monte Carlo error of this many draws.
    private static readonly double s_effectiveDraws = s_reference.GetProperty("effectiveDraws").GetDouble();

    public static TheoryData<string> Datasets => [.. s_datasets];

    [Fact]
    public void TheReferenceFileHoldsEveryDatasetAndStatistic()
    {
        Assert.Equal(s_datasets, s_cases.EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        Assert.Equal(10_000, s_effectiveDraws);

        // NIST adds a power of ten to the same 11 values, which changes only the location of mu.
        double[] tenths = [2, 1, 3, 1, 3, 1, 3, 1, 3, 1, 3];
        var first = ReferenceFile.Find(s_cases, "mcmc01");
        for (var i = 0; i < s_datasets.Length; i++)
        {
            var entry = ReferenceFile.Find(s_cases, s_datasets[i]);
            var offset = Math.Pow(10, 8 + i);
            Assert.Equal(tenths.Select(t => offset + (t / 10)), ReferenceFile.Doubles(entry.GetProperty("y")));
            foreach (var parameter in s_parameters)
            {
                Assert.Equal(s_statistics, entry.GetProperty(parameter).EnumerateObject().Select(p => p.Name));
                foreach (var statistic in s_statistics)
                {
                    var shift = parameter == "mu" && statistic != "standardDeviation" ? offset - 1e8 : 0;
                    var expected = Certified(first, parameter, statistic) + shift;
                    var tolerance = shift == 0 ? 0 : Math.BitIncrement(offset) - offset;
                    Assert.Equal(expected, Certified(entry, parameter, statistic), tolerance);
                }
            }
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Datasets))]
    public void DrawsMatchTheCertifiedPosterior(string name)
    {
        var result = Run(name, sigmaPower: -1);
        Assert.True(result.Sampled, result.Report);
        Assert.True(result.Matches, result.Report);
    }

    // A flat prior on sigma, in place of 1 / sigma, moves the mean of sigma by a quarter of its standard deviation.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AWrongPriorFails()
    {
        var result = Run("mcmc01", sigmaPower: 0);
        Assert.True(result.Sampled, result.Report);
        Assert.False(result.Matches, result.Report);
    }

    private static double Certified(JsonElement entry, string parameter, string statistic)
    {
        return entry.GetProperty(parameter).GetProperty(statistic).GetProperty("certified").GetDouble();
    }

    private static Result Run(string name, int sigmaPower)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));

        // The prior density of mu and sigma is sigma to this power. The change of variables to log sigma adds one.
        var model = new Model();
        var mu = model.FreeParameter("mu");
        var logSigma = model.FreeParameter("log_sigma");
        var sigma = model.Deterministic("sigma", Functions.Exp(logSigma));
        model.AddLogDensity((sigmaPower + 1) * logSigma);
        model.Observe("y", new Normal(mu, sigma), y);

        // The default starts near zero are too far away.
        double[] start =
            [SpanPrimitives.Mean<double>(y), Math.Log(SpanPrimitives.StandardDeviation<double>(y))];
        var options = new NutsOptions(Seed + (ulong)Array.IndexOf(s_datasets, name) + 1)
        {
            Chains = 4,
            Warmup = 1000,
            Draws = 20_000,
            TargetAcceptance = 0.95,
        };
        var posterior = model.Sample(options, [.. Enumerable.Repeat(start, options.Chains)],
            TestContext.Current.CancellationToken);

        var comparisons = new List<Comparison>();
        foreach (var parameter in s_parameters)
        {
            var draws = posterior[parameter];
            var chains = draws.ByChain();
            var summary = draws.Summary(level: 0.95);
            var center = Certified(entry, parameter, "mean");
            foreach (var statistic in s_statistics)
            {
                var certified = Certified(entry, parameter, statistic);

                // The Monte Carlo error of each statistic depends on how well the chains mix for its own quantity.
                var (actual, quantity) = statistic switch
                {
                    "mean" => (summary.Mean, (Func<double, double>)(x => x)),
                    "standardDeviation" => (summary.StandardDeviation, x => (x - center) * (x - center)),
                    "lower" => (summary.Lower, x => x <= certified ? 1 : 0),
                    "median" => (draws.Quantile(0.5), x => x <= certified ? 1 : 0),
                    "upper" => (summary.Upper, x => x <= certified ? 1 : 0),
                    _ => throw new InvalidOperationException($"No statistic '{statistic}'."),
                };
                double[][] values = [.. chains.Select(c => Array.ConvertAll(c, x => quantity(x)))];
                var required = entry.GetProperty(parameter).GetProperty(statistic).GetProperty("digits").GetDouble();
                comparisons.Add(new($"{parameter} {statistic}", certified, actual, required,
                    ChainDiagnostics.EffectiveSampleSize(values), ChainDiagnostics.SplitRHat(values)));
            }
        }

        var result = new Result(name, options.Seed, posterior.Divergences, posterior.MaximumDepthHits, comparisons);
        TestContext.Current.TestOutputHelper?.WriteLine(result.Report);
        return result;
    }

    private sealed record Comparison(string Name, double Certified, double Actual, double RequiredDigits,
        double EffectiveSampleSize, double RHat)
    {
        // The log relative error counts the correct digits. An exact match gives infinity.
        internal double Digits => -Math.Log10(Math.Abs((Actual - Certified) / Certified));
    }

    private sealed record Result(string Name, ulong Seed, int Divergences, int DepthHits, List<Comparison> Comparisons)
    {
        // The comparison means little unless the chains mixed. These checks do not use our summaries.
        internal bool Sampled => Divergences == 0 && DepthHits == 0
            && Comparisons.TrueForAll(c => c.EffectiveSampleSize >= s_effectiveDraws && c.RHat <= LargestRHat);

        internal bool Matches => Comparisons.TrueForAll(c => c.Digits >= c.RequiredDigits);

        internal string Report
        {
            get
            {
                var report = new StringBuilder();
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"{Name}. Seed {Seed}. {Divergences} divergences. {DepthHits} trajectories at the depth limit.");
                foreach (var c in Comparisons)
                {
                    report.AppendLine(CultureInfo.InvariantCulture,
                        $"  {c.Name,-23} NIST {c.Certified:R}, got {c.Actual:R}. {c.Digits:F2} correct digits, "
                        + $"{c.RequiredDigits:F2} required. ESS {c.EffectiveSampleSize:F0}. R-hat {c.RHat:F4}.");
                }

                return report.ToString();
            }
        }
    }
}
