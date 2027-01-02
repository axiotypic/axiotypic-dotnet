// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

/// <summary>Builds figures for checking a Bayesian fit, summarizing draws and comparing predictions.</summary>
/// <remarks>
/// <para>
/// Each method returns a <see cref="Figure"/> with a title and a text description. Call <c>WriteSvg</c> on the figure
/// to write it to a stream. The plotted data are copied when the figure is built.
/// </para>
/// <para>
/// A draw is one set of sampled values. A chain is an ordered sequence of draws. Each <see cref="ElementDraws"/> in
/// <c>fit.Quantities</c> represents one scalar, such as a slope or one element of a vector. Use <see cref="Trace"/> to
/// see how a chain moves over time, <see cref="Rank"/> to compare chains and <see cref="Forest"/> to summarize
/// uncertainty. To check what the model predicts, use <see cref="Densities"/> for whole data sets and
/// <c>Pit</c> for the position of each observation among its predictions. Use <see cref="Compare"/> for total
/// scores and <see cref="ScoreDifferences"/> to find which observations account for the gap.
/// </para>
/// </remarks>
/// <example>
/// Estimate the mean of six readings with known measurement standard deviation 1. The only quantity is the unknown
/// mean. Each draw comes from the posterior, the distribution of this mean given the readings and the model.
/// Save the trace, rank plot and central 90% interval. These calls replace any existing files with the same names.
/// <code language="csharp">
/// using System.IO;
/// using Axiotypic.Plot;
/// using Axiotypic.Statistics.Bayesian;
/// using Axiotypic.Statistics.Bayesian.Plot;
///
/// var model = new Model();
/// var mu = model.Parameter("mu", new Normal(0, 2));
/// model.Observe("reading", new Normal(mu, 1), [0.8, 1.2, 0.5, 1.5, 0.6, 1.4]);
/// var fit = model.Sample(new NutsOptions(42));
/// var trace = fit.Trace(fit.Quantities[0]);
/// using var history = File.Create("trace.svg");
/// BayesPlots.Trace(trace).WriteSvg(history);
/// using var ranks = File.Create("ranks.svg");
/// BayesPlots.Rank(fit.Quantities).WriteSvg(ranks);
/// using var interval = File.Create("mean.svg");
/// BayesPlots.Forest(fit.Quantities).WriteSvg(interval);
/// </code>
/// <code language="fsharp">
/// open System
/// open System.IO
/// open Axiotypic.Plot
/// open Axiotypic.Statistics.Bayesian
/// open Axiotypic.Statistics.Bayesian.Plot
///
/// let model = Model()
/// let mu = model.Parameter("mu", Normal(0., 2.))
/// let y = [| 0.8; 1.2; 0.5; 1.5; 0.6; 1.4 |]
/// model.Observe("reading", Normal(mu, 1.), ReadOnlySpan y)
/// let fit = model.Sample(NutsOptions(42UL))
/// let trace = fit.Trace(fit.Quantities[0])
///
/// let save (path: string) (figure: Figure) =
///     use file = File.Create path
///     figure.WriteSvg(file)
///
/// save "trace.svg" (BayesPlots.Trace(trace))
/// save "ranks.svg" (BayesPlots.Rank(fit.Quantities))
/// save "mean.svg" (BayesPlots.Forest(fit.Quantities))
/// </code>
/// </example>
public static partial class BayesPlots
{
    private static readonly Rgba32 Ink = new(30, 54, 86, 255);
    private static readonly Rgba32 Teal = new(8, 121, 126, 255);
    private static readonly Rgba32 Accent = new(187, 67, 24, 255);

    /// <summary>Compares the distribution of a quantity across chains by ranking their draws together.</summary>
    /// <param name="quantities">
    /// One or more scalar quantities with at least two chains and matching chain counts and lengths. Use original
    /// posterior chains, including unmodified imported chains, or predictions from them.
    /// </param>
    /// <param name="band">
    /// A band for these chain dimensions. By default the method simulates one 95% band and reuses it for every quantity
    /// in this figure.
    /// </param>
    /// <param name="seed">
    /// Seed for simulating the band, if needed, then breaking ties at random in the order of the quantities.
    /// </param>
    /// <returns>A single panel with one curve per chain per quantity and two curves for the band limits.</returns>
    /// <remarks>
    /// <para>
    /// For each quantity, pool the chains and sort the draws from smallest to largest. At a horizontal position of
    /// 0.25, a height of 0.40 means that 40% of that chain's draws are in the lowest quarter of the pooled draws.
    /// Above the diagonal, the chain has a larger share of low values than the pooled sample. Below it, the chain
    /// has a smaller share. The chain curves share a panel and a color. Plot one quantity at a time to locate
    /// a problem.
    /// </para>
    /// <para>
    /// The default band aims to contain all chains at all evaluated ranks for one quantity in 95% of repeated
    /// simulations from a common distribution. This coverage applies separately to each quantity. It assumes nearly
    /// independent draws. Correlation between successive draws can push a curve outside even when the chains agree.
    /// Staying inside cannot establish convergence. Check the traces, R-hat for agreement between chains and effective
    /// sample sizes for precision.
    /// </para>
    /// <para>
    /// The plot connects the evaluated ranks with straight lines. The description counts curves outside the band
    /// at one or more of those ranks. Both the plot and the count can miss a departure at a rank between them.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="quantities"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The selection is empty or contains a null, there are fewer than two chains, the chain sizes or band do not
    /// match, or the source lacks original posterior chains. Weighted and importance-selected draws are unsuitable.
    /// </exception>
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
            chains.Line("chains").WithColor(Teal).WithOpacity(0.72).WithDashes(LineDashes.Solid).WithTitle("Chains"),
            limits.Line("limits").WithColor(Accent).WithLineWidth(2).WithDashes(LineDashes.Dashed).WithTitle("Band limits"));
        var names = string.Join(", ", items.Select(item => item.Name));
        return UnitSquare(panel, "Pooled rank fraction", "Fraction of chain")
            .WithTitle("Chain ranks")
            .WithDescription(string.Create(CultureInfo.InvariantCulture,
                $"The curves show {names} across {first.Chains} chains of {Count(first.Draws, "draw")}. " +
                $"{outside} of {chains.Count} curves leave the {Percent(band.Level)} band at one or more ranks."));
    }

    /// <summary>Plots the mean and a credible interval for each selected quantity.</summary>
    /// <param name="quantities">
    /// One or more scalar quantities in display order. Each uses its own draw weights. If any name repeats, all rows
    /// get numbers starting at 1.
    /// </param>
    /// <param name="options">Interval level and rule. The default is a central 90% interval.</param>
    /// <returns>
    /// A forest plot with one point for the mean and a horizontal line between the interval endpoints on each row.
    /// </returns>
    /// <remarks>
    /// <para>
    /// For posterior draws the interval describes plausible values given the model and data. The default line runs from
    /// the 5th to the 95th percentile. A shortest interval instead looks for the narrowest span covering the requested
    /// probability. Tied values can make the actual coverage higher. For a skewed distribution the mean can be far from
    /// the middle of the interval. For a simulated response the interval also reflects random variation in a new
    /// observation. Its width can be much greater than the interval for the expected response.
    /// </para>
    /// <para>
    /// The description of the figure names the level, the kind of interval and, for a central one, how the percentiles
    /// were estimated from the draws. The endpoints are those of <see cref="SummaryExtensions"/> with the same options.
    /// </para>
    /// <para>The rows share one horizontal scale. Choose quantities in comparable units.</para>
    /// </remarks>
    /// <example>
    /// Compare the means of two sensors. To see how much higher the second mean might be, subtract the two means
    /// within each draw. The third row gives a shortest 80% interval for that difference. The amount of overlap
    /// between the first two intervals cannot tell you the interval for the difference.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Plot;
    ///
    /// var model = new Model();
    /// var a = model.Parameter("a", new Normal(0, 2));
    /// var b = model.Parameter("b", new Normal(0, 2));
    /// model.Deterministic("difference", b - a);
    /// model.Observe("left", new Normal(a, 1), [0.3, 0.7, 0.5]);
    /// model.Observe("right", new Normal(b, 1), [1.0, 1.4, 1.2]);
    /// var fit = model.Sample(new NutsOptions(14));
    /// var options = new SummaryOptions(0.8, SummaryInterval.Shortest);
    /// var figure = BayesPlots.Forest(fit.Quantities, options);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Plot
    ///
    /// let model = Model()
    /// let a = model.Parameter("a", Normal(0., 2.))
    /// let b = model.Parameter("b", Normal(0., 2.))
    /// model.Deterministic("difference", b - a) |&gt; ignore
    /// model.Observe("left", Normal(a, 1.), ReadOnlySpan [| 0.3; 0.7; 0.5 |])
    /// model.Observe("right", Normal(b, 1.), ReadOnlySpan [| 1.0; 1.4; 1.2 |])
    /// let fit = model.Sample(NutsOptions(14UL))
    /// let options = SummaryOptions(0.8, SummaryInterval.Shortest)
    /// let figure = BayesPlots.Forest(fit.Quantities, options)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="quantities"/> is null.</exception>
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
        var quantiles = table.DescribeQuantiles() is { } rule ? " " + rule : "";
        return Intervals(names, table.Select(row => row.Mean).ToArray(),
                table.Select(row => (row.Lower, row.Upper)), "Estimate")
            .WithTitle("Means and credible intervals")
            .WithDescription(string.Create(CultureInfo.InvariantCulture,
                $"The forest has {Count(table.Count, "row")}. Each point shows the mean. " +
                $"Each line spans the {kind} {Percent(table.Options.Level)} credible interval.{quantiles}"));
    }

    /// <summary>Plots each model's estimated predictive performance relative to the highest scoring model.</summary>
    /// <param name="ranking">
    /// Models ranked by <see cref="ModelRanking.Create"/> on the same prediction task, units and scoring criterion.
    /// </param>
    /// <returns>
    /// One row per model in rank order, best first. The best model and any others tied with it are at zero.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Expected log predictive density (ELPD) rewards models that assign more probability or density to held-out
    /// observations. Each point shows the model's total ELPD minus the best total. For example, −3 means the model
    /// scored three natural log units lower across all held-out units. The title identifies the scoring method.
    /// PSIS-LOO uses Pareto-smoothed importance sampling to approximate leave-one-out prediction. WAIC, the widely
    /// applicable information criterion, adjusts the fit to the observed data to estimate predictive performance.
    /// </para>
    /// <para>
    /// Lines extend one paired standard error in each direction. For n held-out units, take the sample standard
    /// deviation of the n score differences and multiply it by the square root of n. This calculation treats the units
    /// as independent. Only the point appears if there is a single unit, which gives no error estimate, or if an end of
    /// the line is outside the range of a double. Use the lines to judge the size of the gap relative to its
    /// uncertainty. They give no probability that a model is best. Check score warnings before interpreting the order.
    /// </para>
    /// <para>
    /// A model always ranks first, even when the scores are close. <see cref="ModelRanking.HasClearBest"/> uses
    /// a rule of thumb that requires the lead over each alternative to exceed both four natural log units and
    /// twice the paired standard error. For a comparison with a fixed reference, see <see cref="ScoreDifferences"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="ranking"/> is null.</exception>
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
        var lines = 0;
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
                lines++;
            }
        }

        // A name without a line is absent from the line layer, so that layer then declares every name in order. The two
        // layers must have the same categories to share an axis.
        var labels = y.ToArray();
        var rows = lines == names.Length ? Column.Copy(labels) : Categories(labels, names);

        var points = Mark.Points(Column.Copy(estimates), Column.Copy(names)).WithKey("estimates").WithColor(Ink);
        var panel = x.Count == 0 ? Panel.Create(points) : Panel.Create(
            Mark.Line(Column.Copy(x.ToArray()), rows).WithKey("intervals").WithColor(Teal).WithLineWidth(2.5),
            points);
        return Figure.Single(panel.WithX(Axis.Linear().WithTitle(title)).WithY(Axis.Category().Reverse()));
    }

    // Declares the categories of a column that can lack some of them. The set is not an ordered one, because that would make
    // the scale ordinal, and the figure could then share no axis with a plain column of the same names.
    private static Column<string> Categories(string[] values, IEnumerable<string> categories) =>
        Column.FromSeries(new Series<string>(values).WithCategories(CategorySet.Create<string>([.. categories])));

    private static Figure UnitSquare(Panel panel, string x, string y)
    {
        var unit = Axis.Linear(new Range<double>(0, 1));
        return Figure.Single(panel.WithX(unit.WithTitle(x)).WithY(unit.WithTitle(y)));
    }

    // The table's own format keeps a level just inside 0 or 1 from reading as 0% or 100%.
    private static string Percent(double level) => SummaryTable.Percent(level, ContentOptions.Default).ToString();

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
