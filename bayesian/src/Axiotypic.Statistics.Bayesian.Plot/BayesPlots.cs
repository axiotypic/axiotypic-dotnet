// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

/// <summary>Figures of chain ranks, interval estimates, model rankings and predictive checks.</summary>
public static partial class BayesPlots
{
    private static readonly Rgba32 Ink = new(30, 54, 86, 255);
    private static readonly Rgba32 Teal = new(8, 121, 126, 255);
    private static readonly Rgba32 Accent = new(187, 67, 24, 255);

    /// <summary>Plots the cumulative ranks of each chain against the limits of a simultaneous rank band.</summary>
    /// <param name="quantities">Quantities with the same number of draws in each of two or more chains, in time order.</param>
    /// <param name="band">A reusable reference band. By default, simulate a 95% band once for the whole figure.</param>
    /// <param name="seed">Seed for the reference simulation and random tie breaking, in sequence order.</param>
    /// <remarks>
    /// The band applies to one quantity at a time and assumes nearly independent draws within each chain. Chains with
    /// autocorrelation leave it more often than its level says, even when they agree. Staying inside it does not establish
    /// convergence. Check R-hat and the effective sample size as well.
    /// </remarks>
    /// <exception cref="ArgumentException">The selection is empty, contains a null, has a single chain or incompatible
    /// chain sizes, or includes weighted or importance-selected draws. Or the band is for another number or length of
    /// chains.</exception>
    public static Figure Rank(IEnumerable<ElementDraws> quantities, RankBand? band = null, ulong seed = 0)
    {
        ArgumentNullException.ThrowIfNull(quantities);
        var items = quantities.ToArray();
        if (items.Length == 0 || items.Any(item => item is null))
        {
            throw new ArgumentException("Select at least one quantity and omit null entries.", nameof(quantities));
        }

        var first = items[0].Source;
        if (first.Chains < 2)
        {
            throw new ArgumentException("Compare at least two chains.", nameof(quantities));
        }

        foreach (var item in items)
        {
            var source = item.Source is Predictions prediction ? prediction.Source : item.Source;
            if (source is not (Posterior or ImportedPosterior { Import.UpdateCount: 0 }))
            {
                throw new ArgumentException("Use the original chains. Weighted draws do not count equally " +
                    "and importance-selected draws have no time order.", nameof(quantities));
            }

            if (source.Chains != first.Chains || source.Draws != first.Draws)
            {
                throw new ArgumentException("Every quantity needs the same chain count and length.", nameof(quantities));
            }
        }

        var random = new Philox(seed);
        band ??= RankBand.Create(first.Chains, first.Draws, random);
        if (band.SampleCount != first.Chains || band.SampleSize != first.Draws)
        {
            throw new ArgumentException("The band must match the number of chains and draws per chain.", nameof(band));
        }

        var limits = new Curves();
        limits.Add(band.Points, band.Lower);
        limits.Add(band.Points, band.Upper);
        var chains = new Curves();
        var outside = 0;
        foreach (var item in items)
        {
            var ranks = band.Compare(item.Draws(), random);
            for (var chain = 0; chain < first.Chains; chain++)
            {
                chains.Add(band.Points, ranks.GetCurve(chain));
                if (!ranks.IsInside(chain))
                {
                    outside++;
                }
            }
        }

        var panel = Panel.Create(
            chains.Line("chains").WithColor(Teal).WithOpacity(0.72).WithTitle("Chains"),
            limits.Line("limits").WithColor(Accent).WithLineWidth(2).WithTitle("Band limits"));
        var names = string.Join(", ", items.Select(item => item.Name));
        return UnitSquare(panel, "Pooled rank fraction", "Fraction of chain")
            .WithTitle("Chain ranks")
            .WithDescription(string.Create(CultureInfo.InvariantCulture,
                $"The curves show {names} across {first.Chains} chains of {Count(first.Draws, "draw")}. " +
                $"{outside} of {chains.Count} curves leave the {band.Level:0.##%} band at one or more ranks."));
    }

    /// <summary>Plots the mean and credible interval of each selected quantity in sequence order.</summary>
    /// <param name="quantities">Quantities to summarize. Repeated names get row numbers.</param>
    /// <param name="options">Summary options. The default is a central 90% interval.</param>
    /// <exception cref="ArgumentException">The selection is empty or contains a null.</exception>
    public static Figure Forest(IEnumerable<ElementDraws> quantities, SummaryOptions? options = null)
    {
        var table = quantities.Summary(options ?? new SummaryOptions());
        if (table.Count == 0)
        {
            throw new ArgumentException("Select at least one quantity.", nameof(quantities));
        }

        var names = table.Select(row => row.Name).ToArray();
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            for (var i = 0; i < names.Length; i++)
            {
                names[i] = FormattableString.Invariant($"{i + 1}. {names[i]}");
            }
        }

        var kind = table.Options.Interval == SummaryInterval.Central ? "central" : "shortest";
        return Intervals(names, table.Select(row => row.Mean).ToArray(),
                table.Select(row => (row.Lower, row.Upper)), "Estimate")
            .WithTitle("Means and credible intervals")
            .WithDescription(string.Create(CultureInfo.InvariantCulture,
                $"The forest has {Count(table.Count, "row")}. Each point shows the mean. " +
                $"Each line spans the {kind} {table.Options.Level:0.##%} credible interval."));
    }

    /// <summary>Plots each model's expected log predictive density relative to the best model, in rank order.</summary>
    /// <param name="ranking">The models ranked by <see cref="ModelRanking.Create"/>.</param>
    /// <remarks>Lines extend one paired standard error on either side. A missing error leaves just the point.</remarks>
    public static Figure Compare(ModelRanking ranking)
    {
        ArgumentNullException.ThrowIfNull(ranking);
        var models = ranking.Models;
        var comparisons = models.Select(model => model.Comparison).ToArray();
        var criterion = ranking.Criterion == PredictiveCriterion.PsisLoo ? "PSIS-LOO" : "WAIC";
        return Intervals(models.Select(model => model.Name).ToArray(),
                comparisons.Select(row => row.ElpdDifference).ToArray(),
                comparisons.Select(row => (row.ElpdDifference - row.StandardError, row.ElpdDifference + row.StandardError)),
                "ELPD difference from best")
            .WithTitle($"Model ranking by {criterion}")
            .WithDescription(string.Create(CultureInfo.InvariantCulture,
                $"The ranking shows {Count(models.Count, "model")}, best first. Points show differences in expected log " +
                $"predictive density from {models[0].Name}. Lines extend one paired standard error each way " +
                $"where available. The scores have {Count(models.Sum(model => model.Score.WarningCount), "warning")}."));
    }

    private static Figure Intervals(string[] names, double[] estimates,
        IEnumerable<(double Lower, double Upper)> intervals, string title)
    {
        var x = new List<double>();
        var y = new List<string>();
        var index = 0;
        foreach (var (lower, upper) in intervals)
        {
            var label = names[index++];
            if (double.IsFinite(lower) && double.IsFinite(upper))
            {
                if (x.Count != 0)
                {
                    x.Add(double.NaN);
                    y.Add(label);
                }

                x.AddRange([lower, upper]);
                y.AddRange([label, label]);
            }
        }

        var points = Mark.Points(Column.Copy(estimates), Column.Copy(names)).WithKey("estimates").WithColor(Ink);
        var panel = x.Count == 0 ? Panel.Create(points) : Panel.Create(
            Mark.Line(Column.Copy(x.ToArray()), Column.Copy(y.ToArray())).WithKey("intervals").WithColor(Teal).WithLineWidth(2.5),
            points);
        return Figure.Single(panel.WithX(Axis.Linear().WithTitle(title)).WithY(Axis.Category().Reverse()));
    }

    private static Figure UnitSquare(Panel panel, string x, string y)
    {
        var unit = Axis.Linear(new Range<double>(0, 1));
        return Figure.Single(panel.WithX(unit.WithTitle(x)).WithY(unit.WithTitle(y)));
    }

    private static string Count(int number, string noun) =>
        FormattableString.Invariant($"{number} {noun}{(number == 1 ? "" : "s")}");

    // One missing row separates successive paths without adding a layer or a legend entry.
    private sealed class Curves
    {
        private readonly List<double> _x = [];
        private readonly List<double> _y = [];

        internal int Count { get; private set; }

        internal void Add(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
        {
            if (Count++ > 0)
            {
                _x.Add(double.NaN);
                _y.Add(double.NaN);
            }

            _x.AddRange(x);
            _y.AddRange(y);
        }

        internal Layer Line(string key) => Mark.Line(Column.Copy(_x.ToArray()), Column.Copy(_y.ToArray())).WithKey(key);
    }
}
