// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A legend with its entries in rows and columns, read across and then down.</summary>
/// <remarks>
/// <para>
/// A choice has a number of columns and the most lines that an entry can have. Each column is as wide as its widest entry. An entry
/// takes the fewest lines that fit its column. The size of a choice therefore does not depend on the page, and a larger page allows
/// every choice that a smaller one does. The one exception is a single column below the plot. It uses the width of the page, so a
/// wider page can only make it lower.
/// </para>
/// <para>
/// A legend prefers entries on one line. It breaks them when they do not fit, or when the legend would take more than half of the
/// page from the plot. Below the plot it prefers the fewest rows, and beside it the fewest columns. A compact legend takes the
/// least that it can from the plot.
/// </para>
/// </remarks>
internal sealed class LegendLayout
{
    private const double ColumnGap = 2 * FigureLayout.Padding;
    private const double Gap = FigureLayout.Gap;

    private readonly TextMeasurer _text;
    private readonly ImmutableArray<Item> _items;
    private readonly double _lineHeight;
    private readonly double _rowHeight;
    private readonly double _sampleWidth;

    private LegendLayout(
        TextMeasurer text, ImmutableArray<Item> items, double width, double height, double lineHeight, double rowHeight, double sampleWidth)
    {
        _text = text;
        _items = items;
        Width = width;
        Height = height;
        _lineHeight = lineHeight;
        _rowHeight = rowHeight;
        _sampleWidth = sampleWidth;
    }

    public bool IsEmpty => _items.IsEmpty;

    /// <summary>Gets the width of the columns and the gaps between them.</summary>
    public double Width { get; }

    /// <summary>Gets the height of the rows with a gap for each.</summary>
    public double Height { get; }

    /// <summary>Gets the entries that are too wide for the page, even on several lines.</summary>
    public ImmutableArray<(LegendEntry Entry, TitleLines Lines)> TooWide { get; private init; } = [];

    /// <summary>Gets the width that the page leaves for the text of an entry.</summary>
    public double TextRoom { get; private init; }

    /// <summary>Gets whether a legend beside the plot is higher than its room.</summary>
    public bool IsTooHigh { get; private init; }

    /// <summary>Arranges the entries.</summary>
    /// <param name="entries">The entries, which all have titles.</param>
    /// <param name="request">Where the legend goes and whether it must be small.</param>
    /// <param name="room">The room for the legend and the plot together. It is negative when the page is smaller than its edges.</param>
    /// <param name="text">Measures the titles.</param>
    public static LegendLayout Arrange(ImmutableArray<LegendEntry> entries, LegendRequest request, (double Width, double Height) room, TextMeasurer text)
    {
        if (entries.IsEmpty)
        {
            return new(text, [], 0, 0, 0, 0, 0);
        }

        var sampleWidth = entries.Max(entry => entry.MinimumWidth);
        var textRoom = room.Width - sampleWidth - Gap;
        var broken = entries.Select(entry => (Entry: entry, Lines: TitleLines.Break(entry.Layer.Title, textRoom, text))).ToArray();
        ImmutableArray<(LegendEntry Entry, TitleLines Lines)> tooWide = [.. broken.Where(item => !item.Lines.Fits)];

        var options = broken.Select(item => item.Lines.ListShortest(item.Entry.Layer.Title!, text)).ToArray();
        var lineHeight = text.Ascent + text.Descent;
        var rowHeight = Math.Max(lineHeight, entries.Max(entry => entry.MinimumHeight));
        var table = new Table(options, sampleWidth + Gap, lineHeight, rowHeight);
        var (choice, fits) = Choose(table, request, room);
        return new(text, table.Place(entries, choice), choice.Width, choice.Height, lineHeight, rowHeight, sampleWidth)
        {
            TooWide = tooWide,
            TextRoom = textRoom,
            IsTooHigh = !fits,
        };
    }

    /// <summary>Lists the lines of every entry. The legend starts at this point.</summary>
    public IEnumerable<PlacedLabel> PlaceLabels(PointD origin)
    {
        foreach (var item in _items)
        {
            var left = origin.X + item.Left + _sampleWidth + Gap;
            for (var i = 0; i < item.Lines.Length; i++)
            {
                var top = FirstLine(origin, item) + (i * _lineHeight);
                yield return new(
                    LabelRole.Legend, item.Lines[i], new(left, top + _text.Ascent), new(left, top, _text.Measure(item.Lines[i]), _lineHeight));
            }
        }
    }

    /// <summary>Draws the sample of each entry beside its first line.</summary>
    public void DrawSamples(PictureBuilder builder, FigureStyle style, PointD origin)
    {
        foreach (var item in _items)
        {
            PanelPainter.Sample(builder, item.Entry, style, new(origin.X + item.Left, FirstLine(origin, item), _sampleWidth, _lineHeight));
        }
    }

    private double FirstLine(PointD origin, Item item) => origin.Y + item.Top + ((_rowHeight - _lineHeight) / 2);

    /// <summary>Finds the arrangement to draw. If none fits beside the plot, returns the lowest and false.</summary>
    private static (Choice Choice, bool Fits) Choose(Table table, LegendRequest request, (double Width, double Height) room)
    {
        var below = request.Placement == LegendPlacement.Below;
        Choice? least = null;
        Choice? lowest = null;
        for (var breaks = 0; breaks < TitleLines.MaxChoices; breaks++)
        {
            Choice? best = null;
            var most = table.FindMostColumns(breaks, room.Width);
            for (var i = 0; i < most; i++)
            {
                // Of two legends with the same height, the one with more columns comes first.
                var choice = table.Measure(below ? most - i : i + 1, breaks, below ? room.Width : 0);

                // An entry that is too wide has its own message, so the last choice can be wider than the page.
                if (!(choice.Width <= room.Width) && (choice.Columns > 1 || breaks < TitleLines.MaxChoices - 1))
                {
                    continue;
                }

                lowest = lowest is null || choice.Height < lowest.Height ? choice : lowest;
                if (!below && !(choice.Height - Gap <= room.Height))
                {
                    continue;
                }

                least = least is null || Depth(choice) < Depth(least) ? choice : least;
                if (Depth(choice) <= (below ? room.Height : room.Width) / 2 && (best is null || (below && choice.Height < best.Height)))
                {
                    best = choice;
                }
            }

            if (!request.Compact && best is not null)
            {
                return (best, true);
            }
        }

        return (least ?? lowest!, least is not null);

        double Depth(Choice choice) => below ? choice.Height : choice.Width;
    }

    /// <summary>An entry with the place of its row and column in the legend.</summary>
    private sealed record Item(LegendEntry Entry, ImmutableArray<string> Lines, double Left, double Top);

    private sealed record Choice(int Columns, double[] TextWidths, double Width, double Height);

    /// <summary>Measures the legend for a number of columns.</summary>
    /// <param name="options">The choices for each entry. See <see cref="TitleLines.ListShortest"/>.</param>
    /// <param name="before">The width of a sample and the gap after it.</param>
    /// <param name="lineHeight">The height of a line.</param>
    /// <param name="rowHeight">The height of a row in which each entry has one line.</param>
    private sealed class Table(ImmutableArray<LineChoice>[] options, double before, double lineHeight, double rowHeight)
    {
        /// <summary>Returns the most columns for which the first row fits, and at least one.</summary>
        public int FindMostColumns(int breaks, double room)
        {
            var width = 0.0;
            for (var i = 0; i < options.Length; i++)
            {
                width += (i == 0 ? 0 : ColumnGap) + before + Shortest(i, breaks);
                if (!(width <= room))
                {
                    return Math.Max(1, i);
                }
            }

            return options.Length;
        }

        /// <summary>Measures a choice. A single column takes as much of the spare width as helps an entry to use fewer lines.</summary>
        public Choice Measure(int columns, int breaks, double spare)
        {
            var widths = new double[columns];
            for (var i = 0; i < options.Length; i++)
            {
                widths[i % columns] = Math.Max(widths[i % columns], Shortest(i, breaks));
            }

            if (columns == 1)
            {
                widths[0] = options.SelectMany(entry => entry).Select(option => option.Length)
                    .Where(length => before + length <= spare).Append(widths[0]).Max();
            }

            var height = 0.0;
            for (var start = 0; start < options.Length; start += columns)
            {
                height += RowHeight(start, widths) + Gap;
            }

            return new(columns, widths, widths.Sum() + (columns * before) + ((columns - 1) * ColumnGap), height);
        }

        public ImmutableArray<Item> Place(ImmutableArray<LegendEntry> entries, Choice choice)
        {
            var items = ImmutableArray.CreateBuilder<Item>(entries.Length);
            var top = 0.0;
            for (var start = 0; start < entries.Length; start += choice.Columns)
            {
                var left = 0.0;
                for (var i = start; i < Math.Min(start + choice.Columns, entries.Length); i++)
                {
                    var width = choice.TextWidths[i - start];
                    items.Add(new(entries[i], LinesFor(i, width), left, top));
                    left += before + width + ColumnGap;
                }

                top += RowHeight(start, choice.TextWidths) + Gap;
            }

            return items.MoveToImmutable();
        }

        private double RowHeight(int start, double[] widths)
        {
            var most = 1;
            for (var i = start; i < Math.Min(start + widths.Length, options.Length); i++)
            {
                most = Math.Max(most, LinesFor(i, widths[i - start]).Length);
            }

            return rowHeight + ((most - 1) * lineHeight);
        }

        private double Shortest(int entry, int breaks) => options[entry][Math.Min(breaks, options[entry].Length - 1)].Length;

        /// <summary>Returns the fewest lines that fit a column. The column is at least as wide as one of the choices.</summary>
        private ImmutableArray<string> LinesFor(int entry, double width)
        {
            foreach (var option in options[entry])
            {
                if (option.Length <= width)
                {
                    return option.Lines;
                }
            }

            return options[entry][^1].Lines;
        }
    }
}

/// <summary>Where a legend goes, and whether it takes as little as it can from the plot.</summary>
internal readonly record struct LegendRequest(LegendPlacement Placement, bool Compact);
