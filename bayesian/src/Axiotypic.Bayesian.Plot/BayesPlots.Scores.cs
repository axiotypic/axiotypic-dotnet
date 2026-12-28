// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot;

namespace Axiotypic.Bayesian.Plot;

public static partial class BayesPlots
{
    /// <summary>Plots candidate minus reference ELPD against a numeric predictor, one point per held-out unit.</summary>
    /// <param name="rows">The public table returned by ModelComparison.ByUnit with a keyed numeric predictor.</param>
    /// <param name="predictor">Horizontal axis label, including the predictor's units.</param>
    /// <param name="unit">Singular name of the held-out unit, for example batch or participant.</param>
    /// <param name="reference">Name of the model subtracted from the candidate.</param>
    /// <param name="candidate">Name of the model favored by a positive difference.</param>
    /// <param name="summary">Label for the predictor summary used by ByUnit. Required for multirow units.</param>
    /// <remarks>
    /// Equal coordinates overlap. The table retains the keys and both diagnostics. A failed refit leaves a warning
    /// on the original score. The table cannot distinguish that warning from one without an attempted refit.
    /// </remarks>
    /// <exception cref="ArgumentException">The table is empty, a row or label is missing, or a coordinate is not finite.</exception>
    public static Figure ScoreDifferences(IReadOnlyList<(PairedScore Pair, double Predictor)> rows,
        string predictor, string unit, string reference, string candidate, string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var left = double.PositiveInfinity;
        var right = double.NegativeInfinity;
        foreach (var (_, value) in rows)
        {
            if (!double.IsFinite(value))
            {
                throw new ArgumentException("Every numeric predictor must be finite.", nameof(rows));
            }

            left = Math.Min(left, value);
            right = Math.Max(right, value);
        }

        return Differences(rows, PaddedAxis(left, right), predictor, unit, reference, candidate, summary);
    }

    /// <summary>Plots candidate minus reference ELPD by category, one point per held-out unit.</summary>
    /// <param name="rows">The public table returned by ModelComparison.ByUnit with a keyed category.</param>
    /// <param name="predictor">Horizontal axis label.</param>
    /// <param name="unit">Singular name of the held-out unit, for example batch or participant.</param>
    /// <param name="reference">Name of the model subtracted from the candidate.</param>
    /// <param name="candidate">Name of the model favored by a positive difference.</param>
    /// <param name="summary">Label for the predictor summary used by ByUnit. Required for multirow units.</param>
    /// <remarks>Equal coordinates overlap. Use the table to identify the units and inspect both diagnostics.</remarks>
    /// <exception cref="ArgumentException">The table is empty, a row or label is missing, or a difference is not finite.</exception>
    public static Figure ScoreDifferencesByCategory(IReadOnlyList<(PairedScore Pair, string Predictor)> rows,
        string predictor, string unit, string reference, string candidate, string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Any(row => string.IsNullOrWhiteSpace(row.Predictor)))
        {
            throw new ArgumentException("Every category needs a label.", nameof(rows));
        }

        return Differences(rows, Axis.Category(), predictor, unit, reference, candidate, summary);
    }

    private static Figure Differences<T>(IReadOnlyList<(PairedScore Pair, T Predictor)> rows, Axis axis,
        string predictor, string unit, string reference, string candidate, string? summary) where T : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(predictor);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(candidate);
        if (rows.Count == 0)
        {
            throw new ArgumentException("Supply at least one paired score.", nameof(rows));
        }

        if (summary is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        }

        // Keep the line of equal scores visible even if all differences have one sign.
        double bottom = 0, top = 0;
        foreach (var (pair, _) in rows)
        {
            if (pair is null || !double.IsFinite(pair.ElpdDifference))
            {
                throw new ArgumentException("Every point needs a pair and a finite ELPD difference.", nameof(rows));
            }

            if (pair.RowKeys.Count > 1 && summary is null)
            {
                throw new ArgumentException("Name the predictor summary used for multirow units.", nameof(summary));
            }

            bottom = Math.Min(bottom, pair.ElpdDifference);
            top = Math.Max(top, pair.ElpdDifference);
        }

        var panel = Panel.Create(Mark.RuleY(0d).WithKey("equal").WithColor(Ink).WithOpacity(0.6));
        var groups = rows.GroupBy(row => (
            Warning: row.Pair.Reference.HasWarning || row.Pair.Candidate.HasWarning,
            Refit: row.Pair.Reference.IsExactRefit || row.Pair.Candidate.IsExactRefit));
        foreach (var group in groups.OrderBy(g => g.Key))
        {
            var (key, label, color) = group.Key switch
            {
                (false, false) => ("original", "Original score", Ink),
                (false, true) => ("refit", "Exact refit", Teal),
                (true, false) => ("warning", "Unresolved warning", Accent),
                (true, true) => ("mixed", "Refit and warning", new Rgba32(122, 64, 145, 255)),
            };
            var points = Mark.Points(Column.Copy(group.Select(row => row.Predictor).ToArray()),
                Column.Copy(group.Select(row => row.Pair.ElpdDifference).ToArray()))
                .WithKey(key).WithColor(color).WithOpacity(0.65);
            panel = panel.Add(group.Key == (false, false) && group.Count() == rows.Count ? points : points.WithTitle(label));
        }

        var x = summary is null ? predictor : $"{predictor} ({summary})";
        var count = rows.Count == 1 ? "1 point" : string.Create(CultureInfo.InvariantCulture, $"{rows.Count} points");
        return Figure.Single(panel.WithX(axis.WithTitle(x))
                .WithY(PaddedAxis(bottom, top).WithTitle($"ELPD difference (nats per {unit})")))
            .WithTitle($"{candidate} minus {reference} by {x}")
            .WithDescription(
                $"One point per held-out {unit}, {count} in all. The horizontal axis shows {x}. " +
                $"Above zero favors {candidate}. Below zero favors {reference}. The difference in expected log " +
                $"predictive density is in nats per {unit}. Tied points can overlap. Warnings and exact refits " +
                "apply to either model. See the paired table for the individual scores.");
    }

    private static Axis PaddedAxis(double lower, double upper)
    {
        var margin = (upper - lower) * 0.05;
        return margin > 0 && double.IsFinite(lower - margin) && double.IsFinite(upper + margin)
            ? Axis.Linear(new Range<double>(lower - margin, upper + margin))
            : Axis.Linear();
    }
}
