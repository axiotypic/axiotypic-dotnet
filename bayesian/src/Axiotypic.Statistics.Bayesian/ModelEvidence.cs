// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An estimate of the joint marginal likelihood under a proper prior.</summary>
/// <remarks>
/// The evidence averages the likelihood of all the observations over the prior, before fitting. The prior
/// must assign total probability one. Its spread matters because even regions with little support from
/// the observations contribute to the average.
/// <para>
/// <see cref="LogEvidence"/> takes the logarithm after averaging. A difference of ln(2) means the estimated
/// evidence is twice as large for the model with the higher value. Check <see cref="Passed"/> for both models
/// before interpreting this ratio.
/// </para>
/// </remarks>
public sealed class ModelEvidence
{
    internal ModelEvidence(string transformation, EvidenceBatch[] batches, double logEvidence)
    {
        Transformation = transformation;
        Batches = Array.AsReadOnly(batches);
        LogEvidence = logEvidence;
    }

    /// <summary>Gets the declared response transformation.</summary>
    public string Transformation { get; }
    /// <summary>Gets the conditional contributions in observation declaration order.</summary>
    public IReadOnlyList<EvidenceBatch> Batches { get; }
    /// <summary>Gets the natural logarithm of the estimated joint marginal likelihood.</summary>
    public double LogEvidence { get; }
    /// <summary>Gets the estimated Monte Carlo standard error of the full log evidence.</summary>
    public double LogEvidenceStandardError => Batches[^1].LogEvidenceStandardError;
    /// <summary>Gets whether every batch passed its weight checks. A pass cannot detect a region missed by all draws.</summary>
    public bool Passed => Batches.All(batch => batch.Passed);

    /// <summary>Returns this model's posterior probability among two models, or null if either failed a weight check.</summary>
    /// <param name="other">Evidence for the same ordered batches in the same units.</param>
    /// <param name="priorProbability">This model's prior probability. The remainder belongs to the other model.</param>
    /// <exception cref="ArgumentException">The data, measures, transformations or conditioning histories differ.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The prior probability is outside [0, 1] or not finite.</exception>
    public double? ProbabilityAgainst(ModelEvidence other, double priorProbability)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!(priorProbability >= 0 && priorProbability <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(priorProbability));
        }

        CheckCompatible(other);
        if (!Passed || !other.Passed)
        {
            return null;
        }

        if (priorProbability is 0 or 1)
        {
            return priorProbability;
        }

        var logOdds = Math.Log(priorProbability) - VectorFunctions.LogOnePlus(-priorProbability);
        return VariableDraws.Logistic(LogEvidence - other.LogEvidence + logOdds);
    }

    internal void CheckCompatible(ModelEvidence other, ScoringTarget[]? references = null)
    {
        if (Transformation != other.Transformation || Batches.Count != other.Batches.Count)
        {
            throw new ArgumentException("The transformations or batch counts differ.", nameof(other));
        }

        for (var i = 0; i < Batches.Count; i++)
        {
            var reference = references?[i] ?? Batches[i].Target;
            var candidate = other.Batches[i].Target;
            if (reference.Mismatch(candidate) is { } mismatch)
            {
                throw new ArgumentException(mismatch, nameof(other));
            }

            // In a mixture, the first model to supply answer labels can differ from batch to batch.
            if (references is not null && reference.Answers is null && candidate.Answers is not null)
            {
                references[i] = candidate;
            }
        }
    }
}
