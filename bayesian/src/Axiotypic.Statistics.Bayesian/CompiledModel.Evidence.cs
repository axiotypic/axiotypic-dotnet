// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Integrates named observations in declaration order over independent draws from the joint prior.</summary>
    /// <param name="draws">Number of prior draws, at least two.</param>
    /// <param name="seed">Seed for <see cref="SamplePrior"/>.</param>
    /// <param name="transformation">Common response transformation, including its parameters, or "identity".</param>
    /// <param name="minimumEffectiveSampleSize">Minimum effective weight count required after every batch.</param>
    /// <param name="cancellationToken">Cancels drawing and evaluation.</param>
    /// <remarks>
    /// Identify every batch with <see cref="Model.IdentifyObservations"/>. Use unique keys across batches.
    /// The declared scale includes units. Each built-in likelihood supplies a density or a probability mass
    /// on that scale. The transformation is a comparison label. It does not transform data or add a Jacobian.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The model lacks keyed data, proper sampleable priors or supported likelihoods.</exception>
    /// <exception cref="ArithmeticException">A log likelihood or evidence is not finite.</exception>
    public ModelEvidence EstimateEvidence(int draws, ulong seed, string transformation,
        double minimumEffectiveSampleSize = 100, CancellationToken cancellationToken = default)
        => IntegrateEvidence(draws, seed, transformation, minimumEffectiveSampleSize, cancellationToken).Evidence;

    internal (ModelEvidence Evidence, PriorDraws Prior, ImportanceWeights Weights) IntegrateEvidence(
        int draws, ulong seed, string transformation, double minimumEffectiveSampleSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(draws, 2);
        ArgumentException.ThrowIfNullOrWhiteSpace(transformation);
        if (!double.IsFinite(minimumEffectiveSampleSize) || minimumEffectiveSampleSize < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumEffectiveSampleSize));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var targets = EvidenceTargets();
        var prior = SamplePrior(draws, seed, cancellationToken);
        var inputs = Bind(prior, cancellationToken);
        var batches = new EvidenceBatch[targets.Length];
        var logWeights = new double[draws];
        Array.Fill(logWeights, -Math.Log(draws));
        var joint = new double[draws];
        ImportanceWeights? weights = null;
        var total = new CompensatedSum();
        for (var i = 0; i < batches.Length; i++)
        {
            var observed = _observations[i];
            EvaluateTerms(prior, inputs, [(observed.Name, observed.Terms)], (index, _, terms) =>
            {
                joint[index] = PredictiveScore.Total(terms);
            }, cancellationToken);

            var increment = UpdateEvidence(logWeights, joint);
            total.Add(increment);
            if (!double.IsFinite(total.Value))
            {
                throw new OverflowException("The cumulative log evidence overflowed.");
            }

            // Preserve log weights even when the corresponding probability rounds to zero.
            var previous = weights?.Normalized;
            weights = new ImportanceWeights(logWeights, prior, smooth: false, cancellationToken);
            batches[i] = new EvidenceBatch(targets[i], increment, weights, previous, minimumEffectiveSampleSize);
        }

        return (new ModelEvidence(transformation, batches, total.Value), prior, weights!);
    }

    // A batch contributes E[likelihood | earlier batches]. Keep the same joint draw across all observations.
    internal static double UpdateEvidence(Span<double> logWeights, ReadOnlySpan<double> joint)
    {
        var peak = double.NegativeInfinity;
        foreach (var value in joint)
        {
            peak = Math.Max(peak, value);
        }

        for (var i = 0; i < joint.Length; i++)
        {
            logWeights[i] += joint[i] - peak;
        }

        var normalizer = LogSumKernels.LogSumExp(logWeights);
        if (!double.IsFinite(normalizer))
        {
            throw new ArithmeticException("The evidence cannot be resolved on the supplied draws.");
        }

        for (var i = 0; i < joint.Length; i++)
        {
            logWeights[i] -= normalizer;
        }

        return peak + normalizer;
    }

    private ScoringTarget[] EvidenceTargets()
    {
        if (_priors is null || _priors.Any(p => p == default || p.Distribution is CustomDistribution ||
            p.Columns?.Any(column => column is CustomDistribution) == true))
        {
            throw new InvalidOperationException("Evidence requires proper built-in priors and no custom log factors.");
        }

        if (_observations.Length == 0)
        {
            throw new InvalidOperationException("Evidence requires observed data.");
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        return Array.ConvertAll(_observations, observed =>
        {
            // The caller chooses the name of a custom distribution, so look at its type.
            if (observed.Distribution == "Custom" || observed.Continuous is CustomDistribution ||
                Array.Exists(_outcomes, outcome => outcome.Name == observed.Name && outcome.Counts is CustomCountDistribution))
            {
                throw new InvalidOperationException("Evidence requires normalized built-in likelihoods.");
            }

            var target = observed.Target ?? throw new InvalidOperationException(
                $"Use IdentifyObservations to declare the rows, units and conditioning rule for '{observed.Name}'.");
            foreach (var key in target.RowKeys)
            {
                if (!keys.Add(key))
                {
                    throw new InvalidOperationException($"Repeated evidence for observation '{key}'.");
                }
            }

            return new ScoringTarget(observed.Name, observed.Kind, observed.Data, observed.Trials, null,
                observed.UpperCounts, observed.Terms.Multivariate?.Columns ?? 1, target);
        });
    }
}
