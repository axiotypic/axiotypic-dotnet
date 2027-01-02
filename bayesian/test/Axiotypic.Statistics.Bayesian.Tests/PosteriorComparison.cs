// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

// The rules for comparing a fit with reference draws from posteriordb. The tests of Stan's own densities link this file,
// so that both checks use the same rules. The chain lengths, the target acceptance, the false alarm rate and the limits
// on mixing were fixed before the first comparison.
internal sealed record PosteriorComparison(string Name, ulong Seed, int Divergences, int DepthHits, TimeSpan Time,
    double Threshold, IReadOnlyList<PosteriorQuantity> Quantities)
{
    // The nominal chance that a correct sampler fails any comparison. Every mean and mean square gets an equal share.
    private const double FalseAlarmRate = 0.001;

    // With this many effective draws and the 10,000 of the reference, the nine posteriors of PublishedPosteriorTests have
    // a threshold of 0.07 posterior standard deviations.
    private const double LeastEffectiveSampleSize = 8000;
    private const double LargestRHat = 1.01;

    // The comparison means little unless the chains mixed. These checks do not use the reference.
    internal bool Sampled => Divergences == 0 && DepthHits == 0
        && Quantities.All(q => q.EffectiveSampleSize >= LeastEffectiveSampleSize && q.RHat <= LargestRHat);

    internal bool Matches => Quantities.All(q => Math.Abs(q.Difference) <= Threshold);

    internal string Report
    {
        get
        {
            var report = new StringBuilder();
            report.AppendLine(CultureInfo.InvariantCulture, $"{Name}. Seed {Seed}. {Time.TotalSeconds:F1} s.");
            report.AppendLine(CultureInfo.InvariantCulture,
                $"{Divergences} divergences. {DepthHits} trajectories at the depth limit.");
            report.AppendLine(CultureInfo.InvariantCulture,
                $"Each difference should be at most {Threshold:F2} combined standard errors.");
            foreach (var q in Quantities)
            {
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"  {q.Name,-12} {q.Difference,6:F2}  ESS {q.EffectiveSampleSize,6:F0}  R-hat {q.RHat:F4}");
            }

            return report.ToString();
        }
    }

    internal static NutsOptions Options(ulong seed, int maxDepth) => new(seed)
    {
        Chains = 4,
        Warmup = 1000,
        Draws = 20_000,
        // Short steps. At 0.95, one of 30 trial runs of Eight Schools had a divergence.
        TargetAcceptance = 0.99,
        MaxDepth = maxDepth,
    };

    // With 94 comparisons a share is 0.001 / 94, and a normal value exceeds 4.40 in size with that probability.
    internal static double ThresholdFor(int comparisons) =>
        NormalDistribution.Standard.UpperQuantile(FalseAlarmRate / comparisons / 2);

    /// <param name="reference">The published averages.</param>
    /// <param name="seed">The seed of the fit, for the report.</param>
    /// <param name="posterior">The fit.</param>
    /// <param name="chains">Gives the draws of a parameter of the reference, such as theta[3], for each chain.</param>
    /// <param name="threshold">The largest difference allowed, in combined standard errors.</param>
    /// <param name="time">How long the fit took.</param>
    internal static PosteriorComparison Compare(PosteriorReference reference, ulong seed, Posterior posterior,
        Func<string, IReadOnlyList<double[]>> chains, double threshold, TimeSpan time)
    {
        var quantities = new List<PosteriorQuantity>();
        for (var i = 0; i < reference.Parameters.Count; i++)
        {
            var label = reference.Parameters[i];
            var draws = chains(label);
            Add(label, draws, reference.Mean[i], reference.MeanError[i]);
            Add($"{label}^2", [.. draws.Select(c => c.Select(v => v * v).ToArray())], reference.MeanSquare[i],
                reference.MeanSquareError[i]);
        }

        return new(reference.Name, seed, posterior.Divergences, posterior.MaximumDepthHits, time, threshold, quantities);

        void Add(string quantity, IReadOnlyList<double[]> values, double mean, double error)
        {
            double[] all = [.. values.SelectMany(c => c)];
            var size = ChainDiagnostics.EffectiveSampleSize(values);
            var ours = Stats.StandardDeviation<double>(all) / Math.Sqrt(size);
            var difference = Stats.Mean<double>(all) - mean;
            quantities.Add(new(quantity, difference / Math.Sqrt((ours * ours) + (error * error)), size,
                ChainDiagnostics.RankNormalizedRHat(values)));
        }
    }
}

/// <summary>One mean or mean square. The difference is in combined Monte Carlo standard errors.</summary>
internal sealed record PosteriorQuantity(string Name, double Difference, double EffectiveSampleSize, double RHat);

/// <summary>The average and the average square of each parameter in the reference draws, with their standard errors.</summary>
internal sealed record PosteriorReference(string Name, IReadOnlyList<string> Parameters, IReadOnlyList<double> Mean,
    IReadOnlyList<double> MeanError, IReadOnlyList<double> MeanSquare, IReadOnlyList<double> MeanSquareError);
