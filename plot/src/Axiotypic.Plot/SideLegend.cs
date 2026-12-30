// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>A legend at the right. It has one column, and more only if the height runs out.</summary>
internal sealed class SideLegend : SideItem
{
    private const double Gap = 4;
    private const double ColumnGap = 12;

    // Lengths that differ by less than this are equal, as in FigureLayout.
    private const double Slack = 1e-6;

    private readonly ImmutableArray<Row> _rows;
    private readonly double _sampleWidth;
    private readonly double _columnWidth;
    private readonly double _rowHeight;
    private readonly double _ascent;
    private readonly double _lineHeight;
    private readonly string _longest;

    /// <summary>Breaks the entries at spaces and puts them in columns.</summary>
    /// <param name="entries">The entries in order. There is at least one.</param>
    /// <param name="height">The height that a column can have.</param>
    /// <param name="pageWidth">The width of the page or cell. An entry that is far longer is not broken.</param>
    /// <param name="maxLines">The most lines that an entry can take. More lines can make the legend narrower.</param>
    /// <param name="sampleWidth">The width of a sample.</param>
    /// <param name="text">Measures the entries.</param>
    public SideLegend(
        ImmutableArray<LegendEntry> entries, double height, double pageWidth, int maxLines, double sampleWidth, TextMeasurer text)
    {
        var lengths = entries.Select(entry => TitleLines.MeasureNarrowest(entry.Layer.Title!, maxLines, pageWidth, text)).ToArray();
        var textWidth = lengths.Max();
        _longest = entries[Array.IndexOf(lengths, textWidth)].Layer.Title!;
        _sampleWidth = sampleWidth;
        _columnWidth = sampleWidth + Gap + textWidth;
        _ascent = text.Ascent;
        _lineHeight = text.Ascent + text.Descent;
        _rowHeight = Math.Max(_lineHeight, entries.Max(entry => entry.MinimumHeight));

        var rows = ImmutableArray.CreateBuilder<Row>(entries.Length);
        var column = 0;
        var top = 0.0;
        foreach (var entry in entries)
        {
            var lines = TitleLines.BreakToFit(entry.Layer.Title!, textWidth, text);
            var rowHeight = _rowHeight + ((lines.Length - 1) * _lineHeight);
            if (top > 0 && top + rowHeight > height + Slack)
            {
                column++;
                top = 0;
            }

            rows.Add(new(entry, lines, column, top));
            Height = Math.Max(Height, top + rowHeight);
            top += rowHeight + Gap;
        }

        _rows = rows.MoveToImmutable();
        Width = ((column + 1) * _columnWidth) + (column * ColumnGap);

        // Written so that NaN, which huge text can give, does not fit.
        Fits = Height <= height + Slack;
    }

    /// <inheritdoc/>
    public override double Width { get; }

    /// <summary>Gets the height of the tallest column.</summary>
    public double Height { get; }

    /// <summary>Gets whether every entry fits in the height of a column.</summary>
    public bool Fits { get; }

    /// <inheritdoc/>
    public override string Description => $"the legend with the entry '{MessageText.Describe(_longest)}'";

    /// <summary>Gives each line of each entry its place, with the top left corner of the legend at the origin.</summary>
    public IEnumerable<PlacedLabel> PlaceLabels(PointD origin, TextMeasurer text)
    {
        foreach (var row in _rows)
        {
            var left = origin.X + (row.Column * (_columnWidth + ColumnGap)) + _sampleWidth + Gap;
            for (var i = 0; i < row.Lines.Length; i++)
            {
                var top = FirstLine(origin, row) + (i * _lineHeight);
                yield return new(
                    LabelRole.Legend, row.Lines[i], new(left, top + _ascent), new(left, top, text.Measure(row.Lines[i]), _lineHeight));
            }
        }
    }

    /// <summary>Draws the sample of each entry beside its first line.</summary>
    public void DrawSamples(PictureBuilder builder, PointD origin, PlotTheme theme)
    {
        foreach (var row in _rows)
        {
            var left = origin.X + (row.Column * (_columnWidth + ColumnGap));
            PanelPainter.Sample(builder, row.Entry, theme, new(left, FirstLine(origin, row), _sampleWidth, _lineHeight));
        }
    }

    private double FirstLine(PointD origin, Row row) => origin.Y + row.Top + ((_rowHeight - _lineHeight) / 2);

    private sealed record Row(LegendEntry Entry, ImmutableArray<string> Lines, int Column, double Top);
}
