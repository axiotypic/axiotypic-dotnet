// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Predictive accuracy on the natural log scale.</summary>
public enum PredictiveCriterion
{
    /// <summary>Pareto-smoothed importance sampling leave-one-out cross-validation.</summary>
    PsisLoo,
    /// <summary>Widely applicable information criterion using the log likelihood variance penalty.</summary>
    Waic,
}

/// <summary>One held-out unit's expected log predictive density and effective parameter count.</summary>
public readonly record struct PointwiseScore(int Unit, double Elpd, double EffectiveParameters,
    double? ParetoK, bool HasWarning)
{
    /// <summary>Whether the caller supplied the held-out log predictive density from a refit.</summary>
    public bool IsExactRefit { get; internal init; }
}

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

/// <summary>A predictive score with contributions and diagnostics in held-out unit order.</summary>
public sealed class PredictiveScore
{
    // Recovering the full-data log mean from ELPD plus its penalty can lose all its digits after a refit.
    private readonly double[]? _logMeanLikelihood;

    internal PredictiveScore(ScoringTarget target, PredictiveCriterion criterion, PointwiseScore[] scores,
        double[]? logMeanLikelihood)
    {
        _logMeanLikelihood = logMeanLikelihood;
        Target = target;
        Criterion = criterion;
        Pointwise = Array.AsReadOnly(scores);
        var values = Array.ConvertAll(scores, x => x.Elpd);
        Elpd = Total(values);
        StandardError = Error(values);
        EffectiveParameters = Total(Array.ConvertAll(scores, x => x.EffectiveParameters));
        WarningCount = scores.Count(x => x.HasWarning);
        ExactRefitCount = scores.Count(x => x.IsExactRefit);
    }

    internal ScoringTarget Target { get; }
    /// <summary>Gets the estimation method.</summary>
    public PredictiveCriterion Criterion { get; }
    /// <summary>Gets the sum of expected log predictive densities. Larger values favor the model.</summary>
    public double Elpd { get; }
    /// <summary>Gets the estimated standard error of total ELPD, or NaN for a single unit.</summary>
    public double StandardError { get; }
    /// <summary>Gets the effective number of parameters.</summary>
    public double EffectiveParameters { get; }
    /// <summary>Gets LOOIC or WAIC on the deviance scale. Smaller values favor the model.</summary>
    public double InformationCriterion => -2 * Elpd;
    /// <summary>Gets the number of units with unreliable or potentially unstable estimates.</summary>
    public int WarningCount { get; }
    /// <summary>Gets the number of units scored by exact refits instead of importance sampling.</summary>
    public int ExactRefitCount { get; }
    /// <summary>Gets scores and diagnostics for individual observations or groups.</summary>
    public IReadOnlyList<PointwiseScore> Pointwise { get; }

    /// <summary>Returns a LOO score with selected estimates replaced by held-out log predictive densities.</summary>
    /// <param name="elpdByUnit">One finite log predictive density per refitted row number or group key.</param>
    /// <returns>A score with updated totals, standard error and diagnostics. The original score is unchanged.</returns>
    /// <remarks>
    /// Fit without the entire unit and take the log of its mean likelihood under that fit. The caller runs the refits.
    /// The result keeps the full-data log mean likelihood for the effective parameter count. Replaced units have
    /// <see cref="PointwiseScore.IsExactRefit"/> set, no Pareto k and no importance sampling warning.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is a WAIC score.</exception>
    /// <exception cref="ArgumentException">A unit is unknown or a score is invalid.</exception>
    /// <exception cref="OverflowException">A total or effective parameter count overflows.</exception>
    public PredictiveScore WithExactRefits(IReadOnlyDictionary<int, double> elpdByUnit)
    {
        ArgumentNullException.ThrowIfNull(elpdByUnit);
        if (_logMeanLikelihood is null)
        {
            throw new InvalidOperationException("Only LOO scores can use held-out refits.");
        }

        if (elpdByUnit.Count == 0)
        {
            return this;
        }

        var remaining = new Dictionary<int, double>(elpdByUnit, SeededEqualityComparer<int>.Instance);
        var scores = Pointwise.ToArray();
        for (var i = 0; i < scores.Length; i++)
        {
            var unit = scores[i].Unit;
            if (remaining.Remove(unit, out var elpd))
            {
                if (!double.IsFinite(elpd) || (Target.Kind == LikelihoodKind.Probability && elpd > 0))
                {
                    throw new ArgumentException($"Invalid held-out log score for unit {unit}.", nameof(elpdByUnit));
                }

                scores[i] = new PointwiseScore(unit, elpd, _logMeanLikelihood[i] - elpd, null, false)
                {
                    IsExactRefit = true,
                };
            }
        }

        if (remaining.Count != 0)
        {
            throw new ArgumentException($"Unknown held-out unit {remaining.Keys.First()}.", nameof(elpdByUnit));
        }

        return new PredictiveScore(Target, Criterion, scores, _logMeanLikelihood);
    }

    internal static double Error(ReadOnlySpan<double> values) => values.Length < 2 ? double.NaN
        : Math.Sqrt(values.Length) * SpanPrimitives.StandardDeviation<double>(values);

    internal static double Total(ReadOnlySpan<double> values)
    {
        // Model differences often have canceling terms. Accumulate their rounding errors too.
        var result = SpanPrimitives.SumChecked<double, double>(values, SummationCompensation.KahanBabushkaNeumaier);
        return double.IsFinite(result) ? result : throw new OverflowException("The predictive score overflowed.");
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

public sealed partial class PointwiseLogLikelihood
{
    /// <summary>Estimates leave-one-unit-out predictive accuracy with Pareto-smoothed importance sampling.</summary>
    /// <remarks>
    /// See Vehtari et al. (2024), https://jmlr.org/papers/v25/19-556.html.
    /// Check each Pareto k. An unfit tail has positive infinity and returns an unsmoothed estimate.
    /// Constant likelihoods need no smoothing and have negative infinity.
    /// </remarks>
    public PredictiveScore Loo(CancellationToken cancellationToken = default)
        => Score(PredictiveCriterion.PsisLoo, cancellationToken);

    /// <summary>Estimates WAIC with a sample variance penalty and flags unit penalties above 0.4.</summary>
    /// <remarks>See Vehtari, Gelman and Gabry (2017), https://doi.org/10.1007/s11222-016-9696-4.</remarks>
    public PredictiveScore Waic(CancellationToken cancellationToken = default)
        => Score(PredictiveCriterion.Waic, cancellationToken);

    private PredictiveScore Score(PredictiveCriterion criterion, CancellationToken cancellationToken)
    {
        var size = ScoringSize(cancellationToken);
        var threshold = ParetoLeaveOneOut.Threshold(size);
        var scores = new PointwiseScore[Units.Count];
        var logMeans = criterion == PredictiveCriterion.PsisLoo ? new double[Units.Count] : null;
        var column = new double[size];
        var likelihood = new double[size];
        for (var i = 0; i < Units.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var largest = PrepareColumn(i, column, likelihood);
            var lppd = largest + Math.Log(TensorPrimitives.Sum(likelihood) / size);
            if (logMeans is null)
            {
                var penalty = SpanPrimitives.Variance<double>(column);
                scores[i] = new(Units[i], lppd - penalty, penalty, null, penalty > 0.4);
            }
            else
            {
                logMeans[i] = lppd;
                var (elpd, k) = ParetoLeaveOneOut.Estimate(column, RelativeEfficiency(likelihood));
                scores[i] = new(Units[i], elpd, lppd - elpd, k, k >= threshold);
            }
        }

        return new PredictiveScore(_target, criterion, scores, logMeans);
    }

    private int ScoringSize(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var size = Source.Chains * Source.Draws;
        return size >= 2 ? size : throw new InvalidOperationException("Predictive scoring requires at least two draws.");
    }

    private double PrepareColumn(int unit, Span<double> column, Span<double> likelihood)
    {
        for (var d = 0; d < column.Length; d++)
        {
            column[d] = _values[d * Units.Count + unit];
        }

        // Scale by the largest likelihood so that no exponential overflows.
        var largest = TensorPrimitives.Max(column);
        TensorPrimitives.Subtract(column, largest, likelihood);
        ExponentialKernels.Exp(likelihood, likelihood);
        return largest;
    }

    // Relative efficiency is that of the likelihood, before sorting the column.
    private double RelativeEfficiency(double[] likelihood)
    {
        var ess = ChainDiagnostics.EffectiveSampleSize(
            new ReadOnlyTensorSpan<double>(likelihood, [Source.Chains, Source.Draws]));
        return double.IsFinite(ess) && ess > 0 ? ess / likelihood.Length : 1;
    }
}
