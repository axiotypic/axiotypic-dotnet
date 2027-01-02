// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Finds the labels that cover one another.</summary>
internal static class LabelOverlaps
{
    // A page can have any size. This limit keeps the number of a cell far inside the range of an integer.
    private const int MostCells = 1 << 20;

    /// <summary>Finds the first pairs of boxes that overlap.</summary>
    /// <remarks>
    /// Boxes that only touch do not overlap, and a box without a width or a height overlaps nothing. Each box is compared only with
    /// those in the same cells of the page, because comparing every pair would be slow for thousands of labels.
    /// </remarks>
    /// <param name="boxes">The labels that can move, in order, and then those that cannot. Two of the latter are never a pair.</param>
    /// <param name="movable">How many labels can move.</param>
    /// <param name="most">The number of pairs after which to stop.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>
    /// The places of both boxes of each pair. Pairs are in the order of the first box, which can always move. For one first box, the
    /// movable boxes before it come first and then the fixed ones, each in order.
    /// </returns>
    public static ImmutableArray<(int Label, int Other)> Find(
        ReadOnlySpan<RectD> boxes, int movable, int most, CancellationToken cancellationToken)
    {
        var (height, extent) = (0.0, 0.0);
        foreach (var box in boxes)
        {
            height = Math.Max(height, box.Height);
            extent = Math.Max(extent, Math.Max(box.Right, box.Bottom));
        }

        // A label is about one cell high, and as many cells wide as it has characters.
        var cellSize = Math.Max(height, extent / MostCells);
        var cells = new Dictionary<(int Column, int Row), List<int>>();
        for (var i = movable; i < boxes.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Add(i, boxes[i]);
        }

        var pairs = ImmutableArray.CreateBuilder<(int Label, int Other)>();
        var others = new SortedSet<int>();
        for (var i = 0; i < movable; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            others.Clear();
            foreach (var cell in FindCells(boxes[i]))
            {
                if (cells.TryGetValue(cell, out var members))
                {
                    foreach (var other in members)
                    {
                        if (Overlap(boxes[i], boxes[other]))
                        {
                            others.Add(other);
                        }
                    }
                }
            }

            foreach (var other in others)
            {
                pairs.Add((i, other));
                if (pairs.Count == most)
                {
                    return pairs.DrainToImmutable();
                }
            }

            Add(i, boxes[i]);
        }

        return pairs.DrainToImmutable();

        void Add(int index, RectD box)
        {
            foreach (var cell in FindCells(box))
            {
                if (!cells.TryGetValue(cell, out var members))
                {
                    cells.Add(cell, members = []);
                }

                members.Add(index);
            }
        }

        IEnumerable<(int Column, int Row)> FindCells(RectD box)
        {
            if (Math.Min(box.Width, box.Height) <= FigureLayout.Slack)
            {
                // It overlaps nothing, so do not let thousands of them fill a cell.
                yield break;
            }

            var (left, right) = (Index(box.X), Index(box.Right));
            var (top, bottom) = (Index(box.Y), Index(box.Bottom));
            for (var row = top; row <= bottom; row++)
            {
                for (var column = left; column <= right; column++)
                {
                    yield return (column, row);
                }
            }
        }

        int Index(double distance) => (int)Math.Floor(distance / cellSize);
    }

    private static bool Overlap(RectD first, RectD second) =>
        Math.Min(first.Right, second.Right) - Math.Max(first.X, second.X) > FigureLayout.Slack
        && Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Y, second.Y) > FigureLayout.Slack;
}
