// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    // The room between a level and the ends of its line.
    private const double LevelMargin = 2;

    /// <summary>The lines of a contour layer, with gaps for their labels.</summary>
    private sealed record DrawnContours(Path2D Path, ImmutableArray<PlacedLabel> Labels);

    /// <summary>Labels each contour with its level, or returns null if the text of a level cannot be drawn.</summary>
    /// <remarks>
    /// The limits can cut a contour into several lines, and each gets a label. A line without room for one has no gap. Report all such
    /// lines of a layer together, because a rough surface can have thousands.
    /// </remarks>
    private Dictionary<string, DrawnContours>? PlaceLevels(
        TextMeasurer text, RectD area, PlotScale? x, PlotScale? y, PlotTheme theme, IEnumerable<PlacedLabel> taken,
        ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        var drawn = new Dictionary<string, DrawnContours>(StringComparer.Ordinal);
        var layers = new List<(PreparedLayer Layer, List<(LabeledLine Line, double Level, string Name)> Lines)>();
        var room = new LabelRoom(area);
        var valid = true;
        var widest = 0.0;
        foreach (var layer in _panel.Layers)
        {
            if (layer.Source is not ContourSource source || PanelPainter.Color(layer, theme).A == 0)
            {
                continue;
            }

            var lines = new List<(LabeledLine Line, double Level, string Name)>();
            ImmutableArray<string> names = default;
            var index = 0;
            foreach (var line in source.Lines)
            {
                foreach (var part in FindParts(layer, line.Points, x!, y!, cancellationToken))
                {
                    if (names.IsDefault)
                    {
                        // Only strokes that reach the plot area need room around labels.
                        widest = Math.Max(widest, PanelPainter.LineWidth(layer));
                        names = _ticks.Localize(ContourLevels.Write(source.Levels));
                    }

                    // The tracer visits levels in order. Skip any without a visible line and
                    // measure the others before placement so that all labels have the same height.
                    if (lines.Count == 0 || lines[^1].Level != line.Level)
                    {
                        while (source.Levels[index] < line.Level)
                        {
                            index++;
                        }

                        _ = text.Measure(names[index]);
                    }

                    room.Add(part);
                    lines.Add((part, line.Level, names[index]));
                }
            }

            layers.Add((layer, lines));
        }

        // The caller placed these, so they come first.
        foreach (var label in taken)
        {
            room.Add(label.Box);
        }

        // The round end of a line goes into the gap by half its width.
        var margin = LevelMargin + (widest / 2);
        foreach (var (layer, lines) in layers)
        {
            var path = new PathBuilder();
            var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
            var unlabeled = new List<double>();
            foreach (var (line, level, name) in lines)
            {
                var found = room.TryTake(line, new(text.Measure(name), text.Ascent + text.Descent), margin, cancellationToken);
                line.AddTo(path, found?.Hidden);
                if (found is { } place)
                {
                    labels.Add(new(LabelRole.Level, name, new(place.Box.X, place.Box.Y + text.Ascent), place.Box));
                }
                else if (line.Length > 0)
                {
                    // Without a length it only touches a limit, which shows as a dot.
                    unlabeled.Add(level);
                }
            }

            // A label without room is not drawn, so it cannot stop the layout.
            foreach (var name in labels.Select(label => label.Text).Distinct(StringComparer.Ordinal))
            {
                valid &= text.Check(name, _panel.Key, TextSource.Channel, problems, layer.Key);
            }

            if (unlabeled.Count > 0)
            {
                problems.Add(new(
                    PlotDiagnosticCode.NotEnoughSpace,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"No room to label {unlabeled.Count:N0} {(unlabeled.Count == 1 ? "line" : "lines")} of layer '{MessageText.Describe(layer.Key)}', at {PreparedFigure.DescribeLevels([.. unlabeled.Distinct()], CultureInfo.InvariantCulture)}. Use a larger page, smaller text or fewer levels."),
                    _panel.Key, layer.Key, TextSource.Channel));
            }

            drawn.Add(layer.Key, new(path.Build(), labels.DrainToImmutable()));
        }

        return valid ? drawn : null;
    }

    /// <summary>Finds the parts of one contour that are inside the limits.</summary>
    private static List<LabeledLine> FindParts(
        PreparedLayer layer, RowRun rows, PlotScale x, PlotScale y, CancellationToken cancellationToken)
    {
        var path = PanelPainter.MakeLine(layer, [rows], x, y, cancellationToken);
        var parts = new List<List<PointD>>();
        for (var i = 0; i < path.Commands.Length; i++)
        {
            // The path has only these two commands, and each has one point.
            if (path.Commands[i] == PathCommand.Move)
            {
                parts.Add([]);
            }

            parts[^1].Add(path.Points[i]);
        }

        // A line that returns to its start can have that point inside the limits and another part outside. It goes on through the point.
        var returns = parts.Count > 0 && parts[0][0] == parts[^1][^1] && ReadsTheSame(0) && ReadsTheSame(1);
        if (returns && parts.Count > 1)
        {
            parts[^1].AddRange(parts[0].Skip(1));
            parts.RemoveAt(0);
            returns = false;
        }

        return [.. parts.Select(points => new LabeledLine([.. points], returns))];

        bool ReadsTheSame(int channel)
        {
            var column = layer.Channels[channel];
            return column.ReadExact(rows.Start) == column.ReadExact(rows.Start + rows.Length - 1);
        }
    }
}
