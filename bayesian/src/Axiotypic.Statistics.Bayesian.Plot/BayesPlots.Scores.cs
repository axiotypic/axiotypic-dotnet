// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

public static partial class BayesPlots
{
    /// <summary>
    /// Plots the change in predictive score against a numeric predictor, one point per held-out unit.
    /// </summary>
    /// <param name="rows">
    /// Pairs and numeric values from <c>comparison.ByUnit(predictorValues)</c>. Call <c>IdentifyObservations</c> on
    /// each model before fitting and supply one value per observation key. For a unit with several observations, pass a
    /// function to <c>ByUnit</c> to combine them.
    /// </param>
    /// <param name="predictor">Horizontal axis label, including units where applicable.</param>
    /// <param name="unit">Singular name of the held-out unit, such as a visit or participant.</param>
    /// <param name="reference">Display name of the first model passed to <see cref="ModelComparison.Compare"/>.</param>
    /// <param name="candidate">Display name of the second model. Positive differences favor this model.</param>
    /// <param name="summary">
    /// Label describing how you combined the predictor values for a unit, such as "mean over visits". Required if any
    /// unit contains several rows.
    /// </param>
    /// <returns>A scatter plot with a horizontal line at zero, where the models score equally well.</returns>
    /// <remarks>
    /// <para>
    /// A held-out unit is the observation or group of observations predicted together. The vertical coordinate is its
    /// contribution to the difference in expected log predictive density (ELPD), candidate minus reference. Scores use
    /// natural logarithms. For example, if the candidate predicts a held-out outcome with probability 0.4 and the
    /// reference gives it 0.2, the log score difference is ln(0.4 / 0.2) = ln(2), about 0.69 natural log units
    /// (nats). For continuous readings the comparison uses densities in the same measurement units.
    /// </para>
    /// <para>
    /// For the full table the differences sum to <see cref="ModelComparison.ElpdDifference"/>. The reference stays
    /// fixed even when the candidate scores better overall. The model names and summary label only change the text.
    /// To reverse the sign, exchange the scores passed to <see cref="ModelComparison.Compare"/>. To change how
    /// the predictor is summarized, recompute the rows.
    /// </para>
    /// <para>
    /// A warning or exact refit on either model affects the point's legend entry, color and marker. Both can apply to one
    /// point. An original score is a disc, an exact refit a square, an unresolved warning a triangle, and a point with both a
    /// diamond. A failed refit leaves the original warning. Check the refit report to distinguish failure from a refit that
    /// was never attempted. Equal coordinates overlap. Keep the paired table to identify units and inspect both scores.
    /// </para>
    /// </remarks>
    /// <example>
    /// Compare two assumed measurement standard deviations on six readings. The ranking compares totals with the
    /// highest total. The scatter plots keep SD 1 as the reference. Both show the same difference for each reading,
    /// first by time and then by sensor. The readings are one second apart and alternate between sensors A and B.
    /// <code language="csharp">
    /// using System.Collections.Generic;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Plot;
    ///
    /// string[] keys = ["a", "b", "c", "d", "e", "f"];
    /// double[] y = [0.4, 1.3, 0.8, 1.2, 1.6, 0.7];
    /// var target = new ObservationTarget("y", keys, "reading", "new reading");
    /// PredictiveScore Score(double sd)
    /// {
    ///     var model = new Model();
    ///     var mu = model.Parameter("mu", new Normal(0, 2));
    ///     model.Observe("y", new Normal(mu, sd), y);
    ///     model.IdentifyObservations(target);
    ///     var fit = model.Sample(new NutsOptions(42));
    ///     return model.LogLikelihood(fit, "y").Loo();
    /// }
    ///
    /// var baseline = Score(1);
    /// var candidate = Score(0.5);
    /// var ranking = ModelRanking.Create(new Dictionary&lt;string, PredictiveScore&gt;
    /// {
    ///     ["SD 1"] = baseline,
    ///     ["SD 0.5"] = candidate
    /// });
    /// var totals = BayesPlots.Compare(ranking);
    /// var comparison = ModelComparison.Compare(baseline, candidate);
    /// var times = new Dictionary&lt;string, double&gt;();
    /// var sensors = new Dictionary&lt;string, string&gt;();
    /// for (int i = 0; i &lt; keys.Length; i++)
    /// {
    ///     times[keys[i]] = i;
    ///     sensors[keys[i]] = i % 2 == 0 ? "A" : "B";
    /// }
    ///
    /// var byTime = BayesPlots.ScoreDifferences(
    ///     comparison.ByUnit(times), "Time (s)", "reading", "SD 1", "SD 0.5");
    /// var bySensor = BayesPlots.ScoreDifferencesByCategory(
    ///     comparison.ByUnit(sensors), "Sensor", "reading", "SD 1", "SD 0.5");
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Plot
    ///
    /// let keys = [| "a"; "b"; "c"; "d"; "e"; "f" |]
    /// let y = [| 0.4; 1.3; 0.8; 1.2; 1.6; 0.7 |]
    /// let target = ObservationTarget("y", ReadOnlySpan keys, "reading", "new reading")
    ///
    /// let score (sd: float) =
    ///     let model = Model()
    ///     let mu = model.Parameter("mu", Normal(0., 2.))
    ///     model.Observe("y", Normal(mu, sd), ReadOnlySpan y)
    ///     model.IdentifyObservations(target)
    ///     let fit = model.Sample(NutsOptions(42UL))
    ///     model.LogLikelihood(fit, "y").Loo()
    ///
    /// let baseline = score 1.
    /// let candidate = score 0.5
    /// let ranking = ModelRanking.Create(dict [ "SD 1", baseline; "SD 0.5", candidate ])
    /// let totals = BayesPlots.Compare(ranking)
    /// let comparison = ModelComparison.Compare(baseline, candidate)
    /// let times = keys |&gt; Array.mapi (fun i key -&gt; key, float i) |&gt; readOnlyDict
    /// let sensors = keys |&gt; Array.mapi (fun i key -&gt; key, (if i % 2 = 0 then "A" else "B")) |&gt; readOnlyDict
    ///
    /// let byTime =
    ///     BayesPlots.ScoreDifferences(comparison.ByUnit(times), "Time (s)", "reading", "SD 1", "SD 0.5")
    ///
    /// let bySensor =
    ///     BayesPlots.ScoreDifferencesByCategory(comparison.ByUnit(sensors), "Sensor", "reading", "SD 1", "SD 0.5")
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The table or a required label is null.</exception>
    /// <exception cref="ArgumentException">
    /// The table is empty, a pair is null, a coordinate is nonfinite, a supplied label is blank or a unit has several
    /// rows but no summary label.
    /// </exception>
    public static Figure ScoreDifferences(IReadOnlyList<(PairedScore Pair, double Predictor)> rows,
        string predictor, string unit, string reference, string candidate, string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Any(row => !double.IsFinite(row.Predictor)))
        {
            throw new ArgumentException("Every numeric predictor must be finite.", nameof(rows));
        }

        return Differences(rows, Column.Copy, Axis.Linear(), predictor, unit, reference, candidate, summary);
    }

    /// <summary>
    /// Plots the candidate's predictive score minus the reference score for each held-out unit, grouped by category.
    /// </summary>
    /// <param name="rows">
    /// Pairs and category labels from <c>comparison.ByUnit(labels)</c>. Match the labels to the observation keys. For
    /// units with several rows, tell <c>ByUnit</c> how to choose one label per unit.
    /// </param>
    /// <param name="predictor">Horizontal axis label, including units where applicable.</param>
    /// <param name="unit">Singular name of the held-out unit, such as a visit or participant.</param>
    /// <param name="reference">Display name of the first model passed to <see cref="ModelComparison.Compare"/>.</param>
    /// <param name="candidate">Display name of the second model. Positive differences favor this model.</param>
    /// <param name="summary">
    /// Label describing how you combined the predictor values for a unit, such as "mean over visits". Required if any
    /// unit contains several rows.
    /// </param>
    /// <returns>
    /// One point per input row, with the category on the horizontal axis and the difference in expected log predictive
    /// density (ELPD) on the vertical axis.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Look for categories where most points fall on one side of zero. Points above zero favor the candidate. Below
    /// zero they favor the reference. Units in the same category keep their individual scores, so identical values
    /// overlap. For example, holding out individual visits and plotting them by clinic gives one point per visit.
    /// To assess prediction for an entirely new clinic, hold out a whole clinic when scoring each model. Assigning
    /// categories at plotting time leaves the prediction task unchanged.
    /// </para>
    /// <para>
    /// Warnings and exact refits can come from either model. Inspect both scores in the table to identify the units
    /// involved. See <see cref="ScoreDifferences"/> for an example that uses both numeric and categorical predictors.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The table or a required label is null.</exception>
    /// <exception cref="ArgumentException">
    /// The table is empty, a pair is null, a difference is nonfinite, a category or supplied label is blank or a unit
    /// has several rows but no summary label.
    /// </exception>
    public static Figure ScoreDifferencesByCategory(IReadOnlyList<(PairedScore Pair, string Predictor)> rows,
        string predictor, string unit, string reference, string candidate, string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Any(row => string.IsNullOrWhiteSpace(row.Predictor)))
        {
            throw new ArgumentException("Every category needs a label.", nameof(rows));
        }

        // One status can lack a category that another has, so each series declares the categories of all the rows, in order of
        // first appearance. A series that holds every row already has them. The set is not an ordered one, because that would
        // make the scale ordinal, and the figure could then share no axis with a plain column of the same names.
        var categories = CategorySet.Create<string>([.. rows.Select(row => row.Predictor).Distinct(StringComparer.Ordinal)]);
        return Differences(rows, values => values.Length == rows.Count
            ? Column.Copy(values)
            : Column.FromSeries(new Series<string>(values).WithCategories(categories)),
            Axis.Category(), predictor, unit, reference, candidate, summary);
    }

    private static Figure Differences<T>(IReadOnlyList<(PairedScore Pair, T Predictor)> rows, Func<T[], Column<T>> column,
        Axis axis, string predictor, string unit, string reference, string candidate, string? summary) where T : notnull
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
        }

        // The rule also keeps zero within the limits when every difference has the same sign.
        var panel = Panel.Create(Mark.RuleY(0d).WithKey("equal").WithColor(Ink).WithOpacity(0.6));
        var groups = rows.GroupBy(row => (
            Warning: row.Pair.Reference.HasWarning || row.Pair.Candidate.HasWarning,
            Refit: row.Pair.Reference.IsExactRefit || row.Pair.Candidate.IsExactRefit));
        foreach (var group in groups.OrderBy(g => g.Key))
        {
            // A status keeps its marker when a figure lacks another status, so that readers can compare figures.
            var (key, label, color, marker) = group.Key switch
            {
                (false, false) => ("original", "Original score", Ink, MarkerShape.Disc),
                (false, true) => ("refit", "Exact refit", Teal, MarkerShape.Square),
                (true, false) => ("warning", "Unresolved warning", Accent, MarkerShape.Triangle),
                (true, true) => ("mixed", "Refit and warning", new Rgba32(122, 64, 145, 255), MarkerShape.Diamond),
            };
            var points = Mark.Points(column(group.Select(row => row.Predictor).ToArray()),
                Column.Copy(group.Select(row => row.Pair.ElpdDifference).ToArray()))
                .WithKey(key).WithColor(color).WithOpacity(0.65).WithMarker(marker);
            panel = panel.Add(group.Key == (false, false) && group.Count() == rows.Count ? points : points.WithTitle(label));
        }

        var x = summary is null ? predictor : $"{predictor} ({summary})";
        return Figure.Single(panel.WithX(axis.WithTitle(x))
                .WithY(Axis.Linear().WithTitle($"ELPD difference (nats per {unit})")))
            .WithTitle($"{candidate} minus {reference} by {x}")
            .WithDescription(
                $"One point per held-out {unit}, {Count(rows.Count, "point")} in all. The horizontal axis shows {x}. " +
                $"Above zero favors {candidate}. Below zero favors {reference}. The difference in expected log " +
                $"predictive density is in nats per {unit}. Tied points can overlap. Warnings and exact refits " +
                "apply to either model. See the paired table for the individual scores.");
    }
}
