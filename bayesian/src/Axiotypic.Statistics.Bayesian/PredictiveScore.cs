// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A predictive score with contributions and diagnostics in held-out unit order.</summary>
/// <remarks>
/// The expected log predictive density (ELPD) measures how much probability or density the model assigns
/// to held-out observations. A unit can be a row or a whole group of rows. For two models scored on the
/// same units, use <see cref="ModelComparison.Compare"/> to estimate the difference and its uncertainty.
/// </remarks>
public sealed partial class PredictiveScore : IContentSource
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
        WithoutTrials = target.FindUnitsWithoutTrials(scores.Length);
        UnitCount = scores.Length - (WithoutTrials?.Count(x => x) ?? 0);
        StandardError = Error(KeepUnitsWithTrials(values));
        EffectiveParameters = Total(Array.ConvertAll(scores, x => x.EffectiveParameters));
        WarningCount = scores.Count(x => x.HasWarning);
        ExactRefitCount = scores.Count(x => x.IsExactRefit);
    }

    internal ScoringTarget Target { get; }

    // Marks each unit whose rows have no trials at all. Null if there are none.
    private bool[]? WithoutTrials { get; }

    /// <summary>Gets the estimation method.</summary>
    public PredictiveCriterion Criterion { get; }
    /// <summary>Gets the sum of expected log predictive densities. Larger values favor the model.</summary>
    public double Elpd { get; }
    /// <summary>Gets the estimated standard error of total ELPD, or NaN if <see cref="UnitCount"/> is less than two.</summary>
    /// <remarks>
    /// This error reflects variation in contributions across units, treating units as independent. It measures a
    /// different source of uncertainty from the Monte Carlo error due to a finite number of draws. It leaves out each
    /// unit whose rows have no trials at all.
    /// </remarks>
    public double StandardError { get; }
    /// <summary>Gets the estimated complexity penalty, which can be fractional.</summary>
    /// <remarks>
    /// This is the total log predictive density from using the data for both fitting and prediction minus
    /// <see cref="Elpd"/>. It measures how much better the fit looks when it has already seen the observations.
    /// </remarks>
    public double EffectiveParameters { get; }
    /// <summary>Gets LOOIC or WAIC, equal to −2 times <see cref="Elpd"/>. Smaller values favor the model.</summary>
    public double InformationCriterion => -2 * Elpd;
    /// <summary>Gets the number of units with unreliable or potentially unstable estimates.</summary>
    /// <remarks>It never includes a unit without trials, so it is at most <see cref="UnitCount"/>.</remarks>
    public int WarningCount { get; }
    /// <summary>Gets the number of units scored by exact refits instead of importance sampling.</summary>
    public int ExactRefitCount { get; }
    /// <summary>Gets the number of units that have something to predict, which the standard error is based on.</summary>
    /// <remarks>
    /// A unit whose rows have no trials at all has only one possible outcome, so its score of 0 says nothing about the
    /// model. It stays in <see cref="Pointwise"/>, which can therefore have more entries. A group with trials in at least
    /// one row counts.
    /// </remarks>
    public int UnitCount { get; }
    /// <summary>Gets scores and diagnostics for individual observations or groups, including units without trials.</summary>
    public IReadOnlyList<PointwiseScore> Pointwise { get; }

    /// <summary>Describes the score, its uncertainty and the units with unreliable estimates.</summary>
    /// <param name="options">The culture for numbers and the maximum number of warned units to list.</param>
    /// <returns>The totals, followed by a warning and a table of affected units if any.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var waic = Criterion == PredictiveCriterion.Waic;
        var summary = new TableBlock(
            [new("Criterion"), new("ELPD", CellAlignment.End), new("SE", CellAlignment.End),
                new("Effective parameters", CellAlignment.End), new("Units", CellAlignment.End),
                new("Exact refits", CellAlignment.End), new("Warnings", CellAlignment.End)],
            [[waic ? "WAIC" : "PSIS-LOO", ContentNumbers.Score(Elpd, options), ContentNumbers.Score(StandardError, options),
                ContentNumbers.Score(EffectiveParameters, options), options.Text($"{UnitCount:D}"),
                options.Text($"{ExactRefitCount:D}"), options.Text($"{WarningCount:D}")]])
        {
            Title = options.Text($"Expected log predictive density for {Target.Name}"),
            Notes = DescribeUnits(UnitCount, Pointwise.Count, "standard error", options),
        };
        if (WarningCount == 0)
        {
            return RichContent.Create(summary);
        }

        var warning = options.Text($"Unreliable estimates for {WarningCount} of {UnitCount} units. ") +
            (waic ? "The log likelihood varies too much between draws." : "Pareto k reached the limit or could not be estimated.");
        var shown = Math.Min(WarningCount, options.MaxRows ?? int.MaxValue);
        var units = Pointwise.Where(unit => unit.HasWarning).Take(shown);
        var table = new TableBlock(TableBlock.Create(options, units,
            new("Unit", unit => unit.Unit),
            new("ELPD", unit => ContentNumbers.Score(unit.Elpd, options)) { Alignment = CellAlignment.End }))
        {
            OmittedRows = shown < WarningCount ? new(shown, WarningCount - shown) : null,
        };
        return RichContent.Create(summary, new CalloutBlock(CalloutKind.Warning, warning), table);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Returns a LOO score with selected estimates replaced by held-out log predictive densities.</summary>
    /// <param name="elpdByUnit">One finite log predictive density per refitted row number or group key.</param>
    /// <returns>A score with updated totals, standard error and diagnostics. The original score is unchanged.</returns>
    /// <remarks>
    /// Fit without the entire unit and take the log of its mean likelihood under that fit. RefitFlagged does this for warnings.
    /// The result keeps the full-data log mean likelihood for the effective parameter count. Replaced units have
    /// <see cref="PointwiseScore.IsExactRefit"/> set, no Pareto k and no importance sampling warning.
    /// Nothing shows which rows your values are for. The comparison of models therefore refuses the result if the original score
    /// is from <see cref="BayesianLogitResult.LogLikelihood"/>. It accepts a score from <see cref="RefitFlagged"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is a WAIC score.</exception>
    /// <exception cref="ArgumentException">A unit is unknown or a score is invalid.</exception>
    /// <exception cref="OverflowException">A total or effective parameter count overflows.</exception>
    public PredictiveScore WithExactRefits(IReadOnlyDictionary<int, double> elpdByUnit) =>
        Replace(elpdByUnit, Target.Study is { } study ? Target with { Study = study with { HasSuppliedValues = true } } : Target);

    /// <summary>Replaces estimates with those of refits that this library checked, and that had the held-out rows from this score.</summary>
    internal PredictiveScore WithCheckedRefits(IReadOnlyDictionary<int, double> elpdByUnit) => Replace(elpdByUnit, Target);

    private PredictiveScore Replace(IReadOnlyDictionary<int, double> elpdByUnit, ScoringTarget target)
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

        return new PredictiveScore(target, Criterion, scores, _logMeanLikelihood);
    }

    /// <summary>Leaves out the units whose rows have no trials at all, which predict nothing.</summary>
    /// <param name="values">One value for each unit in <see cref="Pointwise"/>.</param>
    internal double[] KeepUnitsWithTrials(double[] values) =>
        WithoutTrials is { } without ? [.. values.Where((_, i) => !without[i])] : values;

    /// <summary>Says why there is no standard error, if there is none, and how many units it leaves out.</summary>
    /// <param name="units">The number of units with trials.</param>
    /// <param name="all">The number of units, including those without trials.</param>
    /// <param name="error">What to call the standard error.</param>
    /// <param name="options">The culture for the numbers.</param>
    internal static ImmutableArray<RichText> DescribeUnits(int units, int all, string error, ContentOptions options) => units switch
    {
        0 => [options.Text($"No unit has trials, so there is no {error}.")],
        1 => [options.Text($"A single unit gives no {error}."), .. DescribeOmittedUnits(all - units, options)],
        _ => DescribeOmittedUnits(all - units, options),
    };

    /// <summary>Says how many units have no trials, or gives nothing if all of them have some.</summary>
    internal static ImmutableArray<RichText> DescribeOmittedUnits(int omitted, ContentOptions options) => omitted switch
    {
        0 => [],
        1 => ["This leaves out 1 unit that has no trials."],
        _ => [options.Text($"This leaves out {omitted} units that have no trials.")],
    };

    internal static double Error(ReadOnlySpan<double> values) => values.Length < 2 ? double.NaN
        : Math.Sqrt(values.Length) * Stats.StandardDeviation<double>(values);

    internal static double Total(ReadOnlySpan<double> values)
    {
        // Model differences often have canceling terms. Accumulate their rounding errors too.
        var result = Stats.SumChecked<double, double>(values, SummationCompensation.KahanBabushkaNeumaier);
        return double.IsFinite(result) ? result : throw new OverflowException("The predictive score overflowed.");
    }
}
