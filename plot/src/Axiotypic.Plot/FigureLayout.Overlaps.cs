// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    /// <summary>The number of overlaps to report for each panel. One more warning says that there are others.</summary>
    internal const int MostOverlaps = 10;

    /// <summary>Warns about labels of text layers that cover one another or the label of a tick.</summary>
    /// <remarks>
    /// The caller chose the places, so every label stays there. The order of the warnings is that of the layers and their rows. Each
    /// names the later label of a pair, and then the earlier one or the tick.
    /// </remarks>
    private void CheckOverlaps(
        Dictionary<string, ImmutableArray<PlacedLabel>> texts, ImmutableArray<PlacedLabel> labels,
        ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        var all = new List<(string? Layer, string Channel, PlacedLabel Placed)>();
        foreach (var layer in _panel.Layers)
        {
            if (texts.TryGetValue(layer.Key, out var own))
            {
                all.AddRange(own.Select(label => ((string?)layer.Key, TextSource.Channel, label)));
            }
        }

        var movable = all.Count;
        if (movable == 0)
        {
            return;
        }

        // The ticks of x come before those of y, and each axis lists them by value.
        all.AddRange(labels.Where(label => label.Role is LabelRole.XTick or LabelRole.YTick)
            .Select(label => ((string?)null, label.Role == LabelRole.XTick ? "x" : "y", label)));

        RectD[] boxes = [.. all.Select(item => item.Placed.Box)];
        var pairs = LabelOverlaps.Find(boxes, movable, MostOverlaps + 1, cancellationToken);
        foreach (var (first, second) in pairs.Take(MostOverlaps))
        {
            var (layer, channel, label) = all[first];
            var (otherLayer, otherChannel, other) = all[second];
            var place = otherLayer is null
                ? $"the tick label '{MessageText.Describe(other.Text)}' of the {otherChannel} axis"
                : $"the label '{MessageText.Describe(other.Text)}' in row {other.Row} of "
                    + (otherLayer == layer ? "the same layer" : $"layer '{MessageText.Describe(otherLayer)}'");
            problems.Add(new(
                PlotDiagnosticCode.OverlappingLabels,
                $"The label '{MessageText.Describe(label.Text)}' in row {label.Row} of layer '{MessageText.Describe(layer!)}' overlaps {place}. Use another placement, smaller text or a larger page.",
                _panel.Key, layer, channel, label.Row)
            {
                Label = label.Text,
                Overlapped = new(other.Text, otherChannel, otherLayer, other.Row),
            });
        }

        if (pairs.Length > MostOverlaps)
        {
            problems.Add(new(
                PlotDiagnosticCode.OverlappingLabels,
                $"More labels of panel '{_panel.Key}' overlap. Only the first {MostOverlaps} overlaps are listed.",
                _panel.Key, null, TextSource.Channel));
        }
    }
}
