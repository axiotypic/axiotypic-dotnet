// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    /// <summary>The distance from a position to the nearest edge of its label, unless the caller chooses another.</summary>
    internal const double DefaultTextDistance = 6;

    /// <summary>Finds the places of the labels in each text layer, or returns null if one cannot be drawn or leaves the page.</summary>
    /// <remarks>
    /// Text layers have a line height of their own. A tall letter in a label would otherwise move the ticks and the axes, although the
    /// layout keeps no room for these labels.
    /// </remarks>
    private Dictionary<string, ImmutableArray<PlacedLabel>>? PlaceTexts(
        TextMeasurer text, PlotScale? x, PlotScale? y, ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        var visible = new List<(PreparedLayer Layer, List<(int Row, string Label, PointD Position)> Rows)>();
        var valid = true;
        foreach (var layer in _panel.Layers)
        {
            if (layer.Source is not TextSource source)
            {
                continue;
            }

            var rows = new List<(int Row, string Label, PointD Position)>();
            foreach (var run in layer.Runs)
            {
                for (var row = run.Start; row < run.Start + run.Length; row++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (x!.Place(layer.Channels[0], row, out var across) == 0 && y!.Place(layer.Channels[1], row, out var down) == 0)
                    {
                        var label = source.Labels.Values[row];
                        valid &= text.Check(label, _panel.Key, TextSource.Channel, problems, layer.Key, row);
                        rows.Add((row, label, new(across, down)));
                    }
                }
            }

            visible.Add((layer, rows));
        }

        if (!valid)
        {
            return null;
        }

        // Every label is measured now, so they all get the same height and labels side by side have one baseline.
        var placed = new Dictionary<string, ImmutableArray<PlacedLabel>>(StringComparer.Ordinal);
        foreach (var (layer, rows) in visible)
        {
            var labels = ImmutableArray.CreateBuilder<PlacedLabel>(rows.Count);
            foreach (var (row, label, position) in rows)
            {
                var box = PlaceText(layer.Style, position, new(text.Measure(label), text.Ascent + text.Descent));
                labels.Add(new(LabelRole.Text, label, new(box.X, box.Y + text.Ascent), box));
                if (DescribeOverhang(box) is { } overhang)
                {
                    valid = false;
                    problems.Add(new(
                        PlotDiagnosticCode.NotEnoughSpace,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The label '{MessageText.Describe(label)}' in row {row} of layer '{MessageText.Describe(layer.Key)}' goes {overhang} edge of the {_place} of {_size.Width:G6} by {_size.Height:G6}. Use a larger page, smaller text, another placement or a wider axis margin."),
                        _panel.Key, layer.Key, TextSource.Channel, row));
                }
            }

            placed.Add(layer.Key, labels.MoveToImmutable());
        }

        return valid ? placed : null;
    }

    private static RectD PlaceText(LayerStyle style, PointD position, SizeD size)
    {
        var distance = style.TextDistance ?? DefaultTextDistance;
        var (left, top) = (position.X - (size.Width / 2), position.Y - (size.Height / 2));
        (left, top) = (style.TextPlacement ?? TextPlacement.Above) switch
        {
            TextPlacement.Above => (left, position.Y - distance - size.Height),
            TextPlacement.Below => (left, position.Y + distance),
            TextPlacement.Left => (position.X - distance - size.Width, top),
            TextPlacement.Right => (position.X + distance, top),
            _ => (left, top),
        };
        return new(left, top, size.Width, size.Height);
    }

    /// <summary>Says how far a label goes past the edge that it crosses most, or returns null if it stays inside.</summary>
    private string? DescribeOverhang(RectD box)
    {
        var (past, edge) = new[]
        {
            (Past: -box.X, Edge: "left"),
            (Past: -box.Y, Edge: "top"),
            (Past: box.Right - _size.Width, Edge: "right"),
            (Past: box.Bottom - _size.Height, Edge: "bottom"),
        }.MaxBy(side => side.Past);
        return past <= Slack
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{Math.Ceiling(past):G6} {(past > 1 ? "units" : "unit")} past the {edge}");
    }
}
