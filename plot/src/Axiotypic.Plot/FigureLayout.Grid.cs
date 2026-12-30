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
        PreparedFigure figure, SizeD size, TextMeasurer text, LegendTrial? trial, out ImmutableArray<PlotDiagnostic> diagnostics,
        CancellationToken cancellationToken)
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
                    text.Draw(page, title, PanelPainter.Ink(figure.Theme));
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
        var right = size.Width;
        SideLegend? sideLegend = null;
        var side = SideStrip.Empty;
        var sideText = text.ForPanel();
        if (shape.Sharing.Legend && trial is not null)
        {
            valid &= ArrangeSideLegend(figure, size, top, sideText, trial, problems, out sideLegend);
            if (sideLegend is not null)
            {
                side = new([sideLegend]);
                right -= side.Width;
            }
        }
        else if (shape.Sharing.Legend)
        {
            valid &= DrawLegend(figure, size, top, sideText, page, labels, problems, out bottom);
        }

        var width = Math.Max(0, (right - ((shape.Columns - 1) * CellGap)) / shape.Columns);
        var cellHeight = Math.Max(0, (bottom - top - ((shape.Rows - 1) * CellGap)) / shape.Rows);
        var clip = new RectD(0, 0, width, cellHeight);
        var aligned = shape.Sharing.X != AxisSharing.Independent || shape.Sharing.Y != AxisSharing.Independent;
        var common = aligned ? text.ForPanel() : null;
        var placements = common is null ? null : Align(figure, new(width, cellHeight), common, trial, cancellationToken);
        for (var i = 0; i < figure.Panels.Length; i++)
        {
            var cell = shape.Cells[i];
            var left = (cell % shape.Columns) * (width + CellGap);
            var down = top + ((cell / shape.Columns) * (cellHeight + CellGap));
            var bounds = new RectD(left, down, width, cellHeight);
            var layout = CreatePanel("panel", null, figure.Panels[i], bounds, common ?? text.ForPanel(), figure.Theme, trial, out var faults,
                cancellationToken, shape.Sharing.Legend, placements?[i]);
            problems.AddRange(faults);
            if (layout is null)
            {
                valid = false;
                continue;
            }

            // Drawing takes the clip in the child picture's coordinates.
            page.DrawPicture(layout.Picture, Affine2D.Translation(left, down), clip);
            panels.Add(layout.Panel);
            foreach (var label in layout.Labels)
            {
                labels.Add(label with { Baseline = new(label.Baseline.X + left, label.Baseline.Y + down), Box = Move(label.Box) });
            }

            RectD Move(RectD rect) => new(rect.X + left, rect.Y + down, rect.Width, rect.Height);
        }

        if (sideLegend is not null && problems.Any(problem => problem is { Code: PlotDiagnosticCode.NotEnoughSpace, Channel: "x" }))
        {
            problems.Add(new(PlotDiagnosticCode.NotEnoughSpace, side.Explain("the panels"), channel: "legend"));
        }

        if (valid && sideLegend is not null)
        {
            var origin = PlaceSide(sideLegend, side, side.Width, panels.Min(panel => panel.PlotArea.Y), size);
            foreach (var label in sideLegend.PlaceLabels(origin, sideText))
            {
                labels.Add(label);
                sideText.Draw(page, label, PanelPainter.Ink(figure.Theme));
            }

            sideLegend.DrawSamples(page, origin, figure.Theme);
        }

        diagnostics = problems.DrainToImmutable();
        return valid ? new(page.Build(), panels.MoveToImmutable(), labels.DrainToImmutable(), diagnostics, figure) : null;
    }

    private readonly record struct SharedSpace(double Bottom, double Below, double YTitle, bool Narrow, double? Left = null);

    /// <summary>Reserve the deepest bottom margin of each y group, then the widest left margin of each x group.</summary>
    private static (FigureLayout Layout, Margins Margins)[] Align(
        PreparedFigure figure, SizeD size, TextMeasurer text, LegendTrial? trial, CancellationToken cancellationToken)
    {
        var shape = figure.Shape;
        var spaces = new SharedSpace[figure.Panels.Length];
        var legends = figure.Panels.Select(panel => shape.Sharing.Legend ? [] : LegendEntry.Group(panel.Layers)).ToArray();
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
            var layouts = figure.Panels.Select((panel, i) => Make(panel, i)).ToArray();
            if (trial is not null)
            {
                // The room at the right shortens the horizontal axis and its title, so each x group must agree on it first.
                foreach (var group in shape.Groups(shape.Sharing.X))
                {
                    var side = group.Select(i => layouts[i]._side).MaxBy(strip => strip.Width)!;
                    foreach (var i in group)
                    {
                        layouts[i] = Make(figure.Panels[i], i, side);
                    }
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
            }

            foreach (var group in shape.Groups(shape.Sharing.X))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var title = group.Max(i => spaces[i].YTitle);
                var left = group.Max(i => spaces[i].YTitle + layouts[i].YLabelWidth(layouts[i].ChooseMargins(spaces[i]).Y));
                foreach (var i in group)
                {
                    spaces[i] = spaces[i] with { YTitle = title, Left = left };
                    placements[i] = (layouts[i], layouts[i].ChooseMargins(spaces[i]));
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

        FigureLayout Make(PreparedPanel panel, int i, SideStrip? side = null) =>
            new("panel", null, panel, size, text, new(legends[i], trial), side);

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

        var ownerOf = FindOwners(figure);
        var valid = true;
        var left = Padding + SampleWidth + Gap;
        foreach (var entry in legend)
        {
            var layer = entry.Layer;
            var title = layer.Title!;
            valid &= text.Check(title, ownerOf(layer), "legend", problems);
            if (text.Measure(title) > size.Width - left - Padding)
            {
                problems.Add(new(PlotDiagnosticCode.NotEnoughSpace, "The shared legend entry is too wide. Use a wider page or shorter title.",
                    ownerOf(layer), layer.Key, "legend"));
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

        CheckStyles(legend, ownerOf, problems);
        var y = bottom + Gap + ((height - line) / 2);
        foreach (var entry in legend)
        {
            var title = entry.Layer.Title!;
            var label = new PlacedLabel(LabelRole.Legend, title, new(left, y + text.Ascent), new(left, y, text.Measure(title), line));
            labels.Add(label);
            text.Draw(page, label, PanelPainter.Ink(figure.Theme));
            PanelPainter.Sample(page, entry, figure.Theme, new(Padding, y, SampleWidth, line));
            y += height + Gap;
        }

        return true;
    }

    /// <summary>Checks a shared legend for the right of the grid and measures it, before the grid is divided into cells.</summary>
    private static bool ArrangeSideLegend(
        PreparedFigure figure, SizeD size, double top, TextMeasurer text, LegendTrial trial,
        ImmutableArray<PlotDiagnostic>.Builder problems, out SideLegend? legend)
    {
        var entries = LegendEntry.Group([.. figure.Panels.SelectMany(panel => panel.Layers)]);
        var ownerOf = FindOwners(figure);
        var valid = true;
        foreach (var entry in entries)
        {
            valid &= text.Check(entry.Layer.Title!, ownerOf(entry.Layer), "legend", problems);
        }

        var height = size.Height - top - (2 * Padding);
        legend = trial.Arrange(entries, height, size.Width, text);
        if (legend is { Fits: false })
        {
            problems.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                DescribeNeed($"One column of {legend.Description}", legend.Height, "height", "page", size, height), channel: "legend"));
            return false;
        }

        if (valid)
        {
            CheckStyles(entries, ownerOf, problems);
        }

        return valid;
    }

    /// <summary>Finds the first panel of each series, to say where a problem in a shared legend comes from.</summary>
    private static Func<PreparedLayer, string> FindOwners(PreparedFigure figure)
    {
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

        // Every layer in a legend has a title, and so a series.
        return layer => owners[layer.Series!.Value];
    }
}
