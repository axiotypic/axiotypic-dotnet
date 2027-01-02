// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    // The least room between a number and each side of its cell.
    private const double CellPadding = 2;

    /// <summary>A number in a cell.</summary>
    /// <param name="Label">The text and its place.</param>
    /// <param name="Color">A color that contrasts with the cell.</param>
    /// <param name="Backing">The color to fill behind the number, or null if nothing but heat maps shows through the cell.</param>
    private readonly record struct CellLabel(PlacedLabel Label, Rgba32 Color, Rgba32? Backing);

    /// <summary>Places the number of each cell, or returns null if one that fits cannot be drawn. A heat map without labels gets none.</summary>
    /// <remarks>
    /// A number that does not fit its cell is left out, so it cannot stop the layout. Report all of them in a layer together, because
    /// most cells of a large matrix are too small.
    /// </remarks>
    private Dictionary<string, ImmutableArray<CellLabel>>? PlaceCellLabels(
        TextMeasurer text, PlotScale? x, PlotScale? y, FigureStyle style, ImmutableArray<PlotDiagnostic>.Builder problems,
        CancellationToken cancellationToken)
    {
        var placed = new Dictionary<string, ImmutableArray<CellLabel>>(StringComparer.Ordinal);
        var valid = true;
        foreach (var layer in _panel.Layers)
        {
            if (layer.Source is not HeatMapSource source)
            {
                continue;
            }

            var labels = ImmutableArray.CreateBuilder<CellLabel>();
            if (layer.Style.CellLabels is { } format && !layer.Runs.IsEmpty && PanelPainter.Color(layer, style.Theme).A != 0)
            {
                Place(layer, source, format, labels);
            }

            placed.Add(layer.Key, labels.DrainToImmutable());
        }

        return valid ? placed : null;

        void Place(PreparedLayer layer, HeatMapSource source, TickFormat format, ImmutableArray<CellLabel>.Builder labels)
        {
            var (across, down) = (PanelPainter.FindCells(x!, source.Columns), PanelPainter.FindCells(y!, source.Rows));
            var colors = layer.Colors!;
            var cells = Enumerable.Range(0, source.Columns * source.Rows).Where(colors.Values.IsPresent).ToArray();

            // Do not write and measure a million numbers when not even one digit fits.
            var narrowest = text.Measure("0");
            string[] written = [];
            if (across.Any(cell => Fits(cell, narrowest + (2 * CellPadding))) && down.Any(cell => Fits(cell, text.Ascent + text.Descent)))
            {
                ExactNumber[] numbers = [.. cells.Select(cell => ReadShown(colors.Values, cell))];
                written = format.WriteCells(numbers, text.Culture);
            }

            // Measure every number now, so that all of them get the same height.
            foreach (var label in written)
            {
                _ = text.Measure(label);
            }

            var height = text.Ascent + text.Descent;
            for (var i = 0; i < written.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (row, column) = Math.DivRem(cells[i], source.Columns);
                var width = text.Measure(written[i]);
                if (!Fits(across[column], width + (2 * CellPadding)) || !Fits(down[row], height))
                {
                    continue;
                }

                var box = new RectD(Middle(across[column]) - (width / 2), Middle(down[row]) - (height / 2), width, height);
                var (behind, known) = PanelPainter.CellColor(_panel.Layers, layer, cells[i], style);
                labels.Add(new(
                    new(LabelRole.Cell, written[i], new(box.X, box.Y + text.Ascent), box),
                    PanelPainter.ContrastingInk(behind),
                    known ? null : behind));
            }

            foreach (var label in labels.Select(label => label.Label.Text).Distinct(StringComparer.Ordinal))
            {
                valid &= text.Check(label, _panel.Key, TextSource.Channel, problems, layer.Key);
            }

            var left = cells.Length - labels.Count;
            if (left > 0)
            {
                problems.Add(new(
                    PlotDiagnosticCode.NotEnoughSpace,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"No room for the {(left == 1 ? "number" : "numbers")} in {left:N0} {(left == 1 ? "cell" : "cells")} of layer '{MessageText.Describe(layer.Key)}'. Use a larger page, smaller text or fewer decimal places."),
                    _panel.Key, layer.Key, TextSource.Channel));
            }
        }

        // Written so that NaN, which huge text can give, does not fit.
        static bool Fits((double Start, double End) cell, double need) => need <= cell.End - cell.Start + Slack;

        static double Middle((double Start, double End) cell) => cell.Start + ((cell.End - cell.Start) / 2);

        // Round what a reader would see without a format. The exact value of a binary number can be on the other side of a half.
        static ExactNumber ReadShown(PreparedColumn values, int cell) => values.IsBinaryFloat
            ? ExactNumber.FromText(((IFormattable)values.Display(cell)).ToString(null, CultureInfo.InvariantCulture))
            : values.ReadExact(cell);
    }
}
