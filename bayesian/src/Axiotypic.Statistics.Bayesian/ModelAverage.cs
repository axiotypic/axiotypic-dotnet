// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Bayesian model probabilities and complete prediction draws for one observation history.</summary>
/// <remarks>
/// <para>
/// For each candidate, multiply its prior model probability by the probability or
/// density it assigns to the observed data after averaging over its parameter prior.
/// Normalize those products to sum to one. For equally likely models, an evidence
/// ratio of two to one gives posterior model probabilities of 2/3 and 1/3.
/// </para>
/// These probabilities use prior model masses and joint evidence. For predictive stacking use <see cref="ModelRanking"/>.</remarks>
public sealed class ModelAverage
{
    private ModelAverage(IReadOnlyList<ObservationTarget> targets, Dictionary<string, ModelEvidence> evidence,
        Dictionary<string, double>? probabilities, MixedPredictions? predictions)
    {
        Targets = targets;
        Evidence = evidence.AsReadOnly();
        Probabilities = probabilities?.AsReadOnly();
        Predictions = predictions;
    }

    /// <summary>Gets the units and ordered keys of each output.</summary>
    public IReadOnlyList<ObservationTarget> Targets { get; }
    /// <summary>Gets the evidence and all batch diagnostics by model name, including any failures.</summary>
    public IReadOnlyDictionary<string, ModelEvidence> Evidence { get; }
    /// <summary>Gets posterior model probabilities, or null if a model with positive prior mass failed a weight check.</summary>
    public IReadOnlyDictionary<string, double>? Probabilities { get; }
    /// <summary>Gets equally weighted paths, or null when the probabilities are withheld.</summary>
    public MixedPredictions? Predictions { get; }

    /// <summary>Integrates each model and samples whole paths from the posterior mixture.</summary>
    /// <param name="models">Models of the same ordered batches with matching prediction targets.</param>
    /// <param name="draws">Prior draws per model and number of paths to return.</param>
    /// <param name="seed">Seed for mixing models in ordinal name order.</param>
    /// <param name="simulate">Simulate outcomes with observation noise. Only the default mode includes named calculations.</param>
    /// <param name="minimumEffectiveSampleSize">Minimum effective weight count required after each batch.</param>
    /// <param name="cancellationToken">Cancels integration, prediction and copying.</param>
    /// <remarks>
    /// Each model resamples its original joint draws using the final unsmoothed weights before prediction.
    /// A zero prior mass excludes a model's draws but keeps its diagnostics. A failed check for any positive
    /// mass withholds the whole mixture, even when its posterior probability would round to zero.
    /// Repeated draws cannot recover missed support. Check the evidence errors and sensitivity to the priors.
    /// </remarks>
    /// <exception cref="ArgumentException">Names repeat, all masses are zero, or histories or targets disagree.</exception>
    public static ModelAverage Predict(IEnumerable<ModelCandidate> models, int draws, ulong seed, bool simulate = false,
        double minimumEffectiveSampleSize = 100, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(models);
        var candidates = models.ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (candidates.Any(m => m is null || !names.Add(m.Name)) || !candidates.Any(m => m.PriorMass > 0))
        {
            throw new ArgumentException("Supply unique model names and at least one positive prior mass.", nameof(models));
        }

        Array.Sort(candidates, (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
        var first = candidates[0];
        foreach (var candidate in candidates.AsSpan(1))
        {
            first.CheckTargets(candidate);
        }

        var evidence = new Dictionary<string, ModelEvidence>(StringComparer.Ordinal);
        var posteriors = new UpdatedPosterior[candidates.Length];
        ScoringTarget[]? references = null;
        for (var i = 0; i < candidates.Length; i++)
        {
            var candidate = candidates[i];
            var (estimate, prior, weights) = candidate.Model.IntegrateEvidence(draws, candidate.Seed,
                candidate.Transformation, minimumEffectiveSampleSize, cancellationToken);
            if (i > 0)
            {
                evidence[first.Name].CheckCompatible(estimate, references);
            }
            else if (candidates.Length > 2)
            {
                references = estimate.Batches.Select(batch => batch.Target).ToArray();
            }

            evidence.Add(candidate.Name, estimate);
            posteriors[i] = new UpdatedPosterior(prior, weights);
        }

        if (candidates.Any(m => m.PriorMass > 0 && !evidence[m.Name].Passed))
        {
            return new ModelAverage(first.Targets, evidence, null, null);
        }

        var probabilities = Normalize(candidates, evidence);
        var sources = new List<Predictions>();
        var mixture = new List<(string Name, double Weight)>();
        for (var i = 0; i < candidates.Length; i++)
        {
            var candidate = candidates[i];
            var probability = probabilities[candidate.Name];
            if (probability == 0)
            {
                continue;
            }

            var selected = posteriors[i].Resample(candidate.Seed, cancellationToken);
            var source = simulate ? candidate.Model.Simulate(selected, candidate.Seed, cancellationToken)
                : candidate.Model.PredictExpectedResponse(selected, cancellationToken);
            foreach (var target in first.Targets)
            {
                var output = source.FindVariable(target.Name) ?? throw new ArgumentException(
                    $"Model '{candidate.Name}' has no prediction for '{target.Name}'.", nameof(models));
                ObservationTarget.CheckCount(target, output.Length / (output.Dimension?.RowLength ?? 1));
            }

            sources.Add(source);
            mixture.Add((candidate.Name, probability));
        }

        var templates = first.Targets.Select(target => sources[0][target.Name]).ToArray();
        var paths = MixedPredictions.Mix(sources.ToArray(), templates, mixture.ToArray(), seed, cancellationToken);
        return new ModelAverage(first.Targets, evidence, probabilities, paths);
    }

    private static Dictionary<string, double> Normalize(ModelCandidate[] models, Dictionary<string, ModelEvidence> evidence)
    {
        // Center evidence before adding log masses so a large common log density cannot erase the prior odds.
        var peak = models.Where(m => m.PriorMass > 0).Max(m => evidence[m.Name].LogEvidence);
        var logs = Array.ConvertAll(models, m => m.PriorMass == 0 ? double.NegativeInfinity
            : evidence[m.Name].LogEvidence - peak + Math.Log(m.PriorMass));
        var maximum = logs.Max();
        var weights = Array.ConvertAll(logs, log => Math.Exp(log - maximum));
        var total = weights.Sum();
        var probabilities = new Dictionary<string, double>(StringComparer.Ordinal);
        for (var i = 0; i < models.Length; i++)
        {
            probabilities.Add(models[i].Name, weights[i] / total);
        }

        return probabilities;
    }
}
