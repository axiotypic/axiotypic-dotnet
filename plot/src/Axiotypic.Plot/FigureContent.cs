// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Plot;

/// <summary>Describes figures for the writers of Axiotypic.Content, and writes the text for ToString.</summary>
internal static class FigureContent
{
    // An infinite value in every row would otherwise make the text as long as the data.
    private const int MaxListed = 10;

    /// <summary>Describes a figure as an image. Only a writer that asks for the image lays the figure out.</summary>
    public static RichContent Describe(PreparedFigure figure, ContentOptions options, Func<PreparedFigure, PlotLayout> layout) =>
        RichContent.Create(Image(
            figure.Title,
            figure.Description ?? figure.Summary,
            stream => layout(figure).WriteSvg(stream),
            Tables(figure, options)));

    public static ImageBlock Image(string? title, string description, Action<Stream> write, RichContent data) =>
        new(description, ImageSource.Svg(write))
        {
            Title = string.IsNullOrWhiteSpace(title) ? null : title,
            Data = data,
        };

    /// <summary>Gives the text that a writer of plain text shows for the image, with a list below it if there is one.</summary>
    /// <remarks>
    /// This names no image. Every program that makes a figure keeps its ToString, so a trimmed program would otherwise keep the
    /// default fonts too.
    /// </remarks>
    public static string Text(string? title, string description, params RichText[] items)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new TextContentWriter(output))
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                writer.WriteLine(RichText.FromString(title));
            }

            // A RichText keeps to one line, as the description of an image does.
            writer.WriteLine(RichText.FromString(description));
            writer.WriteBlock(new ListBlock(ListKind.Bulleted, items));
        }

        return output.ToString();
    }

    /// <summary>Gives the problems of a figure that cannot be drawn.</summary>
    public static string Text(string? title, ImmutableArray<PlotDiagnostic> problems)
    {
        if (problems.Length == 1)
        {
            return Text(title, problems[0].Message);
        }

        var items = problems.Take(MaxListed).Select(problem => RichText.FromString(problem.Message));
        if (problems.Length > MaxListed)
        {
            items = items.Append(string.Create(CultureInfo.InvariantCulture, $"{problems.Length - MaxListed} more."));
        }

        return Text(title, string.Create(CultureInfo.InvariantCulture, $"The figure has {problems.Length} problems."), [.. items]);
    }

    /// <summary>Gives the tables behind the layers that have one, in panel and paint order.</summary>
    private static RichContent Tables(PreparedFigure figure, ContentOptions options)
    {
        var tables = new List<Block>();
        foreach (var panel in figure.Panels)
        {
            foreach (var layer in panel.Layers)
            {
                // A histogram with no observation within its edges has no columns.
                if (layer.Table is not { Columns.IsEmpty: false } table)
                {
                    continue;
                }

                var name = string.IsNullOrWhiteSpace(layer.Title) ? layer.Key : layer.Title;
                if (figure.Shape != GridShape.Single)
                {
                    name = $"{panel.Key}, {name}";
                }

                tables.Add(Table(options, name, table, layer.Source));
                if (table.OutlierRows.Any(rows => !rows.IsEmpty))
                {
                    tables.Add(Outliers(options, name, layer));
                }
            }
        }

        return RichContent.Create([.. tables]);
    }

    private static TableBlock Table(ContentOptions options, string name, PreparedTable table, SourceMap source)
    {
        // A cell with every outlier of a box could be as long as the data, so it gives their number. Their own table follows.
        var columns = table.Columns.Select(column => column.Name == PreparedTable.Outliers
            ? new ContentColumn<int>(column.Name, row => table.OutlierRows[row].Length)
            : new ContentColumn<int>(column.Name, column.Display)
            {
                Alignment = column.IsNumeric && !column.IsCategory ? CellAlignment.End : null,
            });

        var notes = ImmutableArray.CreateBuilder<RichText>();
        if (table.Interval is { } interval)
        {
            notes.Add(options.Text($"The limits give a {PreparedFigure.DescribeInterval(interval)}, level {interval.Level:R}."));
        }

        var omitted = table.OmittedRows.Length;
        if (source is not FunctionSource)
        {
            Note(omitted, "with a missing value");
        }
        else if (omitted > 0)
        {
            // The table of a sampled function keeps these rows, as NaN.
            notes.Add(options.Text($"The function has no finite value in {omitted:N0} {(omitted == 1 ? "row" : "rows")}."));
        }

        Note(table.UnderflowRows.Length, "below the first edge");
        Note(table.OverflowRows.Length, "above the last edge");
        return Limited(options, name, table.Columns[0].Length, [.. columns], notes.ToImmutable());

        void Note(int count, string place)
        {
            if (count > 0)
            {
                notes.Add(options.Text($"Leaves out {count:N0} {(count == 1 ? "observation" : "observations")} {place}."));
            }
        }
    }

    private static TableBlock Outliers(ContentOptions options, string name, PreparedLayer layer)
    {
        var table = layer.Table!;
        var category = table.Columns[0];
        var values = layer.Channels[1];

        // In the channels of a box plot, the outliers of a box come after its five positions.
        var points = new List<(int Box, int Row, int Place)>();
        for (var box = 0; box < table.OutlierRows.Length; box++)
        {
            var first = layer.Runs[box].Start + BoxPositions;
            points.AddRange(table.OutlierRows[box].Select((row, index) => (box, row, first + index)));
        }

        return Limited(options, $"{name}, {PreparedTable.Outliers}", points.Count,
            [
                new(category.Name, point => category.Display(points[point].Box)),
                new("row", point => points[point].Row),
                new("value", point => values.Display(points[point].Place)) { Alignment = CellAlignment.End },
            ],
            []);
    }

    private const int BoxPositions = 5;

    /// <summary>Makes a table of the first and last rows, up to the limit in the options.</summary>
    private static TableBlock Limited(
        ContentOptions options, string title, int count, ContentColumn<int>[] columns, ImmutableArray<RichText> notes)
    {
        var shown = Math.Min(count, options.MaxRows ?? count);
        var last = shown / 2;
        var first = shown - last;
        return new(TableBlock.Create(options, [.. Enumerable.Range(0, first), .. Enumerable.Range(count - last, last)], columns))
        {
            Title = title,
            Notes = notes,
            Omitted = shown < count ? new(first, count - shown) : null,
        };
    }
}
