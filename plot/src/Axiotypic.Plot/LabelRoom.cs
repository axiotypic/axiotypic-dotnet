// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Finds room for labels on lines, away from other lines and labels.</summary>
/// <remarks>Add every line before the first search. A label then covers no line but its own.</remarks>
/// <param name="area">The plot area, which holds every line and must hold every label.</param>
internal sealed class LabelRoom(RectD area)
{
    // Close enough together to find nearly any room, and far enough apart to be quick.
    private const double Step = 4;

    // A page can have any size, so a line can be too long to search in such steps. This many on each side are enough.
    private const int MostSteps = 10_000;

    // A place can be up to one and a half times the length from the start of a closed line, and that must not overflow.
    private const double MostLength = double.MaxValue / 2;

    // A reader has to see the line on both sides of its label.
    private const double MostHidden = 1.0 / 3;

    // Each cell lists the parts of lines that can be in it. Few cells are then enough to check one label.
    private const int MostCells = 64;
    private const double LeastCellSize = 32;

    private readonly double _cellSize = Math.Max(LeastCellSize, Math.Max(area.Width, area.Height) / MostCells);
    private readonly Dictionary<(int Column, int Row), List<(LabeledLine Line, int Segment)>> _cells = [];
    private readonly List<RectD> _labels = [];

    /// <summary>Keeps labels off a line.</summary>
    public void Add(LabeledLine line)
    {
        var points = line.Points;
        for (var i = 1; i < points.Length; i++)
        {
            foreach (var cell in FindCells(RectD.FromCorners(points[i - 1], points[i])))
            {
                if (!_cells.TryGetValue(cell, out var segments))
                {
                    _cells.Add(cell, segments = []);
                }

                segments.Add((line, i - 1));
            }
        }
    }

    /// <summary>Keeps later labels off a label.</summary>
    public void Add(RectD label) => _labels.Add(label);

    /// <summary>Finds the first place along a line with room for its label, and takes it.</summary>
    /// <param name="line">A line that was added.</param>
    /// <param name="size">The size of the label. Its middle is on the line.</param>
    /// <param name="margin">The distance to keep between the label and each line.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The box of the label and the part of the line to leave out, or null if there is no room.</returns>
    public (RectD Box, HiddenPart Hidden)? TryTake(LabeledLine line, SizeD size, double margin, CancellationToken cancellationToken)
    {
        // The part inside the box goes through its middle, so it cannot be shorter than the box is wide or high.
        if (Math.Min(size.Width, size.Height) + (2 * margin) > line.Length * MostHidden || line.Length > MostLength)
        {
            return null;
        }

        var first = line.FindFirstPlace();
        var farthest = line.Length / 2;
        var step = Math.Max(Step, farthest / MostSteps);
        for (var i = 0; i * step <= farthest; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Try(first + (i * step)) is { } after)
            {
                return after;
            }

            if (i > 0 && Try(first - (i * step)) is { } before)
            {
                return before;
            }
        }

        return null;

        (RectD Box, HiddenPart Hidden)? Try(double place)
        {
            if (line.IsClosed)
            {
                place += place < 0 ? line.Length : place > line.Length ? -line.Length : 0;
            }

            var middle = line.PointAt(place);
            var (left, top) = (middle.X - (size.Width / 2), middle.Y - (size.Height / 2));
            if (left < area.X || top < area.Y || left + size.Width > area.Right || top + size.Height > area.Bottom)
            {
                return null;
            }

            var around = new RectD(left - margin, top - margin, size.Width + (2 * margin), size.Height + (2 * margin));
            if (_labels.Exists(label => Overlap(label, around))
                || line.FindInside(place, around) is not { } hidden
                || hidden.Length > line.Length * MostHidden
                || (!line.IsClosed && Math.Min(hidden.Start, line.Length - hidden.End) < hidden.Length / 2)
                || MeetsAnother(around, hidden))
            {
                return null;
            }

            var box = new RectD(left, top, size.Width, size.Height);
            _labels.Add(box);
            return (box, hidden);
        }

        // The line itself can also come back to its label, which would hide two parts.
        bool MeetsAnother(RectD box, HiddenPart hidden)
        {
            foreach (var cell in FindCells(box))
            {
                if (!_cells.TryGetValue(cell, out var segments))
                {
                    continue;
                }

                foreach (var (other, segment) in segments)
                {
                    if ((other != line || !hidden.Includes(segment))
                        && LabeledLine.Meets(other.Points[segment], other.Points[segment + 1], box))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    private static bool Overlap(RectD first, RectD second) =>
        first.X < second.Right && second.X < first.Right && first.Y < second.Bottom && second.Y < first.Bottom;

    private IEnumerable<(int Column, int Row)> FindCells(RectD box)
    {
        var (left, right) = (Index(box.X - area.X), Index(box.Right - area.X));
        var (top, bottom) = (Index(box.Y - area.Y), Index(box.Bottom - area.Y));
        for (var row = top; row <= bottom; row++)
        {
            for (var column = left; column <= right; column++)
            {
                yield return (column, row);
            }
        }

        int Index(double distance) => (int)Math.Floor(distance / _cellSize);
    }
}
