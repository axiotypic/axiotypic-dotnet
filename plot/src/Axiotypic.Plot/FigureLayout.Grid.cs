// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    private const double CellGap = 8;

    private static PlotLayout? CreateGrid(
        PreparedFigure figure, SizeD size, TextMeasurer text, out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        var shape = figure.Shape;
        var problems = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
        var panels = ImmutableArray.CreateBuilder<PanelLayout>(figure.Panels.Length);
        var page = new PictureBuilder(size);
        page.FillRectangle(new(0, 0, size.Width, size.Height), PanelPainter.Background(figure.Theme));
        var top = 0.0;
        var valid = true;
        if (!string.IsNullOrWhiteSpace(figure.Title))
        {
            valid = text.Check(figure.Title, null, null, problems);
            var length = text.Measure(figure.Title);
            var height = text.Ascent + text.Descent;
            if (!(length <= size.Width - (2 * Padding) && height <= size.Height - Padding))
            {
                problems.Add(new(PlotDiagnosticCode.NotEnoughSpace, "The figure title does not fit. Use a larger page or smaller text."));
                valid = false;
            }

            if (valid)
            {
                var left = (size.Width - length) / 2;
                var title = new PlacedLabel(LabelRole.FigureTitle, figure.Title, new(left, Padding + text.Ascent),
                    new(left, Padding, length, height));
                text.Draw(page, title, figure.Theme == PlotTheme.Light ? Colors.Black : Colors.White);
                labels.Add(title);
                top = Padding + height;
            }
        }

        // Each occupied cell has the same budget. Give even an undersized cell a chance to identify its failing axes.
        var width = Math.Max(0, (size.Width - ((shape.Columns - 1) * CellGap)) / shape.Columns);
        var cellHeight = Math.Max(0, (size.Height - top - ((shape.Rows - 1) * CellGap)) / shape.Rows);
        var cellSize = new SizeD(width, cellHeight);
        for (var i = 0; i < figure.Panels.Length; i++)
        {
            var layout = CreatePanel(null, figure.Panels[i], cellSize, text.ForPanel(), figure.Theme, out var faults);
            problems.AddRange(faults);
            if (layout is null)
            {
                valid = false;
                continue;
            }

            var cell = shape.Cells[i];
            var left = (cell % shape.Columns) * (width + CellGap);
            var down = top + ((cell / shape.Columns) * (cellHeight + CellGap));
            var panel = layout.Panels[0];
            // Drawing takes a clip in child coordinates. The scales and label boxes exposed to callers are on the page.
            page.DrawPicture(layout.Picture, Affine2D.Translation(left, down), panel.Bounds);
            var area = Move(panel.PlotArea);
            panels.Add(new(panel.Key, Move(panel.Bounds), area, panel.X?.OnPage(area.X, area.Right), panel.Y?.OnPage(area.Y, area.Bottom)));
            foreach (var label in layout.Labels)
            {
                labels.Add(label with { Baseline = new(label.Baseline.X + left, label.Baseline.Y + down), Box = Move(label.Box) });
            }

            RectD Move(RectD rect) => new(rect.X + left, rect.Y + down, rect.Width, rect.Height);
        }

        diagnostics = problems.DrainToImmutable();
        return valid ? new(page.Build(), panels.MoveToImmutable(), labels.DrainToImmutable(), diagnostics) : null;
    }
}
