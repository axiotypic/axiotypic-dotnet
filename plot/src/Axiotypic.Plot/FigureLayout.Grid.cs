// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

internal sealed partial class FigureLayout
{
    private const double CellGap = 8;

    private static PlotLayout? CreateGrid(
        PreparedFigure figure, SizeD size, TextMeasurer text, out ImmutableArray<PlotDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var shape = figure.Shape;
        var problems = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
        var panels = ImmutableArray.CreateBuilder<PanelLayout>(figure.Panels.Length);
        var page = new PictureBuilder(size);
        var color = PanelPainter.Page(figure.Style);
        page.FillRectangle(new(0, 0, size.Width, size.Height), color);
        var top = 0.0;
        var valid = true;
        if (!string.IsNullOrWhiteSpace(figure.Title))
        {
            valid = text.Check(figure.Title, null, null, problems);
            var room = size.Width - (2 * Padding);
            var lines = TitleLines.Break(figure.Title, room, text);
            var line = text.Ascent + text.Descent;
            var height = lines.Height(line);
            var subject = $"The title of the figure, '{MessageText.Describe(figure.Title)}',";
            if (!lines.Fits)
            {
                Report(lines.Need, DescribeRoom("width", lines), room);
            }

            if (!(height <= size.Height - Padding))
            {
                Report(height, "height", size.Height - Padding);
            }

            if (valid)
            {
                for (var i = 0; i < lines.Lines.Length; i++)
                {
                    var content = lines.Lines[i];
                    var length = text.Measure(content);
                    var left = (size.Width - length) / 2;
                    var down = Padding + (i * line);
                    var title = new PlacedLabel(LabelRole.FigureTitle, content, new(left, down + text.Ascent), new(left, down, length, line));
                    text.Draw(page, title, PanelPainter.Ink(figure.Style.Theme));
                    labels.Add(title);
                }

                top = Padding + height;
            }

            void Report(double need, string what, double available)
            {
                problems.Add(new(PlotDiagnosticCode.NotEnoughSpace, DescribeNeed(subject, need, what, "page", size, available)));
                valid = false;
            }
        }

        // Each occupied cell has the same budget. Give even an undersized cell a chance to identify its failing axes.
        var bottom = size.Height;
        if (shape.Sharing.Legend)
        {
            valid &= DrawLegend(figure, size, top, text.ForPanel(), page, labels, problems, out bottom);
        }

        var bar = figure.SharedColorBar is { IsEmpty: false } shared
            ? new ColorBarLayout(shared, "the grid", text.ForPanel(), Math.Max(0, bottom - top - (2 * Padding)))
            : null;
        var inner = bar is null ? size.Width : size.Width - bar.Width - BarGap;

        // Written so that NaN, which huge text can give, leaves nothing.
        inner = inner > 0 ? inner : 0;
        var width = Math.Max(0, (inner - ((shape.Columns - 1) * CellGap)) / shape.Columns);
        var cellHeight = Math.Max(0, (bottom - top - ((shape.Rows - 1) * CellGap)) / shape.Rows);
        var clip = new RectD(0, 0, width, cellHeight);
        var aligned = shape.Sharing.X != AxisSharing.Independent || shape.Sharing.Y != AxisSharing.Independent;
        var common = aligned ? text.ForPanel() : null;
        var placements = common is null ? null : AlignUnits(figure, new(width, cellHeight), common, cancellationToken);

        // A second coat would make a translucent page denser inside the cells than between them.
        var cellColor = color.A == byte.MaxValue ? color : Colors.Transparent;
        for (var i = 0; i < figure.Panels.Length; i++)
        {
            var cell = shape.Cells[i];
            var left = (cell % shape.Columns) * (width + CellGap);
            var down = top + ((cell / shape.Columns) * (cellHeight + CellGap));
            var bounds = new RectD(left, down, width, cellHeight);
            var layout = CreatePanel("panel", null, figure.Panels[i], bounds, common ?? text.ForPanel(), figure.Style, cellColor,
                out var faults, cancellationToken, shape.Sharing, placements?[i]);
            problems.AddRange(faults);
            if (layout is null)
            {
                valid = false;
                continue;
            }

            // Drawing takes the clip in the child picture's coordinates.
            page.DrawPicture(layout.Picture, Affine2D.CreateTranslation(left, down), clip);
            panels.Add(layout.Panel);
            foreach (var label in layout.Labels)
            {
                labels.Add(label with { Baseline = new(label.Baseline.X + left, label.Baseline.Y + down), Box = Move(label.Box) });
            }

            RectD Move(RectD rect) => new(rect.X + left, rect.Y + down, rect.Width, rect.Height);
        }

        if (bar is not null)
        {
            // Even without every plot area, look for a bar that the page has no room for.
            var (first, last) = (top + Padding, bottom - Padding);
            var placement = panels.Count == figure.Panels.Length
                ? bar.Place(inner - Padding + BarGap, first, last, panels.Min(panel => panel.PlotArea.Y), panels.Max(panel => panel.PlotArea.Bottom))
                : bar.Place(inner - Padding + BarGap, first, last, first, last);
            valid &= bar.Check(placement, null, problems);
            var found = problems.Count;
            bar.FindFaults(placement, null, "page", size, problems);
            valid &= problems.Count == found;
            if (valid)
            {
                labels.AddRange(bar.Draw(page, placement, figure.Style));
            }
        }

        if (!valid)
        {
            // There is no figure with overlaps, and the overlaps of one panel could hide the error of another.
            problems.RemoveAll(problem => problem.Code == PlotDiagnosticCode.OverlappingLabels);
        }

        diagnostics = problems.DrainToImmutable();
        return valid ? new(page.Build(), panels.MoveToImmutable(), labels.DrainToImmutable(), diagnostics, figure) : null;
    }

    private readonly record struct SharedSpace(double Bottom, double Below, double YTitle, bool Narrow, double? Left = null);

    /// <summary>Shares the room for markers only along the axes that must align.</summary>
    private static (double X, double Y)[] SharedEdges(PreparedFigure figure)
    {
        var edges = figure.Panels.Select(FindEdges).ToArray();
        Share(figure.Shape.Sharing.X, horizontal: true);
        Share(figure.Shape.Sharing.Y, horizontal: false);
        return edges;

        void Share(AxisSharing scope, bool horizontal)
        {
            if (scope == AxisSharing.Independent)
            {
                return;
            }

            foreach (var group in figure.Shape.Groups(scope))
            {
                var most = group.Max(i => horizontal ? edges[i].X : edges[i].Y);
                foreach (var i in group)
                {
                    edges[i] = horizontal ? (most, edges[i].Y) : (edges[i].X, most);
                }
            }
        }
    }

    /// <summary>Reserves the deepest bottom margin of each y group, then the widest left margin of each x group.</summary>
    private static (FigureLayout Layout, Margins Margins)[] Align(
        PreparedFigure figure, SizeD size, TextMeasurer text, (double X, double Y)[] edges, AxisRequest[]? requests, CancellationToken cancellationToken)
    {
        var shape = figure.Shape;
        var spaces = new SharedSpace[figure.Panels.Length];
        var legends = figure.Panels.Select(panel => shape.Sharing.Legend || figure.Style.HidesLegend ? [] : LegendEntry.Group(panel.Layers)).ToArray();
        for (var i = 0; i < spaces.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var panel = figure.Panels[i];
            Measure(panel.X.Title);
            Measure(panel.Y.Title);
            foreach (var entry in legends[i])
            {
                Measure(entry.Layer.Title);
            }
        }

        // Include ink from tick labels in the common line height before committing to any panel's margins.
        var placements = new (FigureLayout Layout, Margins Margins)[spaces.Length];
        var narrow = false;
        while (true)
        {
            var height = text.Ascent + text.Descent;
            var layouts = figure.Panels.Select((_, i) => Create(i, 0)).ToArray();
            foreach (var group in shape.Groups(shape.Sharing.X))
            {
                // Plot areas that share a horizontal axis end at the same place, so they all leave room for the widest color bar.
                var strip = group.Max(i => layouts[i].ColorStrip);
                foreach (var i in group.Where(i => layouts[i].ColorStrip < strip))
                {
                    layouts[i] = Create(i, strip);
                }
            }

            foreach (var group in shape.Groups(shape.Sharing.Y))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Tick labels can extend beyond the end of the axis. Combine the two constraints separately.
                // A title in one cell and tick labels in another never need to fit in the same cell.
                var bottom = group.Max(i => layouts[i].BottomStrip);
                var below = group.Max(i => layouts[i].BottomStrip + layouts[i].BelowAxis) - bottom;
                foreach (var i in group)
                {
                    spaces[i] = new(bottom, below, layouts[i]._yTitleStrip, narrow);
                }

                LengthenUnits([.. group], layouts, spaces, requests, vertical: true);
            }

            foreach (var group in shape.Groups(shape.Sharing.X))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var title = group.Max(i => spaces[i].YTitle);
                var left = group.Max(i => spaces[i].YTitle + layouts[i].YLabelWidth(layouts[i].ChooseMargins(spaces[i], requests?[i]).Y));
                foreach (var i in group)
                {
                    spaces[i] = spaces[i] with { YTitle = title, Left = left };
                }

                LengthenUnits([.. group], layouts, spaces, requests, vertical: false);
                foreach (var i in group)
                {
                    placements[i] = (layouts[i], layouts[i].ChooseMargins(spaces[i], requests?[i]));
                }
            }

            // A newly measured glyph can only increase the line height. Once stable, try narrower y labels
            // together if necessary, so that the fallback in one cell cannot move a shared axis on its own.
            if (height < text.Ascent + text.Descent)
            {
                continue;
            }

            if (narrow || placements.All(item => item.Margins.X.Fits))
            {
                return placements;
            }

            narrow = true;
        }

        FigureLayout Create(int i, double strip) =>
            new("panel", null, figure.Panels[i], size, text, legends[i], edges[i], shape.Sharing.Colors, strip);

        void Measure(string? content)
        {
            if (!string.IsNullOrWhiteSpace(content))
            {
                text.Measure(content);
            }
        }
    }

    private static bool DrawLegend(
        PreparedFigure figure, SizeD size, double top, TextMeasurer text, PictureBuilder page,
        ImmutableArray<PlacedLabel>.Builder labels, ImmutableArray<PlotDiagnostic>.Builder problems, out double bottom)
    {
        var legend = LegendEntry.Group([.. figure.Panels.SelectMany(panel => panel.Layers)]);
        bottom = size.Height;
        if (legend.IsEmpty)
        {
            return true;
        }

        var owners = new Dictionary<int, string>();
        foreach (var panel in figure.Panels)
        {
            foreach (var layer in panel.Layers)
            {
                if (layer.Series is { } series)
                {
                    owners.TryAdd(series, panel.Key);
                }
            }
        }

        if (figure.Style.HidesLegend)
        {
            // A legend that the caller draws needs series that look different too.
            CheckStyles(legend, OwnerOf, problems);
            return true;
        }

        var valid = true;
        var sampleWidth = legend.Max(entry => entry.MinimumWidth);
        var left = Padding + sampleWidth + Gap;
        foreach (var entry in legend)
        {
            var layer = entry.Layer;
            var title = layer.Title!;
            valid &= text.Check(title, OwnerOf(layer), "legend", problems);
            if (text.Measure(title) > size.Width - left - Padding)
            {
                problems.Add(new(PlotDiagnosticCode.NotEnoughSpace, "The shared legend entry is too wide. Use a wider page or shorter title.",
                    OwnerOf(layer), layer.Key, "legend"));
                valid = false;
            }
        }

        var line = text.Ascent + text.Descent;
        var height = Math.Max(line, legend.Max(entry => entry.MinimumHeight));
        bottom -= Padding + (legend.Length * (height + Gap));
        if (!(bottom >= top))
        {
            problems.Add(new(PlotDiagnosticCode.NotEnoughSpace, "The shared legend needs a taller page.", channel: "legend"));
            return false;
        }

        if (!valid)
        {
            return false;
        }

        CheckStyles(legend, OwnerOf, problems);
        var y = bottom + Gap + ((height - line) / 2);
        foreach (var entry in legend)
        {
            var title = entry.Layer.Title!;
            var label = new PlacedLabel(LabelRole.Legend, title, new(left, y + text.Ascent), new(left, y, text.Measure(title), line));
            labels.Add(label);
            text.Draw(page, label, PanelPainter.Ink(figure.Style.Theme));
            PanelPainter.Sample(page, entry, figure.Style, new(Padding, y, sampleWidth, line));
            y += height + Gap;
        }

        return true;

        // Every layer in a legend has a title, and so a series.
        string OwnerOf(PreparedLayer layer) => owners[layer.Series!.Value];
    }
}
