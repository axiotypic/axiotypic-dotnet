// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The predictive evidence for one observed batch given all earlier batches.</summary>
/// <remarks>
/// For successive batches A and B, the probability of both equals the probability
/// of A times the conditional probability of B given A. The same rule applies to
/// densities for continuous measurements. On the log scale these two
/// contributions add. Reordering batches can change the separate contributions even
/// when the joint evidence is unchanged.
/// </remarks>
public sealed class EvidenceBatch
{
    internal EvidenceBatch(ScoringTarget target, double increment, ImportanceWeights weights, double[]? previous,
        double minimumEffectiveSampleSize)
    {
        Target = target;
        LogIncrement = increment;
        Weights = weights.Check;
        Passed = Weights.Passed && Weights.EffectiveSampleSize >= minimumEffectiveSampleSize;

        // The increment is a ratio of two sample averages on the same prior draws. The paired
        // delta method subtracts their normalized contributions before estimating the variance.
        var current = weights.Normalized;
        var uniform = 1.0 / current.Length;
        var change = new CompensatedSum();
        var cumulative = new CompensatedSum();
        for (var i = 0; i < current.Length; i++)
        {
            var delta = current[i] - (previous?[i] ?? uniform);
            var deviation = current[i] - uniform;
            change.Add(delta * delta);
            cumulative.Add(deviation * deviation);
        }

        var correction = (double)current.Length / (current.Length - 1);
        LogIncrementStandardError = Math.Sqrt(correction * change.Value);
        LogEvidenceStandardError = Math.Sqrt(correction * cumulative.Value);
    }

    internal ScoringTarget Target { get; }
    internal double LogEvidenceStandardError { get; }

    /// <summary>Gets the observation name.</summary>
    public string Name => Target.Name;
    /// <summary>Gets the log predictive density or log probability of this batch given its predecessors.</summary>
    public double LogIncrement { get; }
    /// <summary>Gets the estimated Monte Carlo standard error of the log increment.</summary>
    public double LogIncrementStandardError { get; }
    /// <summary>Gets the unsmoothed weight diagnostics after including this batch.</summary>
    public WeightCheck Weights { get; }
    /// <summary>Gets whether these weights pass the tail and effective count checks.</summary>
    public bool Passed { get; }
}
