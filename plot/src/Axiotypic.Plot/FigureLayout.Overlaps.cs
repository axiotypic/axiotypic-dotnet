// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    private const int MaxOverlaps = 10;

    /// <summary>Warns about each label of a text layer that covers an earlier one or another text of the panel.</summary>
    /// <remarks>
    /// The labels come in layer order and then in row order. For each one, the earlier labels come first, then the ticks, the titles and
    /// the legend. After ten overlaps, one more warning says that there are others, and the search ends.
    /// </remarks>
    /// <param name="texts">The labels of the text layers, in paint order.</param>
    /// <param name="labels">The other texts of the panel.</param>
    /// <param name="problems">Where to add the warnings.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    private void CheckOverlaps(
        ImmutableArray<PlacedText> texts, ImmutableArray<PlacedLabel> labels, ImmutableArray<PlotDiagnostic>.Builder problems,
        CancellationToken cancellationToken)
    {
        if (texts.IsEmpty)
        {
            return;
        }

        // A sort keeps the order of the ticks, which is that of their values.
        PlacedLabel[] others = [.. labels.OrderBy(label => label.Role switch
        {
            LabelRole.XTick => 0,
            LabelRole.YTick => 1,
            LabelRole.XTitle => 2,
            LabelRole.YTitle => 3,
            LabelRole.FigureTitle => 4,
            _ => 5,
        })];
        var height = Math.Max(texts[0].Label.Box.Height, _size.Height / 1000);
        var (earlier, fixedTexts) = (new BoxIndex(height), new BoxIndex(height));
        foreach (var label in others)
        {
            fixedTexts.Add(label.Box);
        }

        var count = 0;
        foreach (var text in texts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var box = text.Label.Box;
            foreach (var i in earlier.Find(box))
            {
                var other = texts[i];
                if (!Report(text, "label", $"the label {Quote(other.Label)} in row {other.Row} of layer '{MessageText.Describe(other.Layer)}'", other))
                {
                    return;
                }
            }

            foreach (var i in fixedTexts.Find(box))
            {
                var (channel, name) = others[i].Role switch
                {
                    LabelRole.XTick => ("x", "the tick label"),
                    LabelRole.YTick => ("y", "the tick label"),
                    LabelRole.XTitle => ("x", "the title"),
                    LabelRole.YTitle => ("y", "the title"),
                    LabelRole.FigureTitle => (null, "the title of the figure"),
                    _ => ("legend", "the legend entry"),
                };
                var place = channel is "x" or "y" ? $" of the {channel} axis" : "";
                if (!Report(text, channel, $"{name} {Quote(others[i])}{place}", null))
                {
                    return;
                }
            }

            earlier.Add(box);
        }

        bool Report(PlacedText text, string? channel, string what, PlacedText? other)
        {
            if (count++ == MaxOverlaps)
            {
                problems.Add(new(
                    PlotDiagnosticCode.OverlappingLabels,
                    string.Create(CultureInfo.InvariantCulture, $"More than {MaxOverlaps} labels overlap in panel '{_panel.Key}'. The others are not listed."),
                    _panel.Key));
                return false;
            }

            problems.Add(new(
                PlotDiagnosticCode.OverlappingLabels,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The label {Quote(text.Label)} in row {text.Row} of layer '{MessageText.Describe(text.Layer)}' overlaps {what}. Use another placement for one of them, a larger page or smaller text."),
                _panel.Key, text.Layer, channel, text.Row)
            {
                OtherLayer = other?.Layer,
                OtherRow = other?.Row,
            });
            return true;
        }

        static string Quote(PlacedLabel label) => $"'{MessageText.Describe(label.Text)}'";
    }

    /// <summary>A label of a text layer with its source.</summary>
    private sealed record PlacedText(string Layer, int Row, PlacedLabel Label);

    /// <summary>Finds the boxes that overlap another one, without a look at each of them.</summary>
    /// <remarks>
    /// It keeps the boxes in strips across the page. Boxes in one strip that do not overlap lie beside each other, so few fit in it. The
    /// caller stops after some overlaps, and then no strip can hold many.
    /// </remarks>
    private sealed class BoxIndex(double height)
    {
        private readonly List<RectD> _boxes = [];
        private readonly Dictionary<int, List<int>> _strips = [];

        public void Add(RectD box)
        {
            // A box without a width covers nothing, and any number of them fit in a strip.
            if (box.Width > Slack)
            {
                var (first, last) = Strips(box);
                for (var strip = first; strip <= last; strip++)
                {
                    (CollectionsMarshal.GetValueRefOrAddDefault(_strips, strip, out _) ??= []).Add(_boxes.Count);
                }
            }

            _boxes.Add(box);
        }

        /// <summary>Returns the numbers of the boxes that overlap this one, in the order in which they were added.</summary>
        public SortedSet<int> Find(RectD box)
        {
            var found = new SortedSet<int>();
            var (first, last) = Strips(box);
            for (var strip = first; strip <= last; strip++)
            {
                if (_strips.TryGetValue(strip, out var candidates))
                {
                    found.UnionWith(candidates.Where(i => Overlaps(_boxes[i], box)));
                }
            }

            return found;
        }

        // Every box is on the page, so the strips have small numbers.
        private (int First, int Last) Strips(RectD box) => ((int)Math.Floor(box.Y / height), (int)Math.Floor(box.Bottom / height));

        // Two texts that only touch do not cover each other.
        private static bool Overlaps(RectD a, RectD b) =>
            Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X) > Slack && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) > Slack;
    }
}
