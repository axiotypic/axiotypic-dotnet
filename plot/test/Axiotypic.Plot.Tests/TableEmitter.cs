// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Axiotypic.Plot.Tests;

/// <summary>Writes everything that a prepared figure holds as text.</summary>
/// <remarks>
/// It is a second reader of the prepared panel, beside the layout. It never sees the figure, and it uses nothing from
/// Drawing or Typography. If the layout needs a new member of the panel, print that member here too.
/// </remarks>
internal static class TableEmitter
{
    // A fit rounds. For the observations here, following the error of each operation gives answers that are off by less
    // than 5e-14. Twelve digits round away an error below 5e-13 in a number near 1, so they give the same text for a correct
    // fit and still show a wrong one. The caller's own values and every limit are written in full.
    private const string FitFormat = "G12";

    private static readonly MethodInfo _describe =
        new Func<string, Column<int>, string?, string>(Describe).Method.GetGenericMethodDefinition();

    public static string Write(PreparedFigure figure)
    {
        var text = new StringBuilder();
        Line(text, 0, $"figure{Quote(" ", figure.Title)}");
        foreach (var panel in figure.Panels)
        {
            Line(text, 0, $"panel {panel.Key}");
            Line(text, 1, $"x: {Describe(panel.X)}");
            Line(text, 1, $"y: {Describe(panel.Y)}");
            foreach (var layer in panel.Layers)
            {
                Write(text, layer);
            }
        }

        return text.ToString();
    }

    private static void Write(StringBuilder text, PreparedLayer layer)
    {
        var kind = layer.Kind switch
        {
            MarkKind.Points => "points",
            MarkKind.Line => "line",
            MarkKind.Bars => "bars",
            MarkKind.Rectangles => "rectangles",
            MarkKind.Rule => "rule",
            _ => throw new NotSupportedException($"{layer.Kind}"),
        };
        Line(text, 1, $"layer {layer.Key}: {kind}{Quote(", ", layer.Title)}");
        Line(text, 2, $"source: {Describe(layer.Source)}");
        if (layer.Runs.IsEmpty)
        {
            Line(text, 2, $"no rows");
        }

        foreach (var run in layer.Runs)
        {
            Line(text, 2, $"rows {run.Start} to {run.Start + run.Length - 1}");
        }

        if (!layer.Excluded.IsEmpty)
        {
            Line(text, 2, $"left out as missing: {string.Join(", ", layer.Excluded)}");
        }

        foreach (var channel in layer.Channels)
        {
            // The caller gives the ends of a fitted line. Only their heights come from the fit.
            var format = layer.Source is FitSource && channel.Name == "y" ? FitFormat : null;
            Line(text, 2, Describe(channel, format));
        }

        if (layer.Table is { } table)
        {
            Line(text, 2, $"table");
            foreach (var column in table.Columns)
            {
                Line(text, 3, Describe(column, layer.Source is FitSource ? FitFormat : null));
            }

            if (table.CountBelow is not null || table.CountAbove is not null)
            {
                Line(text, 3, $"below: {table.CountBelow}, above: {table.CountAbove}");
            }
        }
    }

    private static string Describe(PreparedScale scale)
    {
        var kind = scale.Kind switch
        {
            ScaleKind.Linear => "linear",
            ScaleKind.Category => "categories",
            _ => throw new NotSupportedException($"{scale.Kind}"),
        };
        var limits = scale.Domain is { } domain ? $"from {domain.Start} to {domain.End}" : "with no limits";
        var categories = scale.Categories is { } bands
            ? $", {Describe(bands.Keys, null)}, shown as {string.Join(", ", bands.Texts.Select(label => $"\"{label}\""))}"
            : "";
        return $"{kind} {limits}{Quote(", ", scale.Title)}{categories}";
    }

    private static string Describe(SourceMap source)
    {
        return source switch
        {
            RowSource => "the caller's rows",
            RowSetSource sets => $"sets of the caller's rows: {string.Join(", ", sets.Offsets.Skip(1).Zip(sets.Offsets, (end, start) =>
                $"[{string.Join(" ", sets.Rows[start..end])}]"))}",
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
        var values = column.GetType().GetProperty("Values")!.GetValue(column);
        var text = (string)_describe.MakeGenericMethod(column.GetType().GenericTypeArguments).Invoke(null, [column.Name, values, format])!;
        return column.GetType().GetProperty("Positions")?.GetValue(column) is ImmutableArray<int> positions
            ? $"{text}, at {string.Join(", ", positions)}"
            : text;
    }

    private static string Describe<T>(string name, Column<T> column, string? format)
        where T : notnull
    {
        var type = typeof(T).IsGenericType
            ? $"{typeof(T).Name.Split('`')[0]}<{typeof(T).GenericTypeArguments[0].Name}>"
            : typeof(T).Name;
        var values = column.Values.Select((value, row) => !column.IsValid(row)
            ? "missing"
            : value is IFormattable number ? number.ToString(format, CultureInfo.InvariantCulture) : $"{value}");
        return $"{name} ({type}{Quote(", named ", column.Name)}): {string.Join(", ", values)}".TrimEnd();
    }

    private static string Quote(string before, string? title)
    {
        return title is null ? "" : $"{before}\"{title}\"";
    }

    private static void Line(StringBuilder text, int depth, FormattableString line)
    {
        Line(text, depth, line.ToString(CultureInfo.InvariantCulture));
    }

    private static void Line(StringBuilder text, int depth, string line)
    {
        text.Append(' ', 2 * depth).Append(line).Append('\n');
    }
}
