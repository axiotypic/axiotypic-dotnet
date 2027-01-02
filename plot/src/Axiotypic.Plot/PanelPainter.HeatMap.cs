// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal static partial class PanelPainter
{
    /// <summary>The size of the sample of a cell without a number in the key beside a color bar.</summary>
    public static readonly SizeD MissingCellSize = new(18, 12);

    // How far a cell goes under the next one. Edges that only touch would let the page show between two cells.
    private const double CellOverlap = 1;

    /// <summary>Finds where each column or row of cells starts and ends on the page, in the order of the categories.</summary>
    public static ImmutableArray<(double Start, double End)> FindCells(PlotScale scale, int count)
    {
        var half = ExactNumber.FromDecimal(0.5m);
        return [.. Enumerable.Range(0, count).Select(Find)];

        (double Start, double End) Find(int i)
        {
            var middle = ExactNumber.FromInteger(i);
            var (a, b) = (scale.Clamped(middle - half), scale.Clamped(middle + half));
            return (Math.Min(a, b), Math.Max(a, b));
        }
    }

    /// <summary>Paints the cells from left to right and from top to bottom, each in the color of its number.</summary>
    private static void PaintCells(
        PictureBuilder builder, PreparedLayer layer, RectD area, PlotScale x, PlotScale y, Rgba32 ink, FigureStyle style,
        CancellationToken cancellationToken)
    {
        var source = (HeatMapSource)layer.Source;
        var values = layer.Colors!;
        var colors = ColorLevels.Get(values.Scale?.Middle is not null, style.Theme);
        var (across, down) = (FindCells(x, source.Columns), FindCells(y, source.Rows));
        var (columns, rows) = (PageOrder(across), PageOrder(down));

        // A translucent cell would show the one under it.
        var overlap = ink.A == byte.MaxValue ? CellOverlap : 0;
        var path = new PathBuilder();
        var items = new List<int>();
        int? shared = null;
        var boxes = new List<RectD>();
        var missing = new List<int>();
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cell = (rows[i] * source.Columns) + columns[j];
                var (left, right) = across[columns[j]];
                var (top, bottom) = down[rows[i]];
                if (left == right || top == bottom)
                {
                    continue;
                }

                // Neighbors with one color share an instruction.
                var level = values.LevelOf(cell);
                if (items.Count > 0 && level != shared)
                {
                    Flush();
                }

                shared = level;
                items.Add(cell);
                if (level is null)
                {
                    missing.Add(cell);
                    boxes.Add(RectD.FromCorners(new(left, top), new(right, bottom)));
                }

                right += Reach(across, columns, j);
                bottom += Reach(down, rows, i);
                path.MoveTo(new(left, bottom));
                path.LineTo(new(left, top));
                path.LineTo(new(right, top));
                path.LineTo(new(right, bottom));
                path.Close();
            }
        }

        if (items.Count > 0)
        {
            Flush();
        }

        if (missing.Count > 0)
        {
            PaintPattern(
                builder, MissingPattern, ink, area, CollectionsMarshal.AsSpan(boxes), CollectionsMarshal.AsSpan(missing), cancellationToken);
        }

        void Flush()
        {
            // The color of the page hides the edges of the neighbors.
            var color = shared is { } level ? colors[level] : Edge(style);
            builder.FillNumberedPath(path.Build(), CollectionsMarshal.AsSpan(items), color with { A = ink.A });
            path = new();
            items.Clear();
        }

        // The last column and the last row end at the edge of the plot area.
        double Reach(ImmutableArray<(double Start, double End)> cells, int[] order, int place)
        {
            if (place == order.Length - 1)
            {
                return 0;
            }

            var (start, end) = cells[order[place + 1]];
            return Math.Min(overlap, end - start);
        }

        static int[] PageOrder(ImmutableArray<(double Start, double End)> cells)
        {
            var order = Enumerable.Range(0, cells.Length).ToArray();
            if (cells.Length > 1 && cells[0].Start > cells[^1].Start)
            {
                Array.Reverse(order);
            }

            return order;
        }
    }

    // No color of a scale has lines, so a cell with them cannot be mistaken for a number.
    private const FillPattern MissingPattern = FillPattern.RisingLines;

    /// <summary>Paints the sample of a cell without a number.</summary>
    public static void PaintMissingCell(PictureBuilder builder, RectD box, FigureStyle style)
    {
        var ink = Ink(style.Theme);
        builder.FillRectangle(box, Edge(style));
        PaintPattern(builder, MissingPattern, ink, box, [box], [], CancellationToken.None);
        builder.DrawPath(Outline(), new(ink, AxisWidth));

        Path2D Outline()
        {
            var path = new PathBuilder();
            path.MoveTo(new(box.X, box.Y));
            path.LineTo(new(box.Right, box.Y));
            path.LineTo(new(box.Right, box.Bottom));
            path.LineTo(new(box.X, box.Bottom));
            path.Close();
            return path.Build();
        }
    }

    /// <summary>Finds the color that a cell has on the page, with what shows through it.</summary>
    /// <param name="layers">The layers of the panel, from the bottom to the top.</param>
    /// <param name="layer">The heat map.</param>
    /// <param name="cell">A cell of it with a number.</param>
    /// <param name="style">Chooses the colors.</param>
    /// <returns>
    /// The color, and whether all of the cell has it. Other marks, the numbers of an earlier heat map and the lines of a missing cell
    /// can show through too, and the color leaves them out.
    /// </returns>
    public static (Rgba32 Color, bool Known) CellColor(
        ImmutableArray<PreparedLayer> layers, PreparedLayer layer, int cell, FigureStyle style)
    {
        var color = Edge(style);
        var known = true;
        foreach (var under in layers)
        {
            var alpha = Color(under, style.Theme).A;
            if (alpha != 0)
            {
                if (under.Source is not HeatMapSource)
                {
                    known = false;
                }
                else if (!under.Runs.IsEmpty)
                {
                    // Layers that share both axes have the same categories, so a cell has one number in all of them.
                    var level = under.Colors!.LevelOf(cell);
                    var top = level is { } found
                        ? ColorLevels.Get(under.Colors.Scale?.Middle is not null, style.Theme)[found]
                        : Edge(style);
                    color = Blend(top with { A = alpha }, color);
                    known |= alpha == byte.MaxValue;
                    known &= ReferenceEquals(under, layer) || (level is not null && under.Style.CellLabels is null);
                }
            }

            if (ReferenceEquals(under, layer))
            {
                break;
            }
        }

        return (color, known);
    }

    /// <summary>Gets black or white, whichever contrasts more with an opaque color.</summary>
    /// <remarks>
    /// The contrast ratio is that of the Web Content Accessibility Guidelines, at https://www.w3.org/TR/WCAG22/#dfn-contrast-ratio. Black
    /// and white have equal contrast with a luminance of √(1.05 × 0.05) − 0.05. The better of them has at least 4.58 to 1 with any color.
    /// </remarks>
    public static Rgba32 ContrastingInk(Rgba32 color)
    {
        var luminance = (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
        return luminance > Math.Sqrt(1.05 * 0.05) - 0.05 ? Colors.Black : Colors.White;

        static double Linear(byte component)
        {
            var share = component / 255.0;
            return share <= 0.04045 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
        }
    }
}
