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
    private const double TextArrowLength = 6;
    private const double TextArrowWidth = 4;

    /// <summary>Finds the places of the labels in each text layer, or returns null if one cannot be drawn or leaves the page.</summary>
    /// <remarks>
    /// Text layers have a line height of their own. A tall letter in a label would otherwise move the ticks and the axes, although the
    /// layout keeps no room for these labels. A layer that the painter leaves out needs no place, so its labels cannot stop the layout.
    /// </remarks>
    private Dictionary<string, ImmutableArray<PlacedLabel>>? PlaceTexts(
        TextMeasurer text, PlotScale? x, PlotScale? y, PlotTheme theme, ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        var visible = new List<(PreparedLayer Layer, List<(int Row, string Label, PointD Position)> Rows)>();
        var valid = true;
        foreach (var layer in _panel.Layers)
        {
            if (layer.Source is not TextSource source || PanelPainter.Color(layer, theme).A == 0)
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
                        if (text.Check(label, _panel.Key, TextSource.Channel, problems, layer.Key, row))
                        {
                            rows.Add((row, label, new(across, down)));
                        }
                        else
                        {
                            // Go on, so that one call reports every label that cannot be drawn or leaves the page.
                            valid = false;
                        }
                    }
                }
            }

            visible.Add((layer, rows));
        }

        // Every label is measured now, so they all get the same height and labels side by side have one baseline.
        var placed = new Dictionary<string, ImmutableArray<PlacedLabel>>(StringComparer.Ordinal);
        foreach (var (layer, rows) in visible)
        {
            var labels = ImmutableArray.CreateBuilder<PlacedLabel>(rows.Count);
            foreach (var (row, label, position) in rows)
            {
                var box = PlaceText(layer.Style, position, new(text.Measure(label), text.Ascent + text.Descent));
                var placedLabel = new PlacedLabel(LabelRole.Text, label, new(box.X, box.Y + text.Ascent), box) { Row = row };
                var connector = layer.Style.TextConnector is not null and not TextConnector.None
                    ? PlaceConnector(box, position, layer.Style.TextConnector == TextConnector.Arrow)
                    : null;
                if (connector is { } path)
                {
                    placedLabel = placedLabel with { Connector = path };
                }
                else if (layer.Style.TextConnector is TextConnector.Line or TextConnector.Arrow)
                {
                    var reason = ConnectorStart(box, position) == position
                        ? "the label covers its position"
                        : "there is too little room for the arrowhead";
                    problems.Add(new(
                        PlotDiagnosticCode.OmittedConnector,
                        $"The connector for label '{MessageText.Describe(label)}' in row {row} of layer '{MessageText.Describe(layer.Key)}' is omitted because {reason}.",
                        _panel.Key, layer.Key, TextSource.Channel, row)
                    { Label = label });
                }

                labels.Add(placedLabel);
                if (DescribeOverhang(box) is { } overhang)
                {
                    valid = false;
                    problems.Add(new(
                        PlotDiagnosticCode.NotEnoughSpace,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The label '{MessageText.Describe(label)}' in row {row} of layer '{MessageText.Describe(layer.Key)}' goes {overhang} edge of the {Beside} of {_size.Width:G6} by {_size.Height:G6}. Use another placement, smaller text, a wider axis margin or wider fixed limits."),
                        _panel.Key, layer.Key, TextSource.Channel, row));
                }
            }

            placed.Add(layer.Key, labels.MoveToImmutable());
        }

        return valid ? placed : null;
    }

    private static PlacedConnector? PlaceConnector(RectD box, PointD position, bool arrow)
    {
        var start = ConnectorStart(box, position);
        var length = double.Hypot(position.X - start.X, position.Y - start.Y);
        return length == 0 || (arrow && length + Slack < TextArrowLength) ? null : new(start, position, arrow);
    }

    private static PointD ConnectorStart(RectD box, PointD position) =>
        new(Math.Clamp(position.X, box.X, box.Right), Math.Clamp(position.Y, box.Y, box.Bottom));

    internal static void DrawTextConnector(PictureBuilder picture, PlacedConnector connector, Rgba32 color)
    {
        if (connector.HasArrow && TextArrowHead(connector) is { } arrow)
        {
            picture.DrawLine(connector.Start, arrow.Base, new(color, 1));
            var head = new PathBuilder();
            head.MoveTo(connector.Tip);
            head.LineTo(arrow.Left);
            head.LineTo(arrow.Right);
            head.Close();
            picture.FillPath(head.Build(), color);
        }
        else
        {
            picture.DrawLine(connector.Start, connector.Tip, new(color, 1));
        }
    }

    internal static (PointD Base, PointD Left, PointD Right)? TextArrowHead(PlacedConnector connector)
    {
        var (dx, dy) = (connector.Tip.X - connector.Start.X, connector.Tip.Y - connector.Start.Y);
        var length = double.Hypot(dx, dy);
        if (!connector.HasArrow || length + Slack < TextArrowLength)
        {
            return null;
        }

        var (ux, uy) = (dx / length, dy / length);
        var basePoint = new PointD(connector.Tip.X - (TextArrowLength * ux), connector.Tip.Y - (TextArrowLength * uy));
        var (nx, ny) = (-uy * TextArrowWidth / 2, ux * TextArrowWidth / 2);
        return (basePoint, new(basePoint.X + nx, basePoint.Y + ny), new(basePoint.X - nx, basePoint.Y - ny));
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
