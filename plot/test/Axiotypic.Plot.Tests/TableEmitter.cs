// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

/// <summary>Writes the prepared axes, layer data, row runs and statistics as text.</summary>
/// <remarks>
/// It is a second reader of the prepared panel, beside the layout. It never sees the figure, and it uses nothing from
/// Drawing or Typography. The gallery checks style and appearance separately in the SVG.
/// </remarks>
internal static class TableEmitter
{
    // A fit rounds. For the observations here, following the error of each operation gives answers that are off by less
    // than 5e-14. Twelve digits round away an error below 5e-13 in a number near 1, so they give the same text for a correct
    // fit and still show a wrong one. The caller's own values and every limit are written in full.
    private const string FitFormat = "G12";

    // Only the normal quantiles in the gallery depend on approximations in the inverse CDF.
    private const string QuantileFormat = "G12";

    // A bandwidth comes from a power and a standard deviation, and a width from an exponential function.
    private const string ViolinFormat = "G12";

    // A figure has hundreds of points on its contours. ContourTests checks their exact coordinates.
    private const string ContourFormat = "G6";

    // A figure has thousands of values on a surface. SurfacePanelTests checks that the table keeps them exactly.
    private const string SurfaceFormat = "G6";

    private static readonly MethodInfo _describe =
        new Func<PreparedColumn<int>, string?, string>(Describe).Method.GetGenericMethodDefinition();

    public static string Write(PreparedFigure figure)
    {
        var text = new StringBuilder();
        Line(text, 0, $"figure{Quote(" ", figure.Title)}");
        if (figure.Surface is null && figure.Shape != GridShape.Single)
        {
            Line(text, 1, $"grid {figure.Shape.Rows} by {figure.Shape.Columns}");
            var sharing = figure.Shape.Sharing;
            if (sharing != default)
            {
                Line(text, 1, $"sharing x={sharing.X}, y={sharing.Y}, legend={(sharing.Legend ? "shared" : "independent")}{(sharing.Colors ? ", colors=shared" : "")}");
            }
        }

        if (figure.Surface is { } surface)
        {
            Write(text, surface);
        }

        foreach (var panel in figure.Panels)
        {
            Line(text, 0, $"panel {panel.Key}");
            Line(text, 1, $"x: {Describe(panel.X)}");
            Line(text, 1, $"y: {Describe(panel.Y)}");
            if (panel.EqualUnits)
            {
                Line(text, 1, $"equal units");
            }

            if (panel.ColorBar is { } bar)
            {
                Line(text, 1, $"colors: {Describe(bar.Ticks)}{(bar.MiddleText is { } middle ? $", middle {middle}" : "")}");
            }

            foreach (var layer in panel.Layers)
            {
                Write(text, layer);
            }
        }

        return text.ToString();
    }

    private static void Write(StringBuilder text, PreparedSurface surface)
    {
        Line(text, 0, $"surface");
        Line(text, 1, $"x: {Describe(surface.X)}");
        Line(text, 1, $"y: {Describe(surface.Y)}");
        Line(text, 1, $"z: {Describe(surface.Z)}");
        Line(text, 1, $"turn {surface.Turn}, elevation {surface.Elevation}, color {surface.Color?.ToString() ?? "default"}");

        // One line for each y keeps the file readable. SurfacePanelTests checks the order of the rows.
        var table = surface.Table;
        var columns = table.Columns.Cast<PreparedColumn<double>>().ToDictionary(column => column.Name, column => column.Values);
        Line(text, 1, $"table of {columns["z"].Values.Length} rows, missing positions [{string.Join(", ", table.OmittedRows)}]");
        foreach (var row in Enumerable.Range(0, columns["z"].Values.Length).GroupBy(i => columns["y"].Values[i]))
        {
            Line(text, 2, $"y {row.Key}, x {columns["x"].Values[row.First()]} to {columns["x"].Values[row.Last()]}: {string.Join(", ", row.Select(Value))}");
        }

        string Value(int i) => columns["z"].IsValid(i) ? columns["z"].Values[i].ToString(SurfaceFormat, CultureInfo.InvariantCulture) : "missing";
    }

    private static void Write(StringBuilder text, PreparedLayer layer)
    {
        var kind = layer.Kind switch
        {
            MarkKind.Points => "points",
            MarkKind.Line when layer.Source is StepSource => "step line",
            MarkKind.Line when layer.Source is ContourSource => "lines of equal value",
            MarkKind.Line => "line",
            MarkKind.Ecdf => "empirical cumulative distribution",
            MarkKind.Bars when layer.IsStacked => "stacked bars",
            MarkKind.Bars => "bars",
            MarkKind.BoxPlot => "box plot",
            MarkKind.Violin => "violin plot",
            MarkKind.Text => "text",
            MarkKind.HeatMap => "heat map",
            MarkKind.RuleX => "vertical rule",
            MarkKind.RuleY => "horizontal rule",
            MarkKind.Rectangles => "rectangles",
            MarkKind.Band when layer.Source is AreaSource => "area",
            MarkKind.Band => "band",
            MarkKind.RangeX => layer.Caps ? "horizontal error bars" : "horizontal ranges",
            MarkKind.RangeY => layer.Caps ? "vertical error bars" : "vertical ranges",
            _ => throw new NotSupportedException($"{layer.Kind}"),
        };
        Line(text, 1, $"layer {layer.Key}: {kind}{Quote(", ", layer.Title)}");
        Line(text, 2, $"source: {Describe(layer.Source)}");
        if (layer.Group is { } group)
        {
            Line(text, 2, $"grouped bars, series {group.Index + 1} of {group.Count}");
        }
        if (layer.Runs.IsEmpty)
        {
            Line(text, 2, $"no rows");
        }

        foreach (var run in layer.Runs)
        {
            Line(text, 2, $"rows {run.Start} to {run.Start + run.Length - 1}");
        }

        foreach (var channel in layer.Channels)
        {
            // The caller gives the ends of a fitted line. Only their heights come from the fit.
            var format = layer.Source switch
            {
                FitSource when channel.Name == "y" => FitFormat,
                QuantileSource when channel.Name == "x" => QuantileFormat,
                ContourSource => ContourFormat,
                _ => null,
            };
            Line(text, 2, $"{Describe(channel, format)}");
        }

        if (layer.Colors is { } colors)
        {
            var levels = layer.Runs.SelectMany(run => Enumerable.Range(run.Start, run.Length)).Select(colors.LevelOf);
            Line(text, 2, $"color levels {string.Join(", ", levels.Select(level => level?.ToString(CultureInfo.InvariantCulture) ?? "missing"))}");
        }

        if (layer.Table is { } table)
        {
            Line(text, 2, $"table");
            if (table.Interval is { } interval)
            {
                Line(text, 3, $"interval {interval.Kind}, level {interval.Level:R}, coverage {interval.Coverage}");
            }

            foreach (var column in table.Columns)
            {
                var format = layer.Source switch
                {
                    FitSource => FitFormat,
                    QuantileSource when column.Name == "theoretical" => QuantileFormat,
                    ContourSource when column.Name is "x" or "y" => ContourFormat,
                    ViolinSource when column.Name is "bandwidth" or "width" => ViolinFormat,
                    _ => null,
                };
                Line(text, 3, $"{Describe(column, format)}");
            }

            if (layer.Source is QuantileSource or ResidualSource or TextSource || layer.Colors is not null || (layer.Kind == MarkKind.Bars && layer.Source is RowSource))
            {
                Line(text, 3, $"source rows [{string.Join(", ", table.SourceRows.Select(rows => rows.IsEmpty ? "none" : rows.Single().ToString(CultureInfo.InvariantCulture)))}]");
            }

            if (layer.Source is ContourSource)
            {
                Line(text, 3, $"levels without a line [{string.Join(", ", table.EmptyLevels)}], missing positions [{string.Join(", ", table.OmittedRows)}]");
            }

            if (layer.Kind == MarkKind.Violin)
            {
                foreach (var rows in table.SourceRows)
                {
                    Line(text, 3, $"source rows [{string.Join(", ", rows)}]");
                }
            }

            if (layer.Kind == MarkKind.BoxPlot)
            {
                for (var i = 0; i < table.SourceRows.Length; i++)
                {
                    Line(text, 3, $"source rows [{string.Join(", ", table.SourceRows[i])}], outlier rows [{string.Join(", ", table.OutlierRows[i])}]");
                }
            }
        }
    }

    private static string Describe(PreparedScale scale)
    {
        var kind = scale.Kind switch
        {
            ScaleKind.Linear => "linear",
            ScaleKind.Log10 => "log10",
            ScaleKind.SquareRoot => "square root",
            ScaleKind.Utc => "UTC",
            ScaleKind.Category => "category",
            ScaleKind.Ordinal => "ordinal",
            _ => throw new NotSupportedException($"{scale.Kind}"),
        };
        if (scale.Reversed)
        {
            kind += " reversed";
        }

        if (!scale.Categories.IsEmpty)
        {
            return $"{kind} [{string.Join(", ", scale.Categories)}]{Quote(", ", scale.Title)}";
        }

        string Limit(ExactNumber value) => scale.Kind == ScaleKind.Utc ? UtcInstant.Describe(value) : value.ToString();
        var limits = scale.Domain is { } domain ? $"from {Limit(domain.Start)} to {Limit(domain.End)}" : "with no limits";
        var ticks = scale.WholeNumbers ? ", ticks at whole numbers" : "";
        return $"{kind} {limits}{Quote(", ", scale.Title)}{(scale.HasColumnTitle ? " from a column" : "")}{ticks}";
    }

    private static string Describe(SourceMap source)
    {
        return source switch
        {
            AreaSource => "area to a constant baseline",
            RowSource or TextSource => "the caller's rows",
            RuleSource => "a single coordinate",
            ResidualSource => "residuals against fitted values",
            QuantileSource => "ordered observations at midpoint probabilities",
            GroupSource => "groups",
            StepSource step => $"steps at interval {step.Position}",
            FunctionSource => "sampled function",
            ContourSource { Grid: var grid, Levels: var levels } =>
                $"a grid of {grid.Y.Values.Length} rows and {grid.X.Values.Length} columns, levels [{string.Join(", ", levels.Select(Round))}]",
            HeatMapSource cells => $"{cells.Rows} rows and {cells.Columns} columns of cells",
            ViolinSource violins => $"{violins.Outlines.Length} violins, {violins.Options.Scale}",
            FitSource { Fit: var fit } =>
                $"a fit with intercept {Round(fit.Intercept)} and slope {Round(fit.Slope)}, input rows unknown",
            _ => throw new NotSupportedException($"{source}"),
        };

        static string Round(double value)
        {
            return value.ToString(FitFormat, CultureInfo.InvariantCulture);
        }
    }

    // A column of any number type reaches the reader below, so a new type needs no change here.
    private static string Describe(PreparedColumn column, string? format)
    {
        if (column is FractionColumn fractions)
        {
            return $"{column.Name} (exact): {string.Join(", ", fractions.Values)}";
        }

        return (string)_describe.MakeGenericMethod(column.GetType().GenericTypeArguments).Invoke(null, [column, format])!;
    }

    private static string Describe<T>(PreparedColumn<T> column, string? format)
        where T : notnull
    {
        var type = typeof(T).IsGenericType
            ? $"{typeof(T).Name.Split('`')[0]}<{typeof(T).GenericTypeArguments[0].Name}>"
            : typeof(T).Name;
        var values = column.Values.Values.Select((value, row) =>
            column.Values.IsValid(row) ? Format(value) : "missing");
        string? Format(T value) => value switch
        {
            DateTimeOffset instant => instant.ToString("O", CultureInfo.InvariantCulture),
            DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
            IEnumerable items when column.Name == "outliers" =>
                $"[{string.Join(", ", items.Cast<object>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture)))}]",
            DensityCurve curve => $"{curve.Points.Length} points",
            IFormattable number => number.ToString(format, CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };

        return $"{column.Name} ({type}{Quote(", named ", column.Values.Name)}): {string.Join(", ", values)}".TrimEnd();
    }

    private static string Quote(string before, string? title)
    {
        return title is null ? "" : $"{before}\"{title}\"";
    }

    private static void Line(StringBuilder text, int depth, FormattableString line)
    {
        text.Append(' ', 2 * depth).Append(FormattableString.Invariant(line)).Append('\n');
    }
}
