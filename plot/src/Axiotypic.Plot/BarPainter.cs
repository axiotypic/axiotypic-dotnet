// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Draws the bars, the rectangles and the rules of a prepared layer.</summary>
internal sealed class BarPainter(PreparedPanel panel, PlotScale x, PlotScale y)
{
    private static readonly ExactNumber _zero = ExactNumber.FromInteger(0);

    // A band is 1 wide, so a bar takes 0.8 of it.
    private static readonly ExactNumber _halfBar = ExactNumber.FromInteger(2) / ExactNumber.FromInteger(5);

    /// <summary>Returns one path with a contour for each bar that has an area.</summary>
    /// <remarks>
    /// A browser smooths the edges of each shape separately, so a line would show between two shapes that meet partway across a
    /// pixel. Two bars that meet share the same number here. A <see cref="RectD"/> holds a width, so its right side could differ from
    /// the left side of the next one in the last digit.
    /// </remarks>
    public Path2D MakeBars(PreparedLayer layer)
    {
        var path = new PathBuilder();
        foreach (var run in layer.Runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                var (left, right, bottom, top) = Read(layer, row);

                // Cut the bar before anything is rounded. It can reach so far that its end has no position.
                (left, right) = Cut(panel.X.Domain!, left, right);
                (bottom, top) = Cut(panel.Y.Domain!, bottom, top);
                if (left.CompareTo(right) < 0 && bottom.CompareTo(top) < 0)
                {
                    Add(path, x.ToPosition(left), x.ToPosition(right), y.ToPosition(bottom), y.ToPosition(top));
                }
            }
        }

        return path.Build();
    }

    private static (ExactNumber Left, ExactNumber Right, ExactNumber Bottom, ExactNumber Top) Read(PreparedLayer layer, int row)
    {
        var first = layer.Channels[0].ReadExact(row);
        if (layer.Kind == MarkKind.Rectangles)
        {
            // Preparation puts the left first, then the right, the bottom and the top.
            return (first, layer.Channels[1].ReadExact(row), layer.Channels[2].ReadExact(row), layer.Channels[3].ReadExact(row));
        }

        var height = layer.Channels[1].ReadExact(row);
        var (bottom, top) = height.Sign < 0 ? (height, _zero) : (_zero, height);
        return (first - _halfBar, first + _halfBar, bottom, top);
    }

    private static (ExactNumber Low, ExactNumber High) Cut(PreparedDomain domain, ExactNumber low, ExactNumber high)
    {
        return (
            low.CompareTo(domain.Start) < 0 ? domain.Start : low,
            high.CompareTo(domain.End) > 0 ? domain.End : high);
    }

    private static void Add(PathBuilder path, double left, double right, double bottom, double top)
    {
        path.MoveTo(new(left, bottom));
        path.LineTo(new(left, top));
        path.LineTo(new(right, top));
        path.LineTo(new(right, bottom));
        path.Close();
    }
}
