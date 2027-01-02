// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

// Retain just enough information for pairing, without rooting the full posterior or likelihood tensor.
// The data are null after a reload, because a file does not hold them.
internal sealed record ScoringTarget(string Name, LikelihoodKind Kind, double[]? Data, int[]? Trials, int[]? Groups,
    int[]? UpperCounts = null, int Columns = 1, ObservationTarget? Identity = null)
{
    // Only native scores from the same fitted density can authorize automatic deletion.
    internal object? DensityId { get; init; }
    internal object? FitId { get; init; }
    internal ulong FitSeed { get; init; }

    // Null if only the caller says which study the rows are from.
    internal ScoredStudy? Study { get; init; }

    /// <summary>Gets the labels for answer positions or columns of counts, or null if the response has no labels.</summary>
    internal string[]? Answers { get; init; }

    /// <summary>Gets the original reports if any continuous measurement was censored.</summary>
    internal ValueRange[]? Ranges { get; init; }

    /// <summary>Gets the entry limits for a truncated sample, before intersection with the distribution's support.</summary>
    internal Interval[]? Selection { get; init; }

    // Marks each observation or group without trials in a file, which does not hold the trials themselves.
    internal bool[]? SavedWithoutTrials { get; init; }

    /// <summary>Marks each unit whose rows have no trials at all, or gives null if there are none.</summary>
    internal bool[]? FindUnitsWithoutTrials(int units)
    {
        var rows = Trials is null ? SavedWithoutTrials : Array.ConvertAll(Trials, x => x == 0);
        if (rows is null || !rows.Contains(true))
        {
            return null;
        }

        var result = new bool[units];
        Array.Fill(result, true);
        for (var i = 0; i < rows.Length; i++)
        {
            result[Groups?[i] ?? i] &= rows[i];
        }

        return result.Contains(true) ? result : null;
    }

    /// <summary>Describes a response of a model, so that every score of it holds the same information.</summary>
    internal static ScoringTarget For(ObservedFactor observed, int[]? groups = null) =>
        new(observed.Name, observed.Kind, observed.Data, observed.Trials, groups, observed.UpperCounts,
            observed.Terms.Multivariate?.Columns ?? 1, observed.Target)
        {
            Answers = observed.Answers,
            Ranges = observed.Ranges,
            Selection = observed.Selection,
        };

    internal string? Mismatch(ScoringTarget other)
    {
        if (ScoredStudy.FindMismatch(Study, other.Study) is { } difference)
        {
            return difference;
        }

        if (Name != other.Name)
        {
            return "The response names differ.";
        }

        if (!Selection.AsSpan().SequenceEqual(other.Selection))
        {
            return "The truncation limits differ.";
        }

        if (!Ranges.AsSpan().SequenceEqual(other.Ranges))
        {
            return "The observed value ranges differ.";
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

        if (AnswerLabels.Mismatch(Answers, other.Answers) is { } labels)
        {
            return labels;
        }

        if (!Trials.AsSpan().SequenceEqual(other.Trials))
        {
            return "The trial counts differ.";
        }

        if ((Identity is null) != (other.Identity is null))
        {
            return "Both scores must supply observation keys, or neither may supply them.";
        }

        if (Identity is not null && other.Identity is not null)
        {
            if (Identity.Mismatch(other.Identity) is { } mismatch)
            {
                return mismatch;
            }

            // Singleton groups and individual rows have the same held-out membership.
            for (var i = 0; i < Identity.RowKeys.Count; i++)
            {
                if ((Groups?[i] ?? i) != (other.Groups?[i] ?? i))
                {
                    return "The held-out rows differ.";
                }
            }

            return null;
        }

        return Groups.AsSpan().SequenceEqual(other.Groups) ? null : "The grouping of observations differs.";
    }
}

/// <summary>Paired differences in expected log predictive density across the same sampling units.</summary>
/// <remarks>
/// Subtract the reference score from the candidate score for each unit, then sum
/// the differences. A positive total favors the candidate. Pairing matters because
/// a difficult observation can give both models a low score. For two or more
/// independent units, the estimated standard error of the total is the sample standard
/// deviation of the paired differences times the square root of the number of units.
/// A unit whose rows have no trials at all predicts nothing, so the standard error leaves it out.
/// </remarks>
public sealed class ModelComparison : IContentSource
{
    private readonly IReadOnlyList<PairedScore>? _pairs;
    private readonly int _unitCount;

    private ModelComparison(double[] differences, PredictiveScore reference, PredictiveScore candidate)
    {
        // Keep the count and not the score, which holds the data of every row.
        _unitCount = reference.UnitCount;
        PointwiseDifferences = Array.AsReadOnly(differences);
        ElpdDifference = PredictiveScore.Total(differences);
        StandardError = PredictiveScore.Error(reference.KeepUnitsWithTrials(differences));
        HasWarnings = reference.WarningCount != 0 || candidate.WarningCount != 0;
        HasExactRefits = reference.ExactRefitCount != 0 || candidate.ExactRefitCount != 0;
        Criterion = reference.Criterion;
        Target = reference.Target.Identity;
        if (Target is not null)
        {
            _pairs = PairedScore.Create(Target, reference, candidate, differences);
        }
    }

    /// <summary>Gets candidate minus reference ELPD. Positive values favor the candidate.</summary>
    /// <remarks>
    /// For example, a reference score of −25 and a candidate score of −22 give a difference of 3.
    /// Use <see cref="StandardError"/> to judge the size of that difference relative to its uncertainty.
    /// </remarks>
    public double ElpdDifference { get; }
    /// <summary>Gets the standard error of the paired difference, or NaN for fewer than two units with trials.</summary>
    /// <remarks>It is based on the <see cref="PredictiveScore.UnitCount"/> of the scores, which is the same for both.</remarks>
    public double StandardError { get; }
    /// <summary>Gets candidate minus reference contributions in unit order, including units without trials.</summary>
    public IReadOnlyList<double> PointwiseDifferences { get; }
    /// <summary>Whether either score has a diagnostic warning.</summary>
    public bool HasWarnings { get; }
    /// <summary>Whether either score includes units scored by exact refits.</summary>
    public bool HasExactRefits { get; }

    /// <summary>Gets the criterion. A WAIC warning concerns variance, while a PSIS-LOO warning concerns Pareto k.</summary>
    public PredictiveCriterion Criterion { get; }
    /// <summary>Gets the shared prediction target, or null for a comparison without row keys.</summary>
    public ObservationTarget? Target { get; }

    /// <summary>Describes the paired difference in ELPD and how to read its sign.</summary>
    /// <param name="options">The culture for numbers.</param>
    /// <returns>The comparison and a warning if either score has one.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var table = new TableBlock(
            [new("Criterion"), new("Difference", CellAlignment.End), new("Paired SE", CellAlignment.End)],
            [[Criterion == PredictiveCriterion.Waic ? "WAIC" : "PSIS-LOO",
                ContentNumbers.Score(ElpdDifference, options), ContentNumbers.Score(StandardError, options)]])
        {
            Title = "ELPD difference (candidate minus reference). A positive difference favors the candidate.",
            Notes = PredictiveScore.DescribeUnits(_unitCount, PointwiseDifferences.Count, "paired standard error", options),
        };
        return HasWarnings
            ? RichContent.Create(table, new CalloutBlock(CalloutKind.Warning,
                "At least one score has unreliable estimates. Inspect the flagged units before interpreting the difference."))
            : RichContent.Create(table);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Returns paired contributions in first-appearance order with both local unit keys.</summary>
    /// <exception cref="InvalidOperationException">The scores lack observation keys.</exception>
    public IReadOnlyList<PairedScore> ByUnit() => _pairs
        ?? throw new InvalidOperationException("Declare observation keys on both likelihoods before scoring.");

    /// <summary>Joins a predictor to the paired contributions by ordinal observation key.</summary>
    /// <param name="predictor">Exactly one entry per observation, in any order.</param>
    /// <param name="summarize">Required for units with multiple rows. Receives their values in observation order.</param>
    /// <returns>One pair and predictor value per held-out unit, in score order.</returns>
    public IReadOnlyList<(PairedScore Pair, T Predictor)> ByUnit<T>(IReadOnlyDictionary<string, T> predictor,
        Func<IReadOnlyList<T>, T>? summarize = null)
    {
        ArgumentNullException.ThrowIfNull(predictor);
        var pairs = ByUnit();
        // Do not inherit a caller's case-insensitive comparer. Check the entire join before calling user code.
        var snapshot = new Dictionary<string, T>(predictor, StringComparer.Ordinal);
        if (snapshot.Count != Target!.RowKeys.Count || !Target.RowKeys.All(snapshot.ContainsKey))
        {
            throw new ArgumentException("Supply exactly the observation keys used for scoring.", nameof(predictor));
        }

        var result = new (PairedScore, T)[pairs.Count];
        for (var i = 0; i < pairs.Count; i++)
        {
            var keys = pairs[i].RowKeys;
            var value = snapshot[keys[0]];
            if (keys.Count > 1)
            {
                if (summarize is null)
                {
                    throw new ArgumentException("Supply a predictor summary for units with several rows.", nameof(summarize));
                }

                value = summarize(keys.Select(key => snapshot[key]).ToArray());
            }

            result[i] = (pairs[i], value);
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Compares like criteria on the same named response, observed values or ranges, trial counts and grouping.</summary>
    /// <remarks>
    /// The distributions can differ, such as binomial and beta-binomial models of the same counts. Both models must
    /// use the same kind of term at each row, with identical limits for censored values.
    /// With observation keys, both scores must have the same ordered keys, scale, conditioning rule and horizon.
    /// Otherwise the caller must ensure that rows identify the same units, including where observed values tie.
    /// Group labels can differ when they assign the same rows to each unit.
    /// <para>
    /// A score from <see cref="BayesianLogitResult.LogLikelihood"/> also has the study that its plan was bound to. Compare it only
    /// with another such score. Both must have the same study and version, and the same columns of row keys, successes and trials.
    /// Both sets of draws must have passed the check in their plan. A study score with values supplied by
    /// <see cref="PredictiveScore.WithExactRefits"/> is refused because their rows cannot be verified.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The scores differ in something that must be the same, or one of them is not reliable
    /// enough to compare. The message says which.</exception>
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

        return new ModelComparison(differences, reference, candidate);
    }
}
