// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Statistics;
using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>A checked figure, with its limits and tables worked out. Make one with <see cref="Figure.Prepare()"/>.</summary>
/// <remarks>
/// Original numeric values retain their types. Category positions use zero-based indices. Page sizes and positions
/// are chosen at layout. Threads can share a prepared figure.
/// </remarks>
public sealed partial class PreparedFigure
{
    private const int MostLevelsInText = 10;

    internal PreparedFigure(string? title, ImmutableArray<PreparedPanel> panels, GridShape shape, string? description, FigureStyle style)
    {
        Title = title;
        Panels = panels;
        Shape = shape;
        Description = description;
        Style = style;
        Ranges = ImmutableArray.CreateRange(panels, static _ => PanelRange.Whole);
    }

    /// <summary>Gets whether the figure has no data to draw.</summary>
    /// <remarks>
    /// A figure is empty when preparation leaves no rows to draw. For example, a histogram contributes no rows if all
    /// observations fall outside its bin edges. A surface is empty when no cell of its grid has a value at each of its four corners.
    /// Clipping marks to fixed axis limits during layout does not affect this value.
    /// </remarks>
    public bool IsEmpty => Surface?.IsEmpty ?? Panels.All(panel => panel.Layers.All(layer => layer.Runs.IsEmpty));

    internal string? Title { get; }

    internal string? Description { get; }

    internal FigureStyle Style { get; }

    internal GridShape Shape { get; }

    /// <summary>Gets the color bar that the whole grid shares, or null without one.</summary>
    internal PreparedColorBar? SharedColorBar { get; init; }

    /// <summary>Gets the figure that the limits of a view come from. It is this figure, unless a view made this one.</summary>
    internal PreparedFigure Whole { get => field ?? this; private init; }

    /// <summary>Gets which part of <see cref="Whole"/> each panel shows.</summary>
    internal ImmutableArray<PanelRange> Ranges { get; private init; }

    /// <summary>Returns the whole figure with other limits. The layers and the tables are the same objects.</summary>
    internal PreparedFigure Show(ImmutableArray<PanelRange> ranges)
    {
        var whole = Whole;
        return ranges.All(static range => range == PanelRange.Whole)
            ? whole
            : new(Title, [.. whole.Panels.Zip(ranges, Limit)], Shape, Description, Style)
            {
                Whole = whole,
                Ranges = ranges,
                SharedColorBar = whole.SharedColorBar,
            };

        static PreparedPanel Limit(PreparedPanel panel, PanelRange range) =>
            panel with { X = AxisReach.Show(panel.X, range.X), Y = AxisReach.Show(panel.Y, range.Y) };
    }

    /// <summary>Gets the axis limits or categories and the number of prepared rows per layer, before clipping.</summary>
    /// <remarks>
    /// <para>Includes the layer key for an untitled layer. Counts and histograms describe the groups they draw.</para>
    /// <para>
    /// For a surface it gives the limits, the size of the grid, the number of missing positions, both angles of the view and the
    /// positions of the lowest and the highest values.
    /// </para>
    /// <para>
    /// A limit from a <see cref="double"/> has the shortest text that reads back as the same double, such as 1.2. Smaller
    /// binary floating-point types count as doubles. A limit calculated from doubles rounds to the nearest double unless
    /// that would hide a nonzero value or give infinity. If the shorter numbers would be equal or in reverse order, the
    /// summary gives both limits exactly. A linear limit from integers or decimals alone is exact and can be a fraction
    /// such as 4/15.
    /// </para>
    /// </remarks>
    public string Summary
    {
        get
        {
            if (Surface is { } surface)
            {
                return DescribeSurface(surface);
            }

            if (Shape == GridShape.Single)
            {
                return DescribePanel(Panels[0]);
            }

            var size = string.Create(CultureInfo.InvariantCulture, $"Grid of {Shape.Rows} by {Shape.Columns}.");
            size += Sharing("X", Shape.Sharing.X) + Sharing("Y", Shape.Sharing.Y);
            if (Shape.Sharing.Legend && !Style.HidesLegend)
            {
                size += " Shared legend.";
            }

            if (SharedColorBar is not null)
            {
                size += " Colors shared across the grid.";
            }

            return $"{size} {string.Join(" ", Panels.Select((panel, index) => DescribeCell(panel, Shape.Cells[index])))}";

            static string Sharing(string axis, AxisSharing scope) => scope switch
            {
                AxisSharing.Row => $" {axis} shared by row.",
                AxisSharing.Column => $" {axis} shared by column.",
                AxisSharing.Grid => $" {axis} shared across the grid.",
                _ => "",
            };

            string DescribeCell(PreparedPanel panel, int cell)
            {
                var place = string.Create(CultureInfo.InvariantCulture,
                    $"{panel.Key} (row {(cell / Shape.Columns) + 1}, column {(cell % Shape.Columns) + 1}).");
                return $"{place} {DescribePanel(panel)}";
            }
        }
    }

    /// <summary>Says what the limits of a band mean, without their level.</summary>
    internal static string DescribeInterval(BandInterval interval)
    {
        var coverage = interval.Coverage == IntervalCoverage.Pointwise ? "pointwise" : "simultaneous";
        var meaning = interval.Kind switch
        {
            IntervalKind.MeanConfidence => "confidence band for the mean",
            IntervalKind.Prediction => "prediction band",
            _ => "credible band",
        };
        return $"{coverage} {meaning}";
    }

    private static string Count(int count, string one, string? many = null)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many ?? one + "s")}");
    }

    private static string DescribeViolins(ViolinSource source)
    {
        var density = source.Options.Density;
        var text = $"violin plot, {(source.Options.Scale == ViolinScale.EqualArea ? "equal areas" : "equal widths")}";
        var bandwidths = source.Outlines.OfType<ViolinOutline>().Select(outline => outline.Curve.Bandwidth).ToArray();
        if (bandwidths.Length > 0)
        {
            var rule = density.Bandwidth is not null ? ""
                : density.Rule switch
                {
                    BandwidthRule.NormalReference => "normal reference ",
                    BandwidthRule.SheatherJones => "Sheather-Jones ",
                    _ => "Silverman ",
                };
            text += $", {rule}bandwidth {(density.Bandwidth is { } chosen ? Write(chosen) : Range(bandwidths.Min(), bandwidths.Max()))}";
        }

        text += (double.IsFinite(density.Lower), double.IsFinite(density.Upper)) switch
        {
            (true, true) => $", limits {Write(density.Lower)} to {Write(density.Upper)}",
            (true, false) => $", lower limit {Write(density.Lower)}",
            (false, true) => $", upper limit {Write(density.Upper)}",
            _ => "",
        };
        return text + ", linear quartiles";

        static string Range(double smallest, double largest)
        {
            var (low, high) = Shorten(smallest, largest);
            return smallest == largest ? low : $"{low} to {high}";
        }

        static string Write(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Writes two numbers with four digits, or with more if they differ and would look the same.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second number.</param>
    /// <param name="marks">Other numbers in the same text. Each shortened number stays on the same side of them, or equal to them.</param>
    private static (string First, string Second) Shorten(double first, double second, params ReadOnlySpan<double> marks)
    {
        // 17 digits tell any two doubles apart.
        var digits = 4;
        while (digits < 17 && ((first != second && Round(first) == Round(second)) || Moves(first, marks) || Moves(second, marks)))
        {
            digits++;
        }

        return (Round(first), Round(second));

        bool Moves(double value, ReadOnlySpan<double> marks)
        {
            var rounded = double.Parse(Round(value), CultureInfo.InvariantCulture);
            foreach (var mark in marks)
            {
                if (rounded.CompareTo(mark) != value.CompareTo(mark))
                {
                    return true;
                }
            }

            return false;
        }

        string Round(double value) =>
            value.ToString(string.Create(CultureInfo.InvariantCulture, $"G{digits}"), CultureInfo.InvariantCulture);
    }

    // The levels that DescribeLevels writes.
    private static ImmutableArray<double> ShownLevels(ImmutableArray<double> levels) =>
        levels.Length <= MostLevelsInText ? levels : [levels[0], levels[^1]];

    /// <summary>Lists levels, such as "levels 1, 1.5". Above ten it gives only their number and their range.</summary>
    internal static string DescribeLevels(ImmutableArray<double> levels, IFormatProvider format)
    {
        // A culture that writes 1.5 as 1,5 puts something else between the items of a list.
        var separator = (format as CultureInfo)?.TextInfo.ListSeparator ?? ",";
        return levels.Length switch
        {
            0 => "no levels",
            1 => string.Create(format, $"level {levels[0]:R}"),
            <= MostLevelsInText => $"levels {string.Join($"{separator} ", levels.Select(level => level.ToString("R", format)))}",
            _ => string.Create(format, $"{levels.Length:N0} levels from {levels[0]:R} to {levels[^1]:R}"),
        };
    }

    private static string DescribeContours(string name, ContourSource source, PreparedTable table, PreparedPanel panel)
    {
        var grid = source.Grid;
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{name} (lines of equal value), {DescribeLevels(source.Levels, CultureInfo.InvariantCulture)}, {Count(grid.Values.Values.Length, "grid position")}, {table.OmittedRows.Length} missing.");
        if (!table.EmptyLevels.IsEmpty)
        {
            text += $" No line at {DescribeLevels(table.EmptyLevels, CultureInfo.InvariantCulture)}.";
        }

        if (grid.Lowest is { } lowest && grid.Highest is { } highest)
        {
            // A level above the highest value that the text gives would look like a mistake.
            var (low, high) = Shorten(
                grid.Values.Values[lowest], grid.Values.Values[highest], [.. ShownLevels(source.Levels), .. ShownLevels(table.EmptyLevels)]);
            text += $" Lowest value {low} at {Place(lowest)}. Highest value {high} at {Place(highest)}.";
        }

        return text;

        string Place(int index)
        {
            var (row, column) = Math.DivRem(index, grid.X.Values.Length);
            return string.Create(CultureInfo.InvariantCulture,
                $"{Label(panel.X, "x")} {grid.X.Values[column]:R} and {Label(panel.Y, "y")} {grid.Y.Values[row]:R}");
        }

        static string Label(PreparedScale scale, string channel) => string.IsNullOrWhiteSpace(scale.Title) ? channel : scale.Title;
    }

    private static string CountViolins(ViolinSource source, PreparedTable table)
    {
        var points = source.Outlines.Count(outline => outline is null);
        var categories = Count(points, "category", "categories");
        return $"{Count(source.Outlines.Length - points, "shape")}, {categories} as points, "
            + $"{Count(table.SourceRows.Sum(rows => rows.Length), "observation")}, {Count(table.OmittedRows.Length, "omitted", "omitted")}";
    }

    private static string DescribeBar(PreparedColorBar bar)
    {
        if (bar.LimitsText is not { } limits)
        {
            return "Colors have no limits.";
        }

        var title = string.IsNullOrWhiteSpace(bar.Ticks.Title) ? "values" : bar.Ticks.Title;
        var order = bar.MiddleText is { } middle ? $"with the middle color at {middle}" : "in order from low to high";
        return $"Colors show {title} from {limits}, {order}.";
    }

    private static string DescribeColored(string name, int count, PointColors colors)
    {
        return $"{name} (points colored by value), {Count(count, "row")}{CountAny(colors.Missing, "without a color value")}{CountOutside(colors)}.";
    }

    private static string DescribeHeatMap(string name, HeatMapSource source, PointColors? colors, PreparedTable table)
    {
        var text = $"{name} (heat map), {Count(source.Rows, "row")} and {Count(source.Columns, "column")} of cells";
        if (colors is not null)
        {
            text += CountAny(colors.Missing, "without a value") + CountOutside(colors);
        }

        return $"{text}{CountAny(table.OmittedRows.Length, "omitted")}.";
    }

    private static string CountOutside(PointColors colors) =>
        CountAny(colors.Below, "below the color limits") + CountAny(colors.Above, "above the color limits");

    private static string CountAny(int count, string what) =>
        count > 0 ? string.Create(CultureInfo.InvariantCulture, $", {count} {what}") : "";

    private static string DescribePanel(PreparedPanel panel)
    {
        var layers = panel.Layers.Select(layer =>
        {
            var count = layer.Runs.Sum(run => run.Length);
            var name = string.IsNullOrWhiteSpace(layer.Title) ? layer.Key : layer.Title;
            if (layer.IsStacked)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (stacked bars), {Count(count, "segment")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Group is { } group)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (grouped bars, series {group.Index + 1} of {group.Count}), {Count(count, "bar")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Source is ResidualSource)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (observed minus fitted), {Count(count, "observation")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Source is AreaSource area)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (area to baseline {Coordinate(area.Baseline)}), {Count(count, "observation")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Kind is MarkKind.RuleX or MarkKind.RuleY)
            {
                var value = layer.Channels[0];
                var position = value.IsNumeric ? Coordinate(value) : UtcInstant.Describe(value.ReadExact(0));
                return layer.Kind == MarkKind.RuleY
                    ? $"{name} (horizontal rule at y = {position})."
                    : $"{name} (vertical rule at x = {position}).";
            }

            if (layer.Source is QuantileSource)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (Q–Q plot, midpoint probabilities), {Count(count, "observation")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Kind == MarkKind.Ecdf)
            {
                var size = layer.Table!.SourceRows.Sum(rows => rows.Length);
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (empirical cumulative distribution), {Count(size, "observation")}, {Count(count, "jump")}.");
            }

            if (layer.Source is TextSource)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (text), {Count(count, "label")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Source is StepSource step)
            {
                var at = step.Position == StepPosition.Start ? "start" : "end";
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (step line, changes at interval {at}), {Count(count, "observation")}, {layer.Table!.OmittedRows.Length} omitted.");
            }

            if (layer.Source is FunctionSource)
            {
                var gaps = layer.Table!.OmittedRows.Length;
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (sampled function), {count + gaps} samples, {gaps} nonfinite.");
            }

            if (layer.Source is ContourSource contours)
            {
                return DescribeContours(name, contours, layer.Table!, panel);
            }

            if (layer.Kind == MarkKind.BoxPlot)
            {
                var table = layer.Table!;
                var boxes = table.SourceRows.Length;
                var observations = table.SourceRows.Sum(rows => rows.Length);
                var outliers = table.OutlierRows.Sum(rows => rows.Length);
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} (box plot, linear quartiles), {Count(boxes, "box", "boxes")}, {Count(observations, "observation")}, {Count(outliers, "outlier")}, {table.OmittedRows.Length} omitted.");
            }

            if (layer.Source is ViolinSource violins)
            {
                return $"{name} ({DescribeViolins(violins)}), {CountViolins(violins, layer.Table!)}.";
            }

            if (layer.IsRange || layer.Kind == MarkKind.Band)
            {
                if (layer.Table!.Interval is { } interval)
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"{name} ({DescribeInterval(interval)}, level {interval.Level:R}), {Count(count, "interval")}, {layer.Table.OmittedRows.Length} omitted.");
                }

                var kind = layer.Kind switch
                {
                    MarkKind.Band => "band",
                    MarkKind.RangeX => layer.Caps ? "horizontal error bars" : "horizontal ranges",
                    _ => layer.Caps ? "vertical error bars" : "vertical ranges",
                };
                return $"{name} ({kind}), {Count(count, "interval")}.";
            }

            if (layer.Source is HeatMapSource cells)
            {
                return DescribeHeatMap(name, cells, layer.Colors, layer.Table!);
            }

            if (layer.Colors is { } colors)
            {
                return DescribeColored(name, count, colors);
            }

            return $"{name} ({layer.Kind}), {Count(count, "row")}.";
        });

        // A grid can have values and no line.
        var empty = panel.Layers.All(layer => layer.Runs.IsEmpty && layer.Source is not ContourSource { Grid.Lowest: not null });
        return $"{(empty ? "No usable rows. " : "")}{DescribeAxis(panel.X, "X")} {DescribeAxis(panel.Y, "Y")} {(panel.ColorBar is { } bar ? DescribeBar(bar) + " " : "")}{(panel.EqualUnits ? "One unit has the same length on both axes. " : "")}{string.Join(" ", layers)}".TrimEnd();

        static string Coordinate(PreparedColumn column) =>
            column.ReadShort(0).Double?.ToString("R", CultureInfo.InvariantCulture) ?? column.ReadExact(0).ToString();
    }

    private static string DescribeAxis(PreparedScale scale, string name)
    {
        var label = string.IsNullOrWhiteSpace(scale.Title) ? name : scale.Title;
        if (scale.Kind == ScaleKind.Utc)
        {
            return scale.Domain is { } time
                ? $"{label} (UTC) from {UtcInstant.Describe(time.Start)} to {UtcInstant.Describe(time.End)}."
                : $"{label} (UTC) has no limits.";
        }

        label += scale.Kind switch
        {
            ScaleKind.Log10 => " (log10)",
            ScaleKind.SquareRoot => " (square root)",
            _ => "",
        };
        if (!scale.Categories.IsEmpty)
        {
            return $"{label} categories include {string.Join(", ", scale.Categories)}.";
        }

        return scale.Domain is { } domain
            ? $"{label} from {domain.Describe()}."
            : $"{label} has no limits.";
    }

    internal ImmutableArray<PreparedPanel> Panels { get; }

    /// <summary>Gets each table with the keys that find it, in panel order and then in paint order.</summary>
    /// <remarks>
    /// Blank cells and layers without a table have no entry. Layers of different panels can have the same key, and each has its own
    /// entry. A surface has one entry, without a panel key. Every read returns the same array.
    /// </remarks>
    public ImmutableArray<PreparedTableEntry> Tables
    {
        get
        {
            // A view makes many figures and seldom reads their tables.
            if (field.IsDefault)
            {
                ImmutableInterlocked.InterlockedInitialize(ref field, ListTables());
            }

            return field;
        }
    }

    private ImmutableArray<PreparedTableEntry> ListTables()
    {
        return Surface is { } surface
            ? [new(null, SurfacePanel.TableKey, () => surface.Table)]
            : [.. from panel in Panels
                  from layer in panel.Layers
                  let table = layer.Table
                  where table is not null
                  select new PreparedTableEntry(panel.Key, layer.Key, () => table)];
    }

    /// <summary>Returns the table of the layer that has a key. The table of a surface has the key <c>surface</c>.</summary>
    /// <param name="key">The key of a layer that provides a table.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// No layer has the key, several panels use the key or the layer has no table.
    /// </exception>
    public PreparedTable GetTable(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Surface is { } surface)
        {
            return key == SurfacePanel.TableKey
                ? surface.Table
                : throw new ArgumentException(
                    $"A surface has one table, with the key '{SurfacePanel.TableKey}'. It has none with the key '{MessageText.Describe(key)}'.",
                    nameof(key));
        }

        var layer = FindLayer(key, out var ambiguous);
        if (ambiguous)
        {
            throw GridShape.Ambiguous(key);
        }

        return Table(layer, key, Panels.SelectMany(panel => panel.Layers));
    }

    /// <summary>Returns a table by panel key and layer key, even when another panel uses the same layer key.</summary>
    /// <exception cref="ArgumentException">A key is unknown or the layer has no table.</exception>
    public PreparedTable GetTable(string panelKey, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var panel = Panels[Shape.IndexOf(panelKey)];
        return Table(panel.Layers.FirstOrDefault(layer => layer.Key == key), key, panel.Layers, panelKey);
    }

    private static PreparedTable Table(PreparedLayer? layer, string key, IEnumerable<PreparedLayer> layers, string? panelKey = null)
    {
        if (layer?.Table is { } table)
        {
            return table;
        }

        // Panels can use the same keys.
        string[] tables = [.. layers.Where(layer => layer.Table is not null).Select(layer => layer.Key!).Distinct()];
        var source = panelKey is null ? "The figure" : $"Panel '{panelKey}'";
        var problem = layer is null
            ? $"{source} has no layer with the key '{MessageText.Describe(key)}'."
            : $"The layer '{MessageText.Describe(key)}' draws the values that it was given, so it has no table.";
        throw new ArgumentException(
            $"{problem} {(tables.Length == 0 ? "No layer has a table." : $"The layers with a table are {NameList.Describe(tables, tables.Length)}.")}",
            nameof(key));
    }

    /// <summary>Looks for the table behind the layer with the given key.</summary>
    /// <param name="key">The layer key, with the same capitalization.</param>
    /// <param name="table">The table on success, or null otherwise.</param>
    /// <returns>False for an unknown or ambiguous key or a layer without a table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public bool TryGetTable(string key, [NotNullWhen(true)] out PreparedTable? table)
    {
        ArgumentNullException.ThrowIfNull(key);
        table = Surface is null ? FindLayer(key, out _)?.Table : key == SurfacePanel.TableKey ? Surface.Table : null;
        return table is not null;
    }

    /// <summary>Looks for a table within one panel. Returns false for an unknown key or a layer without a table.</summary>
    public bool TryGetTable(string panelKey, string key, [NotNullWhen(true)] out PreparedTable? table)
    {
        ArgumentNullException.ThrowIfNull(panelKey);
        ArgumentNullException.ThrowIfNull(key);
        var index = Shape.Keys.IndexOf(panelKey);
        table = index < 0 ? null : Panels[index].Layers.FirstOrDefault(layer => layer.Key == key)?.Table;
        return table is not null;
    }

    private PreparedLayer? FindLayer(string key, out bool ambiguous)
    {
        PreparedLayer? match = null;
        foreach (var panel in Panels)
        {
            if (panel.Layers.FirstOrDefault(layer => layer.Key == key) is { } layer)
            {
                if (match is not null)
                {
                    ambiguous = true;
                    return null;
                }

                match = layer;
            }
        }

        ambiguous = false;
        return match;
    }

    /// <summary>
    /// Draws a 640 by 480 page with <see cref="Figure.DefaultTextStyle"/> at 12 logical units and invariant tick labels.
    /// </summary>
    /// <remarks>
    /// These are the defaults of <see cref="Figure.Layout()"/>. The layout uses the limits and tables that are already worked out.
    /// </remarks>
    /// <exception cref="PlotException">A label is unsupported or the labels do not fit.</exception>
    public PlotLayout Layout()
    {
        return Layout(CancellationToken.None);
    }

    /// <summary>Draws the same page as <see cref="Layout()"/>, observing cancellation while placing and drawing marks.</summary>
    /// <param name="cancellationToken">Stops the layout. The prepared figure stays usable.</param>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    /// <exception cref="PlotException">A label is unsupported or the labels do not fit.</exception>
    public PlotLayout Layout(CancellationToken cancellationToken)
    {
        // The first use of the default style loads two fonts, which a canceled call does not need.
        cancellationToken.ThrowIfCancellationRequested();
        return Layout(new(640, 480), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture, cancellationToken);
    }

    /// <summary>Chooses the ticks and margins for a page, and draws the figure on it.</summary>
    /// <remarks>
    /// <para>
    /// Automatic ticks on a linear axis are 1, 2, 2.5 or 5 times a power of ten apart. A linear axis with limits gets two to
    /// eleven automatic ticks. An axis of counts gets fewer when its limits hold fewer than two whole numbers.
    /// Logarithmic axes favor powers of ten and square-root axes favor evenly spaced roots. Labels use the original units.
    /// A category axis gets one tick per level. An axis with no limits gets none.
    /// </para>
    /// <para>
    /// Points and lines stop at the limits of the axes. A point on a limit is drawn whole, and a line is cut where it leaves.
    /// </para>
    /// <para>
    /// Labels use invariant numbers and the given font. Replacement glyphs are listed in the layout diagnostics.
    /// </para>
    /// </remarks>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="PlotException">
    /// A label is unsupported or the page is too small. The exception lists each title that does not fit and each axis that is too short.
    /// </exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style)
    {
        return TryLayout(size, style, out var layout, out var diagnostics) ? layout : throw new PlotException(diagnostics);
    }

    /// <summary>Draws the figure as <see cref="Layout(SizeD, TextStyle)"/> does, and returns the problems as values.</summary>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <param name="layout">The result, or null when a label is unsupported or the page is too small.</param>
    /// <param name="diagnostics">
    /// Every problem that was found. On success it equals <see cref="PlotLayout.Diagnostics"/>.
    /// </param>
    /// <returns>True when every label is supported and everything fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        return TryLayout(size, style, CultureInfo.InvariantCulture, out layout, out diagnostics);
    }

    /// <summary>Draws with the given culture for numeric and UTC tick labels.</summary>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="PlotException">A label is unsupported or the page is too small.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style, CultureInfo culture)
    {
        return Layout(size, style, culture, CancellationToken.None);
    }

    /// <summary>Draws with the given tick label culture, observing cancellation while placing and drawing marks.</summary>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="PlotException">A label is unsupported or the page is too small.</exception>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style, CultureInfo culture, CancellationToken cancellationToken)
    {
        return TryLayout(size, style, culture, cancellationToken, out var layout, out var diagnostics)
            ? layout
            : throw new PlotException(diagnostics);
    }

    /// <summary>Tries to draw with the given tick label culture. On success, diagnostics lists warnings only.</summary>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        CultureInfo culture,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        return TryLayout(size, style, culture, CancellationToken.None, out layout, out diagnostics);
    }

    /// <summary>Tries to draw with the given tick label culture. Cancellation throws even on a page that cannot fit.</summary>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        CultureInfo culture,
        CancellationToken cancellationToken,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(culture);
        cancellationToken.ThrowIfCancellationRequested();
        var text = new LabelMeasurer(style, culture, cancellationToken);
        var result = FigureLayout.Create(this, size, text, out var faults, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        layout = result;
        diagnostics = faults;
        return layout is not null;
    }
}
