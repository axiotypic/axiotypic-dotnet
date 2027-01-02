// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>The standardized means or probabilities and their paired differences, with the data behind the figure.</summary>
public sealed class EffectPlot : IContentSource
{
    internal EffectPlot(IReadOnlyList<EffectRow>[] estimates)
    {
        if (estimates.Length == 0)
        {
            throw new ArgumentException("Supply at least one completed estimate.", nameof(estimates));
        }

        bool means = estimates[0] is [{ Measure: EffectMeasure.ControlMean }, ..];
        (EffectMeasure Control, EffectMeasure Treated, EffectMeasure Difference) measures = means
            ? (EffectMeasure.ControlMean, EffectMeasure.TreatedMean, EffectMeasure.MeanDifference)
            : (EffectMeasure.ControlProbability, EffectMeasure.TreatedProbability, EffectMeasure.ProbabilityDifference);
        var rows = ImmutableArray.CreateBuilder<EffectRow>();
        foreach (var estimate in estimates)
        {
            if (estimate is not [
                { Interval: EffectInterval.None } control, { Interval: EffectInterval.None } treated, { } difference]
                || (control.Measure, treated.Measure, difference.Measure) != measures)
            {
                throw new ArgumentException("Supply both points and their difference on one scale in summary order.", nameof(estimates));
            }

            rows.Add(control);
            rows.Add(treated);
            rows.Add(difference);
        }

        Rows = rows.ToImmutable();
        var first = Rows[0];
        if (first.Control == first.Treated || Rows.Any(row =>
            row.Control != first.Control || row.Treated != first.Treated || row.Target != first.Target))
        {
            throw new ArgumentException("Use two distinct interventions in the same order and one target throughout.", nameof(estimates));
        }

        string target = DiagramText.Escape(first.Target);
        string controlLabel = DiagramText.Escape(first.Control);
        string treatedLabel = DiagramText.Escape(first.Treated);
        string direction = $"{treatedLabel} minus {controlLabel}";
        var controls = Rows.Where(row => row.Measure == measures.Control).Select(row => row.Value).ToArray();
        var treatments = Rows.Where(row => row.Measure == measures.Treated).Select(row => row.Value).ToArray();
        var changes = Rows.Where(row => row.Measure == measures.Difference).ToArray();
        var methods = new string[changes.Length];
        var intervals = new string[changes.Length];
        var counts = changes.CountBy(change => change.Interval).ToDictionary();
        string quantity = means ? "means" : "probabilities";
        string differenceName = means ? "mean difference" : "probability difference";
        var text = new StringBuilder(target).Append(". Standardized ").Append(quantity).Append(" and their difference, ")
            .Append(direction).Append(". The zero line means no change.");
        for (int i = 0; i < changes.Length; i++)
        {
            var change = changes[i];
            string method = change.Interval switch
            {
                EffectInterval.Confidence => "Frequentist",
                EffectInterval.Credible => "Bayesian",
                _ => "Estimate"
            };
            string interval = change.Uncertainty?.Describe(ContentOptions.Default).ToString() ?? "point estimate";
            interval = char.ToUpperInvariant(interval[0]) + interval[1..];
            // Category labels are also the positions. Keep repeated kinds of estimates at distinct positions.
            string suffix = counts[change.Interval] > 1
                ? FormattableString.Invariant($" {i + 1}") : "";
            methods[i] = method + suffix;
            intervals[i] = interval + suffix;
            text.Append(CultureInfo.InvariantCulture,
                $" {methods[i]} {quantity} are {controls[i]:G6} under {controlLabel} and {treatments[i]:G6} under {treatedLabel}.");
            text.Append(CultureInfo.InvariantCulture, $" The {differenceName} is {change.Value:G6}.");
            if (change.Uncertainty is { } limits)
            {
                text.Append(CultureInfo.InvariantCulture, $" {interval} from {limits.Lower:G6} to {limits.Upper:G6}.");
                if (limits.Level is null)
                {
                    text.Append(" Its level is unknown.");
                }
            }
        }

        Summary = text.ToString();
        var positions = Column.Copy(methods);
        var axis = means
            ? MeanAxis([.. controls, .. treatments]).WithTitle("Mean (outcome units)")
            : Axis.Linear(new Range<double>(0, 1)).WithTitle("Probability (0 to 1)");
        var points = Panel.Create(
                Mark.Points(positions, Column.Copy(controls)).WithKey("control").WithTitle(controlLabel).WithMarker(MarkerShape.Disc),
                Mark.Points(positions, Column.Copy(treatments)).WithKey("treated").WithTitle(treatedLabel).WithMarker(MarkerShape.Square))
            .WithX(Axis.Category().WithTitle("Estimation method"))
            .WithY(axis);
        Figure = Figure.Grid(1, 2, points, Differences(changes, intervals, direction))
            .WithSharedLegend().WithTitle(target).WithDescription(Summary);
    }

    /// <summary>Gets the two intervention estimates and their differences, with a zero reference for differences.</summary>
    public Figure Figure { get; }

    /// <summary>Gets the original rows in input order, three per estimate, with no conversion of units.</summary>
    public ImmutableArray<EffectRow> Rows { get; }

    /// <summary>Gets the figure description with interventions, target, estimates, and the kind and any known level of each interval.</summary>
    public string Summary { get; }

    /// <summary>Describes the figure and its tables, honoring any formatter for <see cref="Figure"/>.</summary>
    /// <remarks>
    /// Without a formatter, the figure waits for a writer to request the SVG before it lays itself out. A formatter for
    /// <see cref="Figure"/> can return any blocks. A writer asks a formatter for <see cref="EffectPlot"/> first, whatever the
    /// order you add them in.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.GetContent(Figure);
    }

    /// <summary>Writes the figure's title and description as invariant text without laying it out.</summary>
    public override string ToString() => Figure.ToString();

    /// <summary>Places a diagram on the left and the figure on the right without rescaling either picture.</summary>
    /// <param name="diagram">A diagram already laid out at its own size.</param>
    /// <param name="plotSize">The page size for the figure alone.</param>
    /// <param name="textStyle">The font and size for the figure labels.</param>
    /// <exception cref="ArgumentNullException">The diagram or text style is null.</exception>
    /// <exception cref="PlotException">The figure cannot be laid out at this size or with this font.</exception>
    public Picture Compose(DiagramLayout diagram, SizeD plotSize, TextStyle textStyle)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(textStyle);
        var plot = Figure.Layout(plotSize, textStyle, CultureInfo.InvariantCulture).Picture;
        var graph = diagram.Picture;
        double height = Math.Max(graph.Size.Height, plotSize.Height);
        double left = graph.Size.Width + textStyle.Size;
        var page = new PictureBuilder(new(left + plotSize.Width, height));
        page.DrawPicture(graph, Affine2D.CreateTranslation(0, (height - graph.Size.Height) / 2));
        page.DrawPicture(plot, Affine2D.CreateTranslation(left, (height - plotSize.Height) / 2));
        return page.Build();
    }

    /// <summary>Writes the two pictures and their descriptions as one SVG. Leaves the stream open.</summary>
    /// <remarks>The SVG includes variable IDs from the diagram summary, even for variables with custom labels.</remarks>
    /// <param name="stream">The destination for the SVG.</param>
    /// <param name="diagram">A diagram already laid out at its own size.</param>
    /// <param name="plotSize">The page size for the figure alone.</param>
    /// <param name="textStyle">The font and size for the figure labels.</param>
    /// <exception cref="ArgumentNullException">The stream, diagram or text style is null.</exception>
    /// <exception cref="PlotException">The figure cannot be laid out at this size or with this font.</exception>
    public void WriteSvg(Stream stream, DiagramLayout diagram, SizeD plotSize, TextStyle textStyle)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var picture = Compose(diagram, plotSize, textStyle);
        SvgWriter.Write(picture, stream, new()
        {
            Title = Rows[0].Measure == EffectMeasure.ControlMean
                ? "Causal graph and standardized means" : "Causal graph and standardized probabilities",
            Description = diagram.Summary + "\n" + Summary
        });
    }

    private static Panel Differences(EffectRow[] changes, string[] intervals, string direction)
    {
        // Both layers need the full category order even when a point has no interval.
        var levels = CategorySet.CreateOrdered<string>(intervals);
        var positions = Column.FromSeries(new Series<string>(intervals).WithCategories(levels));
        // The rule also keeps zero within the limits when every difference has the same sign.
        var panel = Panel.Create(Mark.RuleY(0d).WithKey("zero").WithColor(new Rgba32(95, 108, 122, 255)).WithLineWidth(1));
        if (changes.Any(row => row.Interval != EffectInterval.None))
        {
            var lower = changes.Select(row => row.Lower ?? double.NaN).ToArray();
            var upper = changes.Select(row => row.Upper ?? double.NaN).ToArray();
            panel = panel.Add(Mark.RangeY(positions, Column.Copy(lower), Column.Copy(upper), caps: true)
                .WithKey("intervals").WithColor(new Rgba32(0, 122, 125, 255)));
        }

        var values = changes.Select(row => row.Value).ToArray();
        string title = changes[0].Measure == EffectMeasure.MeanDifference ? "Mean difference" : "Probability difference";
        return panel.Add(Mark.Points(positions, Column.Copy(values))
                .WithKey("difference").WithColor(new Rgba32(25, 46, 65, 255)))
            .WithX(Axis.Category().WithTitle(direction))
            .WithY(Axis.Linear().WithTitle(title));
    }

    private static Axis MeanAxis(double[] means)
    {
        double mean = means[0];
        if (means.Any(value => value != mean))
        {
            return Axis.Linear();
        }

        // Plot would leave a tenth of the mean at each side. Show at least one outcome unit, however small the mean is.
        double margin = Math.Max(1, Math.Abs(mean) / 16);
        var (low, high) = (mean - margin, mean + margin);

        // Automatic limits can go beyond the largest double, and fixed ones cannot.
        return double.IsFinite(low) && double.IsFinite(high) ? Axis.Linear(new Range<double>(low, high)) : Axis.Linear();
    }
}
