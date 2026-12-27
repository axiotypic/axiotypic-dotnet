// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

// Retain just enough information for pairing, without rooting the full posterior or likelihood tensor.
// The data are null after a reload, because a file does not hold them.
internal sealed record ScoringTarget(string Name, LikelihoodKind Kind, double[]? Data, int[]? Trials, int[]? Groups,
    int[]? UpperCounts = null, int Columns = 1)
{
    internal string? Mismatch(ScoringTarget other)
    {
        if (Name != other.Name)
        {
            return "The response names differ.";
        }

        // The distributions can differ. A probability and a density have different units, so their ratio means nothing.
        if (Kind != other.Kind)
        {
            return "One model gives probabilities and the other gives densities.";
        }

        if (!UpperCounts.AsSpan().SequenceEqual(other.UpperCounts))
        {
            return "The observed count ranges differ.";
        }

        if (Columns != other.Columns || !Data.AsSpan().SequenceEqual(other.Data))
        {
            return "The observed values or their order differ.";
        }

        if (!Trials.AsSpan().SequenceEqual(other.Trials))
        {
            return "The trial counts differ.";
        }

        return Groups.AsSpan().SequenceEqual(other.Groups) ? null : "The grouping of observations differs.";
    }
}

/// <summary>Paired differences in expected log predictive density across the same sampling units.</summary>
public sealed class ModelComparison
{
    private ModelComparison(double[] differences, bool hasWarnings, bool hasExactRefits)
    {
        PointwiseDifferences = Array.AsReadOnly(differences);
        ElpdDifference = PredictiveScore.Total(differences);
        StandardError = PredictiveScore.Error(differences);
        HasWarnings = hasWarnings;
        HasExactRefits = hasExactRefits;
    }

    /// <summary>Gets candidate minus reference ELPD. Positive values favor the candidate.</summary>
    public double ElpdDifference { get; }
    /// <summary>Gets the standard error of the paired difference, or NaN for one unit.</summary>
    public double StandardError { get; }
    /// <summary>Gets candidate minus reference contributions in unit order.</summary>
    public IReadOnlyList<double> PointwiseDifferences { get; }
    /// <summary>Whether either score has a diagnostic warning.</summary>
    public bool HasWarnings { get; }
    /// <summary>Whether either score includes units scored by exact refits.</summary>
    public bool HasExactRefits { get; }

    /// <summary>Compares like criteria on the same named response, observed values or ranges, trial counts and grouping.</summary>
    /// <remarks>
    /// The distributions can differ, such as binomial and beta-binomial models of the same counts. Both models must
    /// give probabilities or both must give densities.
    /// Ensure rows identify the same units in both fits, including where observed values tie.
    /// Group labels can differ when they assign the same rows to each unit.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A score comes from a file. The file does not hold the observed values, so they cannot be compared.
    /// </exception>
    public static ModelComparison Compare(PredictiveScore reference, PredictiveScore candidate)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(candidate);
        if (reference.Criterion != candidate.Criterion)
        {
            throw new ArgumentException("Use the same predictive criterion for both models.", nameof(candidate));
        }

        if (reference.Target.Data is null || candidate.Target.Data is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. A score comes from a file, which does not hold the " +
                "observed values, so the comparison cannot check that both models have the same ones.");
        }

        if (reference.Target.Mismatch(candidate.Target) is { } message)
        {
            throw new ArgumentException(message, nameof(candidate));
        }

        var differences = new double[reference.Pointwise.Count];
        for (var i = 0; i < differences.Length; i++)
        {
            differences[i] = candidate.Pointwise[i].Elpd - reference.Pointwise[i].Elpd;
        }

        return new ModelComparison(differences, reference.WarningCount != 0 || candidate.WarningCount != 0,
            reference.ExactRefitCount != 0 || candidate.ExactRefitCount != 0);
    }
}
