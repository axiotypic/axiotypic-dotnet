// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Compares draws with a posterior that numerical integration gives to 14 digits. The seed, the chain lengths, the
// false alarm rate and the limits on mixing were fixed before the first comparison, and follow PublishedPosteriorTests.
// If a check fails, look for the cause. Another seed would hide it.
public sealed class NegativeBinomialPosteriorTests
{
    private const ulong Seed = 20261228;

    // The nominal chance that a correct sampler fails any of the four comparisons. Each gets an equal share.
    private const double FalseAlarmRate = 0.001;
    private const double LeastEffectiveSampleSize = 8000;
    private const double LargestRHat = 1.01;

    private static readonly string[] s_parameters = ["mean", "precision"];
    private static readonly double s_threshold =
        NormalDistribution.Standard.UpperQuantile(FalseAlarmRate / (2 * s_parameters.Length) / 2);

    [Fact]
    [Trait("Tier", "Slow")]
    public void DrawsMatchTheIntegratedPosterior()
    {
        var (sampled, matches, report) = Compare(precisionFactor: 1);
        Assert.True(sampled, report);
        Assert.True(matches, report);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void APrecisionThatIsTenPercentTooLargeFails()
    {
        var (sampled, matches, report) = Compare(precisionFactor: 1.1);
        Assert.True(sampled, report);
        Assert.False(matches, report);
    }

    private static (bool Sampled, bool Matches, string Report) Compare(double precisionFactor)
    {
        var reference = ReferenceFile.Load("negative_binomial_posterior.json");
        var counts = reference.GetProperty("counts").Deserialize<int[]>()!;
        var model = new Model();
        var mean = model.Parameter("mean", new Gamma(2, 0.5));
        var precision = model.Parameter("precision", new Exponential(0.5));
        model.Observe("events", new NegativeBinomial(mean, precisionFactor * precision), Response.Poisson(counts));
        var options = new NutsOptions(Seed) { Chains = 4, Warmup = 1000, Draws = 20_000, TargetAcceptance = 0.99 };
        var posterior = model.Sample(options, cancellationToken: TestContext.Current.CancellationToken);

        var sampled = posterior.Divergences == 0 && posterior.MaximumDepthHits == 0;
        var matches = true;
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Seed {Seed}. {posterior.Divergences} divergences. {posterior.MaximumDepthHits} trajectories at the depth limit.");
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Each difference should be at most {s_threshold:F2} standard errors.");
        foreach (var name in s_parameters)
        {
            var expected = ReferenceFile.Doubles(reference.GetProperty(name));
            var chains = posterior[name].ByChain(0);
            Add(name, chains, expected[0]);
            Add($"{name}^2", [.. chains.Select(c => c.Select(v => v * v).ToArray())], expected[1]);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        return (sampled, matches, report.ToString());

        void Add(string quantity, IReadOnlyList<double[]> values, double expected)
        {
            double[] all = [.. values.SelectMany(c => c)];
            var size = ChainDiagnostics.EffectiveSampleSize(values);
            var rHat = ChainDiagnostics.RankNormalizedRHat(values);
            var error = Stats.StandardDeviation<double>(all) / Math.Sqrt(size);
            var difference = (Stats.Mean<double>(all) - expected) / error;
            sampled &= size >= LeastEffectiveSampleSize && rHat <= LargestRHat;
            matches &= Math.Abs(difference) <= s_threshold;
            report.AppendLine(CultureInfo.InvariantCulture,
                $"  {quantity,-12} {difference,6:F2}  ESS {size,6:F0}  R-hat {rHat:F4}");
        }
    }
}
