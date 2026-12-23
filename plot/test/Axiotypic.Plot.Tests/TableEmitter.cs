// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Axiotypic.Numerics;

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

        var format = layer.Source is FitSource ? FitFormat : null;
        Write(text, 2, layer.Channels, format);
        if (layer.Table is { } table)
        {
            Line(text, 2, $"table");
            Write(text, 3, table.Columns, format);
        }
    }

    private static void Write(StringBuilder text, int depth, ImmutableArray<PreparedColumn> columns, string? format)
    {
        foreach (var column in columns)
        {
            Line(text, depth, column switch
            {
                PreparedColumn<int> typed => Describe(typed, format),
                PreparedColumn<long> typed => Describe(typed, format),
                PreparedColumn<decimal> typed => Describe(typed, format),
                PreparedColumn<double> typed => Describe(typed, format),
                PreparedColumn<NaInt<int>> typed => Describe(typed, format),
                _ => throw new NotSupportedException($"Add {column.GetType()} to the emitter."),
            });
        }
    }

    private static string Describe(PreparedScale scale)
    {
        var kind = scale.Kind switch
        {
            ScaleKind.Linear => "linear",
            _ => throw new NotSupportedException($"{scale.Kind}"),
        };
        var limits = scale.Domain is { } domain ? $"from {domain.Start} to {domain.End}" : "with no limits";
        return $"{kind} {limits}{Quote(", ", scale.Title)}";
    }

    private static string Describe(SourceMap source)
    {
        return source switch
        {
            RowSource => "the caller's rows",
            FitSource { Fit: var fit } =>
                $"a fit with intercept {Round(fit.Intercept)} and slope {Round(fit.Slope)}, input rows unknown",
            _ => throw new NotSupportedException($"{source}"),
        };

        static string Round(double value)
        {
            return value.ToString(FitFormat, CultureInfo.InvariantCulture);
        }
    }

    private static string Describe<T>(PreparedColumn<T> column, string? format)
        where T : IFormattable
    {
        var type = typeof(T) == typeof(NaInt<int>) ? "NaInt<Int32>" : typeof(T).Name;
        format = typeof(T) == typeof(double) ? format : null;
        var values = column.Values.Values.Select((value, row) =>
            column.Values.IsValid(row) ? value.ToString(format, CultureInfo.InvariantCulture) : "missing");
        return $"{column.Name} ({type}{Quote(", named ", column.Values.Name)}): {string.Join(", ", values)}".TrimEnd();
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
