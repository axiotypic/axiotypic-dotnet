// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Draws the box around a surface, and then the surface in it.</summary>
internal static class SurfacePainter
{
    public const double LineWidth = 0.5;

    // Wider than a line, so that it closes the gap on both sides of one.
    public const double SealWidth = 1;

    /// <summary>Gets the color of a surface for which the caller chose none.</summary>
    /// <remarks>The lines carry the shape. They are hard to see on the first series color of the light theme, which is darker.</remarks>
    public static Rgba32 DefaultColor => PanelPainter.SeriesColor(0, PlotTheme.Dark);

    /// <summary>Draws the edges and the grid lines of the floor and of the two far walls.</summary>
    /// <param name="builder">Receives the lines.</param>
    /// <param name="projection">Where the box is on the page.</param>
    /// <param name="u">The positions of the grid lines along x, from −½ to ½.</param>
    /// <param name="v">The positions along y.</param>
    /// <param name="w">The positions along z.</param>
    /// <param name="theme">Chooses the color.</param>
    public static void PaintBox(
        PictureBuilder builder, SurfaceProjection projection, ReadOnlySpan<double> u, ReadOnlySpan<double> v, ReadOnlySpan<double> w,
        PlotTheme theme)
    {
        const double floor = -BoxPoint.Limit, top = BoxPoint.Limit;
        var (farU, farV) = (projection.View.FarU, projection.View.FarV);

        // One path keeps the lines equally faint where they meet.
        var path = new PathBuilder();
        foreach (var position in (ReadOnlySpan<double>)[-BoxPoint.Limit, BoxPoint.Limit, .. u])
        {
            Add(new(position, -farV, floor), new(position, farV, floor), new(position, farV, top));
        }

        foreach (var position in (ReadOnlySpan<double>)[-BoxPoint.Limit, BoxPoint.Limit, .. v])
        {
            Add(new(-farU, position, floor), new(farU, position, floor), new(farU, position, top));
        }

        foreach (var position in (ReadOnlySpan<double>)[top, .. w])
        {
            Add(new(-farU, farV, position), new(farU, farV, position), new(farU, -farV, position));
        }

        var pen = PanelPainter.GridPen(theme);
        builder.DrawPath(path.Build(), new(pen) { Join = LineJoin.Bevel });

        void Add(BoxPoint near, BoxPoint corner, BoxPoint far)
        {
            path.MoveTo(projection.ToPage(near));
            path.LineTo(projection.ToPage(corner));
            path.LineTo(projection.ToPage(far));
        }
    }

    /// <summary>Draws each axis along its edge, with its ticks.</summary>
    public static void PaintAxes(PictureBuilder builder, SurfaceProjection projection, ReadOnlySpan<SurfaceAxis> axes, PlotTheme theme)
    {
        var path = new PathBuilder();
        foreach (var axis in axes)
        {
            var (from, to) = axis.Ends;
            path.MoveTo(projection.ToPage(from));
            path.LineTo(projection.ToPage(to));
            foreach (var tick in axis.Ticks)
            {
                var point = projection.ToPage(axis.At(tick.Fraction));
                path.MoveTo(point);
                path.LineTo(point + (FigureLayout.TickLength * axis.Outward));
            }
        }

        builder.DrawPath(path.Build(), PanelPainter.AxisPen(theme));
    }

    /// <summary>Draws the cells from far to near, so that nearer ones cover those behind them.</summary>
    /// <remarks>
    /// Seen from above, a line of sight is straight, so it never turns back in x or in y. Each cell that it meets is therefore nearer
    /// or farther than the last in both directions, and the order follows from the view alone.
    /// </remarks>
    /// <param name="builder">Receives the cells.</param>
    /// <param name="shape">The surface.</param>
    /// <param name="projection">Where the box is on the page.</param>
    /// <param name="color">An opaque color. A translucent one would show the cells behind.</param>
    /// <param name="cancellationToken">Stops the drawing between two rows.</param>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    public static void PaintSurface(
        PictureBuilder builder, SurfaceShape shape, SurfaceProjection projection, Rgba32 color, CancellationToken cancellationToken)
    {
        var view = projection.View;
        var seal = new Pen(color, SealWidth) { Join = LineJoin.Bevel };
        var line = new Pen(Shade(color), LineWidth) { Join = LineJoin.Bevel };

        // The step to the next nearer cell, which depends on the direction of the axis as well.
        var nearerColumn = view.FarU > 0 == shape.ColumnsIncrease ? -1 : 1;
        var nearerRow = view.FarV > 0 == shape.RowsIncrease ? -1 : 1;
        Span<bool> edges = stackalloc bool[SurfaceCell.Edges];
        for (var j = 0; j < shape.Rows; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = nearerRow > 0 ? j : shape.Rows - 1 - j;
            for (var i = 0; i < shape.Columns; i++)
            {
                var column = nearerColumn > 0 ? i : shape.Columns - 1 - i;
                if (!shape.HasCell(column, row) || shape.GetCell(column, row, view) is not { } cell)
                {
                    continue;
                }

                // The fill of a nearer cell would cover half of a shared line, so that cell draws it.
                edges[nearerColumn > 0 ? SurfaceCell.LowerXEdge : SurfaceCell.HigherXEdge] = true;
                edges[nearerColumn > 0 ? SurfaceCell.HigherXEdge : SurfaceCell.LowerXEdge] = !shape.HasCell(column + nearerColumn, row);
                edges[nearerRow > 0 ? SurfaceCell.LowerYEdge : SurfaceCell.HigherYEdge] = true;
                edges[nearerRow > 0 ? SurfaceCell.HigherYEdge : SurfaceCell.LowerYEdge] = !shape.HasCell(column, row + nearerRow);

                if (cell.Outline(projection) is { } outline)
                {
                    builder.FillPath(outline, color);
                }

                // Two fills that only touch let the background through between them.
                if (cell.Trace(projection, edges, hide: false) is { } sealedEdges)
                {
                    builder.DrawPath(sealedEdges, seal);
                }

                if (cell.Trace(projection, edges, hide: true) is { } visibleEdges)
                {
                    builder.DrawPath(visibleEdges, line);
                }
            }
        }
    }

    /// <summary>Returns the darker shade of a color that the lines on the surface take.</summary>
    public static Rgba32 Shade(Rgba32 color)
    {
        return color with { R = Darken(color.R), G = Darken(color.G), B = Darken(color.B) };

        static byte Darken(byte channel) => (byte)(channel * 3 / 5);
    }
}
