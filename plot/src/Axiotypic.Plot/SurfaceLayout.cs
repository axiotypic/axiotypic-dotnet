// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Chooses the ticks, the labels and the size of the box of a surface, then draws it.</summary>
/// <remarks>
/// <para>
/// Each axis lies along an edge at the outline of the box. A label is beyond its tick, on the outer side of the line through the
/// edge, and the whole box is on the inner side. So no label can touch the box, and only labels can overlap each other.
/// </para>
/// <para>
/// The labels keep their size while the box grows, so the box is as wide as the page allows for the chosen ticks. Start with the
/// most ticks. If two labels touch, move those of the floor out, then give up ticks.
/// </para>
/// </remarks>
internal sealed class SurfaceLayout
{
    // Two labels on different lines need this much between them as well.
    private const double Separation = FigureLayout.Gap;

    // Lengths that differ by less than this are equal, as in FigureLayout.
    private const double Slack = 1e-6;

    // How many steps the labels of the floor take on the way out.
    private const int Steps = 4;

    private readonly PreparedSurface _surface;
    private readonly SizeD _size;
    private readonly TextMeasurer _text;
    private readonly SurfaceView _view;
    private readonly SurfaceAxis[] _axes;
    private readonly TitleLines _title;
    private readonly double _lineHeight;

    private SurfaceLayout(PreparedFigure figure, PreparedSurface surface, SizeD size, TextMeasurer text)
    {
        _surface = surface;
        _size = size;
        _text = text;
        _view = new(surface.Turn, surface.Elevation);
        _axes = SurfaceAxis.Create(surface, _view, new(text));
        _title = TitleLines.Break(figure.Title, Room.Width, text);

        // A rare glyph can be taller than the rest. Measure every text first, so that all lines have one height.
        foreach (var axis in _axes)
        {
            _ = axis.Title is null ? 0 : text.Measure(axis.Title);
            foreach (var tick in axis.Choices.SelectMany(ticks => ticks))
            {
                _ = text.Measure(tick.Label);
            }
        }

        _lineHeight = text.Ascent + text.Descent;
    }

    /// <summary>Returns the layout with any warnings, or null if a problem prevents drawing.</summary>
    public static PlotLayout? Create(
        PreparedFigure figure, PreparedSurface surface, SizeD size, TextMeasurer text, out ImmutableArray<PlotDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var layout = new SurfaceLayout(figure, surface, size, text);
        var problems = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var valid = layout.CheckTitles(figure.Title, problems);
        var placed = valid ? layout.Place(problems, cancellationToken) : null;
        foreach (var axis in layout._axes)
        {
            valid &= layout.CheckTicks(axis, problems);
        }

        if (!valid || placed is null)
        {
            diagnostics = problems.DrainToImmutable();
            return null;
        }

        var picture = layout.Draw(placed, figure.Style, problems, out var labels, cancellationToken);
        diagnostics = problems.DrainToImmutable();
        return new(picture, [], labels, diagnostics, figure);
    }

    /// <summary>Gets the part of the page inside the padding. It has no size on a page that is smaller than the padding.</summary>
    private RectD Room => new(
        FigureLayout.Padding, FigureLayout.Padding, Math.Max(0, _size.Width - (2 * FigureLayout.Padding)),
        Math.Max(0, _size.Height - (2 * FigureLayout.Padding)));

    /// <summary>Gets the part of the page below the title. It has no size when the title leaves none.</summary>
    private RectD BoxRoom
    {
        get
        {
            var strip = _title.Lines.IsEmpty ? 0 : Math.Min(_title.Height(_lineHeight) + FigureLayout.Gap, Room.Height);
            return new(Room.X, Room.Y + strip, Room.Width, Room.Height - strip);
        }
    }

    private bool CheckTitles(string? title, ImmutableArray<PlotDiagnostic>.Builder problems)
    {
        var valid = string.IsNullOrWhiteSpace(title) || _text.Check(title, null, null, problems);
        if (!_title.Fits)
        {
            Report(null, $"The title of the figure, '{MessageText.Describe(title!)}',", _title.Need, FigureLayout.DescribeRoom("width", _title), Room.Width);
            valid = false;
        }

        foreach (var axis in _axes)
        {
            if (axis.Title is null)
            {
                continue;
            }

            valid &= _text.Check(axis.Title, null, axis.Channel, problems);

            // Written so that NaN, which huge text can give, does not fit.
            var (need, room) = (_text.Measure(axis.Title), axis.IsVertical ? BoxRoom.Height : BoxRoom.Width);
            if (!(need <= room))
            {
                Report(
                    axis.Channel, $"The title of the {axis.Channel} axis of the surface, '{MessageText.Describe(axis.Title)}',", need,
                    axis.IsVertical ? "height" : "width", room);
                valid = false;
            }
        }

        return valid;

        void Report(string? channel, string subject, double need, string what, double room) => problems.Add(new(
            PlotDiagnosticCode.NotEnoughSpace, FigureLayout.DescribeNeed(subject, need, what, "page", _size, room), channel: channel));
    }

    private bool CheckTicks(SurfaceAxis axis, ImmutableArray<PlotDiagnostic>.Builder problems)
    {
        var valid = true;
        foreach (var tick in axis.Ticks)
        {
            valid &= _text.Check(tick.Label, null, axis.Channel, problems);
        }

        if (axis.Scale.TickFormat is { } format
            && TickWriter.FindMisleadingLabel(axis.Ticks, format, axis.Scale.RequestedTicks is null) is { } problem)
        {
            problems.Add(new(
                PlotDiagnosticCode.InvalidData,
                $"{problem} on the {axis.Channel} axis of the surface. Use a tick format with more decimal places, or choose other ticks.",
                channel: axis.Channel));
            valid = false;
        }

        return valid;
    }

    /// <summary>Finds ticks with room for every label, or reports each axis that has no room and returns null.</summary>
    private Placement? Place(ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        if (Reduce(out var touching, cancellationToken) is { } placement)
        {
            return placement;
        }

        // The size of the box depends on the labels of all three axes, so fewer ticks on another axis can make room.
        if (TryEveryChoice(cancellationToken) is { } other)
        {
            return other;
        }

        // Labels of two axes meet when one of the axes is too short for them. With no room for any box, look for an axis whose labels
        // alone leave none.
        var faulty = touching.Count > 0 ? touching.Keys.Select(pair => Shorter(pair.First, pair.Second)).ToHashSet()
            : Widen([]) is null ? []
            : _axes.Where(axis => Widen([.. ListTexts(0).Where(text => text.Axis == axis)]) is null).ToHashSet();
        foreach (var axis in _axes.Where(faulty.Contains))
        {
            Report(axis);
        }

        if (faulty.Count == 0)
        {
            problems.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The page of {_size.Width:G6} by {_size.Height:G6} has no room for the surface and its labels. Use a larger page or smaller text.")));
        }

        return null;

        static SurfaceAxis Shorter(SurfaceAxis first, SurfaceAxis second) => first.Length <= second.Length ? first : second;

        void Report(SurfaceAxis axis)
        {
            var labels = axis.Ticks.Length switch
            {
                0 => "its title",
                1 => "its tick label",
                _ => string.Create(CultureInfo.InvariantCulture, $"its {axis.Ticks.Length} tick labels"),
            };
            labels += axis.Title is not null && !axis.Ticks.IsEmpty ? " and its title" : "";
            problems.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The {axis.Channel} axis of the surface has no room for {labels} on the page of {_size.Width:G6} by {_size.Height:G6}, at a turn of {_surface.Turn:R}° and an elevation of {_surface.Elevation:R}°. Use another view, a larger page, smaller text, or fewer or shorter labels."),
                channel: axis.Channel));
        }
    }

    /// <summary>Starts with the most ticks, and gives up ticks on the axes whose labels touch until all labels have room.</summary>
    /// <param name="touching">The labels that still touch if no axis can give up more. It is empty if no box has room on the page.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    private Placement? Reduce(
        out Dictionary<(SurfaceAxis First, SurfaceAxis Second), int> touching, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            touching = [];
            for (var step = 0; step <= Steps; step++)
            {
                if (Widen(ListTexts(step * _lineHeight / Steps)) is not { } placement)
                {
                    continue;
                }

                var pairs = CountTouching(placement, cancellationToken);
                if (pairs.Count == 0)
                {
                    return placement;
                }

                // Moving the labels out can clear some pairs and not others. Only what it cannot clear needs fewer ticks.
                if (touching.Count == 0 || pairs.Values.Sum() < touching.Values.Sum())
                {
                    touching = pairs;
                }
            }

            // Give up ticks on one axis of each pair of labels that touch. On a page with no room at all, every axis gives up ticks.
            var crowded = touching.Count == 0 ? [.. _axes] : touching.Keys.Select(pair => Busier(pair.First, pair.Second)).ToHashSet();
            var changed = false;
            foreach (var axis in crowded)
            {
                changed |= axis.TakeFewerTicks();
            }

            if (!changed)
            {
                return null;
            }
        }

        static SurfaceAxis Busier(SurfaceAxis first, SurfaceAxis second) =>
            !second.HasFewerTicks || (first.HasFewerTicks && first.Ticks.Length >= second.Ticks.Length) ? first : second;
    }

    /// <summary>Finds the choice with the most ticks on all three axes together that has room, or returns null and changes no choice.</summary>
    private Placement? TryEveryChoice(CancellationToken cancellationToken)
    {
        var before = Array.ConvertAll(_axes, axis => axis.Choice);
        var choices =
            from x in Enumerable.Range(0, _axes[0].Choices.Length)
            from y in Enumerable.Range(0, _axes[1].Choices.Length)
            from z in Enumerable.Range(0, _axes[2].Choices.Length)
            orderby _axes[0].Choices[x].Length + _axes[1].Choices[y].Length + _axes[2].Choices[z].Length descending
            select new[] { x, y, z };
        foreach (var choice in choices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Choose(choice);
            for (var step = 0; step <= Steps; step++)
            {
                if (Widen(ListTexts(step * _lineHeight / Steps)) is { } placement
                    && CountTouching(placement, cancellationToken, onlyFirst: true).Count == 0)
                {
                    return placement;
                }
            }
        }

        Choose(before);
        return null;

        void Choose(int[] choice)
        {
            for (var i = 0; i < _axes.Length; i++)
            {
                _axes[i].Choice = choice[i];
            }
        }
    }

    /// <summary>Lists the labels and titles of the axes with their distances from the edges of the box.</summary>
    /// <param name="extra">How much farther than usual the labels of the floor are.</param>
    private List<PlacedText> ListTexts(double extra)
    {
        var texts = new List<PlacedText>();
        foreach (var axis in _axes)
        {
            var gap = axis.Ticks.IsEmpty ? 0 : FigureLayout.TickLength;
            gap += FigureLayout.Gap + (axis.IsVertical ? 0 : extra);
            var reach = 0.0;
            foreach (var tick in axis.Ticks)
            {
                var width = _text.Measure(tick.Label);
                texts.Add(new(axis, tick.Label, axis.At(tick.Fraction), axis.Beyond(gap, width, _lineHeight), width, _lineHeight, IsTitle: false));
                reach = Math.Max(reach, axis.Reach(width, _lineHeight));
            }

            if (axis.Title is not null)
            {
                var length = _text.Measure(axis.Title);
                var (width, height) = axis.IsVertical ? (_lineHeight, length) : (length, _lineHeight);
                var distance = axis.Ticks.IsEmpty ? gap : gap + reach + FigureLayout.Gap;
                texts.Add(new(axis, axis.Title, axis.Middle, axis.Beyond(distance, width, height), width, height, IsTitle: true));
            }
        }

        return texts;
    }

    /// <summary>Makes the box as wide as the page allows, or returns null when there is no room for a box one unit wide.</summary>
    private Placement? Widen(List<PlacedText> texts)
    {
        // Each part of the drawing moves in proportion to the width of the box, and a label keeps its size.
        var across = new List<Part>();
        var down = new List<Part>();
        foreach (var corner in SurfaceAxis.Corners)
        {
            var seen = _view.See(corner);
            across.Add(new(seen.Right, 0, 0));
            down.Add(new(seen.Down, 0, 0));
        }

        foreach (var text in texts)
        {
            across.Add(new(text.At.Right, text.Offset.X - (text.Width / 2), text.Offset.X + (text.Width / 2)));
            down.Add(new(text.At.Down, text.Offset.Y - (text.Height / 2), text.Offset.Y + (text.Height / 2)));
        }

        var room = BoxRoom;
        var width = Math.Min(Part.FindWidth(across, room.Width), Part.FindWidth(down, room.Height));

        // NaN, which huge text can give, fails this comparison too.
        if (!(width >= 1))
        {
            return null;
        }

        var (left, right) = Part.Extent(across, width);
        var (top, bottom) = Part.Extent(down, width);
        if (!(right - left <= room.Width + Slack && bottom - top <= room.Height + Slack))
        {
            return null;
        }

        return new(new(
            _view, width, new(room.X + ((room.Width - left - right) / 2), room.Y + ((room.Height - top - bottom) / 2))), texts);
    }

    /// <summary>Counts the pairs of labels that touch or are too close, for each pair of axes that has some.</summary>
    /// <param name="placement">The labels.</param>
    /// <param name="cancellationToken">Stops the count.</param>
    /// <param name="onlyFirst">Whether to stop at the first pair.</param>
    private static Dictionary<(SurfaceAxis First, SurfaceAxis Second), int> CountTouching(
        Placement placement, CancellationToken cancellationToken, bool onlyFirst = false)
    {
        var counts = new Dictionary<(SurfaceAxis First, SurfaceAxis Second), int>();
        var boxes = placement.Texts.ConvertAll(text => text.Box(placement.Projection));
        for (var i = 0; i < boxes.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var j = i + 1; j < boxes.Count; j++)
            {
                if (boxes[i].X < boxes[j].Right + Separation - Slack && boxes[j].X < boxes[i].Right + Separation - Slack
                    && boxes[i].Y < boxes[j].Bottom + Separation - Slack && boxes[j].Y < boxes[i].Bottom + Separation - Slack)
                {
                    var pair = (placement.Texts[i].Axis, placement.Texts[j].Axis);
                    counts[pair] = counts.GetValueOrDefault(pair) + 1;
                    if (onlyFirst)
                    {
                        return counts;
                    }
                }
            }
        }

        return counts;
    }

    private Picture Draw(
        Placement placement, FigureStyle style, ImmutableArray<PlotDiagnostic>.Builder problems, out ImmutableArray<PlacedLabel> labels,
        CancellationToken cancellationToken)
    {
        var theme = style.Theme;
        var projection = placement.Projection;
        var builder = new PictureBuilder(_size);
        builder.FillRectangle(new(0, 0, _size.Width, _size.Height), PanelPainter.Page(style));
        SurfacePainter.PaintBox(builder, projection, Positions(_axes[0]), Positions(_axes[1]), Positions(_axes[2]), theme);

        // Without a value there is no limit to place, and nothing to draw.
        if (_axes[0].Box is { } x && _axes[1].Box is { } y && _axes[2].Box is { } z)
        {
            var box = new SurfaceBox(x, y, z);
            CheckPositions(box, problems);
            CheckLimits(z, problems, cancellationToken);
            var color = _surface.Color is { } custom ? Rgba32.FromRgb(custom.R, custom.G, custom.B) : SurfacePainter.DefaultColor;
            SurfacePainter.PaintSurface(builder, new(_surface.Grid, box), projection, color, cancellationToken);
        }

        // Nothing inside the box is in front of these edges. Draw them last, so that no cell covers half of one.
        SurfacePainter.PaintAxes(builder, projection, _axes, theme);
        labels = PlaceLabels(placement);
        foreach (var label in labels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _text.Draw(builder, label, PanelPainter.Ink(theme));
        }

        return builder.Build();

        static double[] Positions(SurfaceAxis axis) => [.. axis.Ticks.Select(tick => axis.PositionOf(tick.Fraction))];
    }

    private ImmutableArray<PlacedLabel> PlaceLabels(Placement placement)
    {
        var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
        for (var i = 0; i < _title.Lines.Length; i++)
        {
            var line = _title.Lines[i];
            var length = _text.Measure(line);
            Add(LabelRole.FigureTitle, line, new((_size.Width - length) / 2, Room.Y + (i * _lineHeight), length, _lineHeight));
        }

        foreach (var text in placement.Texts)
        {
            Add(text.IsTitle ? text.Axis.TitleRole : text.Axis.TickRole, text.Text, text.Box(placement.Projection));
        }

        return labels.DrainToImmutable();

        // A title that reads upward has its baseline start at the bottom of its box, with the ascent on the left.
        void Add(LabelRole role, string text, RectD box) => labels.Add(new(
            role, text, role == LabelRole.ZTitle ? new(box.X + _text.Ascent, box.Bottom) : new(box.X, box.Y + _text.Ascent), box)
        {
            IsTurned = role == LabelRole.ZTitle,
        });
    }

    /// <summary>Warns when rounding puts two positions of the grid, or its lowest and highest values, in one place.</summary>
    private void CheckPositions(SurfaceBox box, ImmutableArray<PlotDiagnostic>.Builder problems)
    {
        var grid = _surface.Grid;
        Check("x", box.X, grid.X.Values.AsSpan());
        Check("y", box.Y, grid.Y.Values.AsSpan());

        // Two values of a surface can differ by only a rounding error, and then look equal as they should.
        if (grid.Lowest is { } lowest && grid.Highest is { } highest)
        {
            Check("z", box.Z, [grid.Values.Values[lowest], grid.Values.Values[highest]]);
        }

        void Check(string channel, PlotScale scale, ReadOnlySpan<double> values)
        {
            for (var i = 1; i < values.Length; i++)
            {
                if (values[i - 1] != values[i] && scale.PlaceNumber(values[i - 1], out var previous) == 0
                    && scale.PlaceNumber(values[i], out var position) == 0 && previous == position)
                {
                    problems.Add(new(PlotDiagnosticCode.PrecisionLoss, "Distinct values share a position on the page.", channel: channel));
                    return;
                }
            }
        }
    }

    /// <summary>Warns when fixed limits leave out values, and names the one farthest outside.</summary>
    private void CheckLimits(PlotScale scale, ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        var grid = _surface.Grid;
        var outside = 0;
        for (var i = 0; i < grid.Values.Values.Length; i++)
        {
            outside += grid.Values.IsValid(i) && scale.PlaceNumber(grid.Values.Values[i], out _) != 0 ? 1 : 0;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (outside == 0)
        {
            return;
        }

        // Measure along the axis, as a reader sees it. Of equal values, the grid gives the first in row order.
        var (lowest, highest) = (grid.Lowest!.Value, grid.Highest!.Value);
        var order = CompareDistances(
            _surface.Z.Kind, scale.Domain, ExactNumber.FromDouble(grid.Values.Values[lowest]), ExactNumber.FromDouble(grid.Values.Values[highest]));
        var farthest = order > 0 || (order == 0 && lowest < highest) ? lowest : highest;
        var others = outside - 1;
        var rest = others switch
        {
            0 => "No other value is outside them.",
            1 => "One other value is outside them.",
            _ => string.Create(CultureInfo.InvariantCulture, $"{others} other values are outside them."),
        };
        problems.Add(new(
            PlotDiagnosticCode.OutsideLimits,
            string.Create(
                CultureInfo.InvariantCulture,
                $"The limits of the z axis, {scale.Domain.Describe()}, cut the surface. Farthest outside them is the value {grid.Values.Values[farthest]:R} at {_surface.Describe(farthest)}. {rest}"),
            channel: "z",
            row: farthest));
    }

    /// <summary>
    /// Says whether the lowest value is farther below the limits than the highest is above them, along the axis. The result is positive if
    /// it is, zero for a tie and otherwise negative.
    /// </summary>
    /// <remarks>
    /// Logarithms and roots round, which can hide a tie. Compare without them. With limits s and e and values l and h, the question
    /// is whether f(s) − f(l) exceeds f(h) − f(e), so whether f(s) + f(e) exceeds f(l) + f(h).
    /// </remarks>
    private static int CompareDistances(ScaleKind kind, PreparedDomain limits, ExactNumber lowest, ExactNumber highest)
    {
        var (ends, values) = (limits.Start * limits.End, lowest * highest);
        if (kind == ScaleKind.Log10)
        {
            return ends.CompareTo(values);
        }

        var sums = limits.Start + limits.End - (lowest + highest);
        if (kind != ScaleKind.SquareRoot)
        {
            return sums.Sign;
        }

        // The square of √s + √e is s + e + 2√(se). So find the sign of sums + 2(√ends − √values).
        var roots = ends.CompareTo(values);
        if (sums.Sign * roots >= 0)
        {
            return sums.IsZero ? roots : sums.Sign;
        }

        // The two parts have opposite signs, so the larger one decides. Compare sums² with 4(√ends − √values)², which is
        // 4(ends + values) − 8√(ends × values). Move the root to one side and square again.
        var four = ExactNumber.FromInteger(4);
        var rest = (four * (ends + values)) - (sums * sums);
        var product = ExactNumber.FromInteger(64) * ends * values;
        var larger = rest.Sign < 0 ? 1 : product.CompareTo(rest * rest);
        return larger > 0 ? sums.Sign : larger < 0 ? roots : 0;
    }

    /// <summary>A box of some width on the page, with its labels.</summary>
    private sealed record Placement(SurfaceProjection Projection, List<PlacedText> Texts);

    /// <summary>A label or a title and its place beside the box.</summary>
    /// <param name="Axis">The axis that it belongs to.</param>
    /// <param name="Text">The text.</param>
    /// <param name="At">The point of the axis that it belongs to, in a box one unit wide.</param>
    /// <param name="Offset">From that point to the middle of the text, in units of the page.</param>
    /// <param name="Width">The width on the page.</param>
    /// <param name="Height">The height on the page.</param>
    /// <param name="IsTitle">Whether it is the title of the axis.</param>
    private sealed record PlacedText(
        SurfaceAxis Axis, string Text, SeenPoint At, (double X, double Y) Offset, double Width, double Height, bool IsTitle)
    {
        public RectD Box(SurfaceProjection projection)
        {
            var point = projection.ToPage(At);
            return new(point.X + Offset.X - (Width / 2), point.Y + Offset.Y - (Height / 2), Width, Height);
        }
    }

    /// <summary>Part of the drawing along one direction of the page.</summary>
    /// <param name="Place">Where it is in a box one unit wide.</param>
    /// <param name="Before">How far it starts from there, in units of the page. It is negative to the left or above.</param>
    /// <param name="After">How far it ends from there.</param>
    private readonly record struct Part(double Place, double Before, double After)
    {
        public static (double Start, double End) Extent(List<Part> parts, double width) =>
            (parts.Min(part => (part.Place * width) + part.Before), parts.Max(part => (part.Place * width) + part.After));

        /// <summary>Finds the widest box for which all parts fit in the room. The result is not positive when there is none.</summary>
        /// <remarks>
        /// The first and the last part limit the width, but which parts these are depends on the width. Start too wide. The two parts
        /// that are then outermost give a smaller width, and each width after it is smaller again until the parts fit.
        /// </remarks>
        public static double FindWidth(List<Part> parts, double room)
        {
            var width = room / (parts.Max(part => part.Place) - parts.Min(part => part.Place));
            while (width > 0)
            {
                var first = parts.MinBy(part => (part.Place * width) + part.Before);
                var last = parts.MaxBy(part => (part.Place * width) + part.After);
                if (((last.Place - first.Place) * width) + last.After - first.Before <= room)
                {
                    return width;
                }

                // Two parts that come no closer leave no room at any width.
                if (!(last.Place > first.Place))
                {
                    return 0;
                }

                var next = (room - last.After + first.Before) / (last.Place - first.Place);
                if (!(next < width))
                {
                    return width;
                }

                width = next;
            }

            return width;
        }
    }
}
