// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.ExceptionServices;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Chooses the ticks and the margins of a prepared figure, then draws it. It never sees the figure itself.</summary>
/// <remarks>
/// <para>
/// Working inward from an edge of the page, there is a title, then the tick labels, then the plot area. A title has a strip of
/// its own. The labels of the vertical axis end above those of the horizontal axis. Only neighboring labels can then overlap.
/// </para>
/// <para>
/// <b>The rule.</b> Try automatic steps that give at least two ticks. Count axes can have fewer because
/// their automatic ticks fall on whole numbers. Keep every visible tick the caller chose.
/// A label counts for the room that it really takes: one that is well inside the plot area needs none
/// beside it. A larger page can therefore never be refused when a smaller one is not, except for a label of a text layer, which
/// gets no room of its own.
/// </para>
/// </remarks>
internal sealed partial class FigureLayout
{
    // Distances in units of the page.
    internal const double Padding = 8;
    internal const double TickLength = 5;
    internal const double Gap = 4;

    // From the plot area or the color bar to a legend on its right.
    private const double LegendDistance = Padding + Gap;

    private const int MaxAttempts = 3;
    private const int MaxIntervals = TickWriter.MaxIntervals;
    private const int MinIntervals = 4;

    // Lengths that differ by less than this are equal. It is far more than rounding can add on a page that anyone can see, and far
    // less than anyone can see.
    internal const double Slack = 1e-6;

    // The room for each interval at first, as a multiple of the height of a line.
    private const double LinesPerInterval = 4;

    // What the size belongs to, for messages: the page, or a panel when several share the page.
    private readonly string _place;
    private readonly string? _title;
    private readonly PreparedPanel _panel;

    // The page or the cell, and the part of it that the color bar and a legend on the right leave.
    private readonly SizeD _page;
    private readonly SizeD _size;
    private readonly ColorBarLayout? _bar;
    private readonly TextMeasurer _text;
    private readonly TickWriter _ticks;
    private readonly double _lineHeight;
    private readonly LegendLayout _legend;

    // The strip for the legend, with the gap before it. Without a legend beside this panel or one that it must align with, the
    // second is zero.
    private readonly double _legendStrip;
    private readonly double _legendSide;
    private readonly double _colorStrip;

    // The least distance from the plot area to each edge.
    private readonly (double X, double Y) _edge;

    private readonly TitleLines _titleLines;
    private readonly TitleLines _xTitleLines;
    private readonly TitleLines _yTitleLines;

    // The strips for the three titles, each with the gap after it. A strip without a title has no height.
    private readonly double _titleStrip;
    private readonly double _xTitleStrip;
    private readonly double _yTitleStrip;

    private FigureLayout(
        string place, string? title, PreparedPanel panel, SizeD size, TextMeasurer text, ImmutableArray<LegendEntry> legend,
        LegendRequest request, (double X, double Y) edge, bool sharedColors = false, double colorStrip = 0, double legendSide = 0)
    {
        _place = place;
        _title = title;
        _panel = panel;
        _page = size;
        _size = size;
        _text = text;
        _ticks = new(text);
        _lineHeight = text.Ascent + text.Descent;
        _edge = edge;

        // The strip of each title shortens the room for the next.
        _titleLines = TitleLines.Break(title, TitleRow.Length, text);
        _titleStrip = Strip(_titleLines);
        _legend = LegendLayout.Arrange(legend, request, (TitleRow.Length, LegendColumn.Length), text);
        _legendStrip = request.Placement == LegendPlacement.Below ? _legend.Height : 0;
        _legendSide = Math.Max(legendSide, request.Placement == LegendPlacement.Right && !_legend.IsEmpty ? _legend.Width + LegendDistance : 0);
        if (panel.ColorBar is { IsEmpty: false } bar && !sharedColors)
        {
            _bar = new(bar, $"panel '{panel.Key}'", text, YTitleColumn.Length);
        }

        _colorStrip = Math.Max(colorStrip, _bar is null ? 0 : _bar.Width + BarGap);

        // Written so that NaN, which huge text can give, leaves nothing.
        var width = size.Width - _colorStrip - _legendSide;
        _size = new(width > 0 ? width : 0, size.Height);
        _yTitleLines = TitleLines.Break(panel.Y.Title, YTitleColumn.Length, text);
        _yTitleStrip = Strip(_yTitleLines);
        _xTitleLines = TitleLines.Break(panel.X.Title, XTitleRow.Length, text);
        _xTitleStrip = Strip(_xTitleLines);

        double Strip(TitleLines content)
        {
            return content.Lines.IsEmpty ? 0 : content.Height(_lineHeight) + Gap;
        }
    }

    /// <summary>Returns the layout with any warnings, or null if a problem prevents drawing.</summary>
    public static PlotLayout? Create(
        PreparedFigure figure, SizeD size, TextMeasurer text, out ImmutableArray<PlotDiagnostic> faults,
        CancellationToken cancellationToken = default)
    {
        if (figure.Surface is { } surface)
        {
            return SurfaceLayout.Create(figure, surface, size, text, out faults, cancellationToken);
        }

        var layout = Create(figure, size, text, compact: false, out faults, cancellationToken);

        // A legend that is easier to read can leave too little room for the rest. Then try the smallest one.
        return layout is null && !figure.Style.HidesLegend
            && figure.Panels.Any(panel => panel.Layers.Any(layer => !string.IsNullOrWhiteSpace(layer.Title)))
            && faults.Any(fault => fault.Code == PlotDiagnosticCode.NotEnoughSpace)
            ? Create(figure, size, text, compact: true, out faults, cancellationToken)
            : layout;
    }

    private static PlotLayout? Create(
        PreparedFigure figure, SizeD size, TextMeasurer text, bool compact, out ImmutableArray<PlotDiagnostic> faults,
        CancellationToken cancellationToken)
    {
        var request = new LegendRequest(figure.Style.LegendPlacement, compact);
        if (figure.Shape != GridShape.Single)
        {
            return CreateGrid(figure, size, text, request, out faults, cancellationToken);
        }

        var panel = CreatePanel("page", figure.Title, figure.Panels[0], new(0, 0, size.Width, size.Height), text, figure.Style, request,
            PanelPainter.Page(figure.Style), out faults, cancellationToken);
        return panel is null ? null : new(panel.Picture, [panel.Panel], panel.Labels, faults, figure);
    }

    private sealed record DrawnPanel(
        Picture Picture, PanelLayout Panel, ImmutableArray<PlacedLabel> Labels, ImmutableArray<PlotDiagnostic> Diagnostics);

    private static DrawnPanel? CreatePanel(
        string place, string? title, PreparedPanel panel, RectD bounds, TextMeasurer text, FigureStyle style,
        LegendRequest request, Rgba32 page, out ImmutableArray<PlotDiagnostic> faults,
        CancellationToken cancellationToken, GridSharing sharing = default, (FigureLayout Layout, Margins Margins)? aligned = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var problems = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var valid = Check(title, null);
        valid &= Check(panel.X.Title, "x");
        valid &= Check(panel.Y.Title, "y");
        // A hidden legend has no entries, but its series still need a check of their styles.
        var series = sharing.Legend ? [] : LegendEntry.Group(panel.Layers);
        var legend = style.HidesLegend ? [] : series;
        foreach (var entry in legend)
        {
            valid &= Check(entry.Layer.Title, "legend");
        }

        var size = new SizeD(bounds.Width, bounds.Height);
        var layout = aligned?.Layout ?? new FigureLayout(place, title, panel, size, text, legend, request, FindEdges(panel), sharing.Colors);
        var margins = aligned?.Margins ?? layout.ChooseOwnMargins();
        // A new tick step can introduce a taller glyph or a fallback font. The measured height can only grow.
        while (aligned is null && layout._lineHeight < text.Ascent + text.Descent)
        {
            layout = new FigureLayout(place, title, panel, size, text, legend, request, layout._edge, sharing.Colors);
            margins = layout.ChooseOwnMargins();
        }

        foreach (var tick in margins.X.Ticks)
        {
            valid &= Check(tick.Label, "x");
        }

        foreach (var tick in margins.Y.Ticks)
        {
            valid &= Check(tick.Label, "y");
        }

        if (layout.PlaceColorBar(margins) is { } bar)
        {
            valid &= layout._bar!.Check(bar, panel.Key, problems);
        }

        var errors = layout.FindFaults(margins);
        problems.AddRange(errors);
        if (!valid || !errors.IsEmpty)
        {
            faults = problems.DrainToImmutable();
            return null;
        }

        var result = layout.Draw(margins, bounds, style, page, series, problems, cancellationToken);
        faults = result?.Diagnostics ?? problems.DrainToImmutable();
        return result;

        bool Check(string? label, string? channel)
        {
            return string.IsNullOrWhiteSpace(label) || text.Check(label, channel is null ? null : panel.Key, channel, problems);
        }
    }

    /// <summary>Finds how far from each edge the plot area must stay to keep a marker on a limit inside its cell.</summary>
    /// <remarks>The padding is enough for a marker of the default size.</remarks>
    private static (double X, double Y) FindEdges(PreparedPanel panel)
    {
        var edge = Padding;
        foreach (var layer in panel.Layers)
        {
            if (layer.UsesPoints && !layer.Runs.IsEmpty)
            {
                edge = Math.Max(edge, PanelPainter.Symbol(layer).Reach + Marker.OutlineWidth);
            }
        }

        return (edge, edge);
    }

    private bool HasXTicks => _panel.X.Domain is not null && _panel.X.RequestedTicks is not { IsEmpty: true };

    private double BottomStrip(NameShape names) => _legendStrip + _xTitleStrip + XLabelHeight(names);

    private double BelowAxis => HasXTicks ? TickLength + Gap : 0;

    private Margins ChooseMargins(SharedSpace? space, AxisRequest? request, NameShape names)
    {
        var (mostX, mostY) = (request?.MostX ?? double.PositiveInfinity, request?.MostY ?? double.PositiveInfinity);

        // The labels of the vertical axis are all one line high, so its ticks can be settled first.
        var highest = Padding + _titleStrip;
        var top = Math.Max(highest, _edge.Y);
        var strip = space?.Bottom ?? BottomStrip(names);
        var bottom = _size.Height - Padding - strip;
        var below = Math.Max(space?.Below ?? BelowAxis, _edge.Y - Padding - strip);
        var y = request?.Y is { } settled ? FitY(settled) : Fit(
            _panel.Y,
            Math.Min(bottom - below - top, mostY),
            FitY,
            domain => _ticks.ListSparse(domain, _panel.Y).MinBy(ticks => PageFor(HalvesY(ticks), RoomY(ticks), highest, top, below)));

        if (space?.Narrow == true)
        {
            y = FindNarrowest(y);
        }

        var first = Padding + (space?.YTitle ?? _yTitleStrip);
        var x = FitX(first, StartX(y), names, most: mostX, settled: request?.X);
        if (!x.Fits && space is null)
        {
            // Shorter vertical labels also help category axes and axes without ticks.
            y = FindNarrowest(y);
            x = FitX(first, StartX(y), names, x.Ticks, mostX, request?.X);
        }

        // A low label of the vertical axis can reach past the plot area. The horizontal labels go below it.
        var reach = y.Ticks.IsEmpty ? 0 : (_lineHeight / 2) - ((_panel.Y.Reversed ? 1 - y.Ticks[^1].Fraction : y.Ticks[0].Fraction) * y.Length);
        return new(Math.Max(TickLength + Gap, reach), x, y) { Names = names };

        AxisFit FitY(ImmutableArray<Tick> ticks)
        {
            return Stretch(ticks, HalvesY(ticks), RoomY(ticks), highest, top, bottom, below, mostY);
        }

        double StartX(AxisFit axis)
        {
            return Math.Max(_edge.X, space?.Left is { } margin ? Padding + margin : first + YLabelWidth(axis));
        }

        // Of the ticks that fit, this keeps the present ones if no others have shorter labels, and then prefers more ticks.
        AxisFit FindNarrowest(AxisFit axis)
        {
            return _panel.Y.Domain is not { } domain || !_panel.Y.Categories.IsEmpty || _panel.Y.RequestedTicks is not null || request?.Y is not null
                ? axis
                : _ticks.ListSparse(domain, _panel.Y).Reverse().Select(FitY).Where(other => other.Fits || !axis.Fits)
                    .Prepend(axis).MinBy(other => WidthY(other.Ticks))!;
        }
    }

    private AxisFit FitX(
        double first, double left, NameShape names, ImmutableArray<Tick>? retry = null, double most = double.PositiveInfinity,
        ImmutableArray<Tick>? settled = null)
    {
        var right = _size.Width - Padding;
        var after = _edge.X - Padding;
        if (names != NameShape.OneLine && HasNames && settled is not { IsEmpty: true })
        {
            return FitNames(names, first, left, right, after, most);
        }

        if (settled is { } same)
        {
            return Arrange(same);
        }

        if (retry is { } ticks)
        {
            // A retry can change automatic ticks only.
            return Arrange(_panel.X.Domain is { } domain && _panel.X.Categories.IsEmpty && _panel.X.RequestedTicks is null
                ? ChooseLeastX(domain)
                : ticks);
        }

        return Fit(_panel.X, Math.Min(right - after - left, most), Arrange, ChooseLeastX);

        AxisFit Arrange(ImmutableArray<Tick> values) =>
            Stretch(values, HalvesX(values), RoomX(values), first, left, right, after, most);

        // The fewest ticks do not always need the least room, because the labels of a step of 2.5 are longer than those of 2.
        ImmutableArray<Tick> ChooseLeastX(PreparedDomain domain) =>
            _ticks.ListSparse(domain, _panel.X).MinBy(values => PageFor(HalvesX(values), RoomX(values), first, left, after));
    }

    private double YLabelWidth(AxisFit axis) => axis.Ticks.IsEmpty ? 0 : WidthY(axis.Ticks) + Gap + TickLength;

    private double WidthY(ImmutableArray<Tick> ticks)
    {
        return ticks.IsEmpty ? 0 : ticks.Max(tick => _text.Measure(tick.Label));
    }

    /// <summary>Lists how far along the axis each label is, from the left, with half of its length.</summary>
    private (double Share, double Half)[] HalvesX(ImmutableArray<Tick> ticks)
    {
        return [.. ticks.Select(tick => (_panel.X.Reversed ? 1 - tick.Fraction : tick.Fraction, _text.Measure(tick.Label) / 2))];
    }

    /// <summary>Lists how far along the axis each label is, from the top, with half of its height.</summary>
    private (double Share, double Half)[] HalvesY(ImmutableArray<Tick> ticks)
    {
        return [.. ticks.Select(tick => (_panel.Y.Reversed ? tick.Fraction : 1 - tick.Fraction, _lineHeight / 2))];
    }

    private double RoomX(ImmutableArray<Tick> ticks)
    {
        // Half a line between labels stops two numbers from looking like one.
        return Room(ticks, i => _text.Measure(ticks[i].Label), _lineHeight / 2);
    }

    private double RoomY(ImmutableArray<Tick> ticks)
    {
        return Room(ticks, _ => _lineHeight, 0);
    }

    /// <summary>
    /// Keeps every requested tick. For automatic ticks, tries fewer ticks each time until the labels fit.
    /// A numeric axis has at most three attempts, and a time axis tries each of its choices.
    /// The last attempt has the ticks that need the least room.
    /// </summary>
    /// <param name="scale">The scale, possibly without limits.</param>
    /// <param name="length">About how long the axis will be.</param>
    /// <param name="arrange">Finds the length of the axis and the length that some ticks need.</param>
    /// <param name="chooseLast">Finds the ticks that need the smallest page, without a layout.</param>
    private AxisFit Fit(
        PreparedScale scale,
        double length,
        Func<ImmutableArray<Tick>, AxisFit> arrange,
        Func<PreparedDomain, ImmutableArray<Tick>> chooseLast)
    {
        if (scale.Domain is not { } domain)
        {
            return arrange([]);
        }

        if (_ticks.Requested(scale, domain) is { } requested)
        {
            return arrange(requested);
        }

        if (!scale.Categories.IsEmpty)
        {
            return arrange(ListCategories(scale));
        }

        // The length can be negative, and huge text can make this NaN. Both give the fewest intervals.
        var wanted = length / (LinesPerInterval * _lineHeight);
        var intervals = wanted >= MinIntervals ? (int)Math.Min(wanted, MaxIntervals) : MinIntervals;
        if (scale.Kind == ScaleKind.Utc)
        {
            foreach (var ticks in _ticks.ListUtc(domain, intervals, scale.TickFormat))
            {
                var candidate = arrange(ticks);
                if (candidate.Fits)
                {
                    return candidate;
                }
            }

            return arrange(chooseLast(domain));
        }

        if (scale.TickFormat is { } chosen)
        {
            // A format can rule out steps in the middle, so try each one that is left from fine to coarse.
            return _ticks.ListExact(domain, scale, chosen).Where(ticks => ticks.Length <= intervals + 1)
                .Select(arrange).FirstOrDefault(candidate => candidate.Fits) ?? arrange(chooseLast(domain));
        }

        var fit = arrange(_ticks.Localize(Ticks.Choose(domain, intervals, scale.Kind, scale.WholeNumbers)));
        for (var attempt = 2; attempt < MaxAttempts && !fit.Fits; attempt++)
        {
            intervals /= 2;
            fit = arrange(_ticks.Localize(Ticks.Choose(domain, intervals, scale.Kind, scale.WholeNumbers)));
        }

        return fit.Fits ? fit : arrange(chooseLast(domain));
    }

    /// <summary>Finds the longest axis that leaves every label its room, and where it starts.</summary>
    /// <remarks>
    /// A label at a share s of an axis that starts at a and has the length n reaches from a + sn − h to a + sn + h. That must lie
    /// between two fixed places, and so must the axis. Each pair of these conditions, one for each side, leaves no a when n is too
    /// long, and the result is the smallest of those lengths. It is negative when there is no room at all.
    /// </remarks>
    /// <param name="ticks">The ticks to place.</param>
    /// <param name="labels">The share and the half length of each label.</param>
    /// <param name="required">The shortest axis that separates the labels.</param>
    /// <param name="first">Where a label can start.</param>
    /// <param name="start">Where the axis can start. It is not before <paramref name="first"/>.</param>
    /// <param name="end">Where a label must end.</param>
    /// <param name="after">How far before that the axis must end.</param>
    /// <param name="most">The greatest length that the axis may have. A shorter axis goes in the middle of the longest one.</param>
    private static AxisFit Stretch(
        ImmutableArray<Tick> ticks, (double Share, double Half)[] labels, double required,
        double first, double start, double end, double after, double most)
    {
        // A single tick has no neighbor to constrain the span of its label.
        if (labels.Length == 1 && (2 * labels[0].Half) > end - first + Slack)
        {
            return new(ticks, first, end - first, 2 * labels[0].Half);
        }

        var length = end - after - start;
        foreach (var (share, half) in labels)
        {
            Limit(end - start - half, share);
            Limit(end - after - first - half, 1 - share);
        }

        // When adjacent labels fit, only the outer two can span the page. A category axis can have many labels.
        if (labels.Length > 1)
        {
            Limit(end - first - labels[0].Half - labels[^1].Half, Math.Abs(labels[0].Share - labels[^1].Share));
        }

        var from = FindStart(labels, first, start, length);
        if (length > most)
        {
            // The labels keep their size, so the middle can leave too little room for one. Then move the axis just far enough.
            var latest = end - labels.Select(label => (label.Share * most) + label.Half).Append(most + after).Max();
            var middle = from + ((length - most) / 2);
            return new(ticks, Math.Max(FindStart(labels, first, start, most), Math.Min(middle, latest)), most, required) { IsShortened = true };
        }

        return new(ticks, from, length, required);

        // At an endpoint, shortening the axis cannot make up for missing room beside its label.
        void Limit(double room, double share)
        {
            if (share > 0)
            {
                length = Math.Min(length, room / share);
            }
            else if (room < -Slack)
            {
                length = Math.Min(length, room);
            }
        }
    }

    /// <summary>Finds where an axis of some length must start, so that no label starts too soon.</summary>
    private static double FindStart((double Share, double Half)[] labels, double first, double start, double length)
    {
        return labels.Select(label => first + label.Half - (label.Share * length)).Append(start).Max();
    }

    /// <summary>
    /// Finds the smallest value of the end in <see cref="Stretch"/> for which an axis can have a length. A longer axis never needs a
    /// smaller page, because the labels are already far enough apart at this length.
    /// </summary>
    private static double PageFor((double Share, double Half)[] labels, double length, double first, double start, double after)
    {
        return FindStart(labels, first, start, length)
            + labels.Select(label => (label.Share * length) + label.Half).Append(length + after).Max();
    }

    /// <summary>Finds the shortest axis on which the labels do not touch. It is at least 1 unit long.</summary>
    private static double Room(ImmutableArray<Tick> ticks, Func<int, double> measure, double gap)
    {
        var room = 1.0;
        for (var i = 1; i < ticks.Length; i++)
        {
            var distance = ticks[i].Fraction - ticks[i - 1].Fraction;
            if (distance <= 0)
            {
                // No axis length can restore the order lost in projection.
                return double.PositiveInfinity;
            }

            var needed = ((measure(i - 1) + measure(i)) / 2) + gap;
            room = Math.Max(room, needed / distance);
        }

        return room;
    }

    private ImmutableArray<PlotDiagnostic> FindFaults(Margins margins)
    {
        // Check everything, so that one fault does not hide another.
        var faults = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        CheckTitle("title of the figure", _title, _titleLines, false, null, "width", TitleRow.Length);
        CheckTitle(
            $"title of the x axis of panel '{_panel.Key}'", _panel.X.Title, _xTitleLines, _panel.X.HasColumnTitle, "x", "width", XTitleRow.Length);
        CheckTitle(
            $"title of the y axis of panel '{_panel.Key}'", _panel.Y.Title, _yTitleLines, _panel.Y.HasColumnTitle, "y", "height",
            YTitleColumn.Length);
        foreach (var (entry, lines) in _legend.TooWide)
        {
            Report(
                "legend", $"The legend entry, '{MessageText.Describe(entry.Layer.Title!)}',", lines.Need, DescribeRoom("width", lines), _legend.TextRoom);
        }

        if (_legend.IsTooHigh)
        {
            Report("legend", $"The legend of panel '{_panel.Key}'", _legend.Height - Gap, "height", LegendColumn.Length);
        }

        // If the vertical labels alone fill the page, check whether x would still fail without them.
        var x = margins.X;
        var labelRoom = XTitleRow.Length - TickLength - Gap - 1;
        if (!x.Fits && _panel.Y.RequestedTicks is { IsEmpty: false } && WidthY(margins.Y.Ticks) > labelRoom + Slack)
        {
            Report("y", $"The y tick labels of panel '{_panel.Key}'", WidthY(margins.Y.Ticks), "width", labelRoom);
            x = FitX(XTitleRow.Start, Math.Max(_edge.X, XTitleRow.Start), margins.Names);
        }

        CheckAxis("x", "width", x, _panel.X);
        if (x.Fits && !margins.Y.Fits && FindTallName(margins) is { } tall)
        {
            Report("x", $"The category '{MessageText.Describe(tall.Name)}' on the x axis of panel '{_panel.Key}'",
                tall.Need, "height to read upward", tall.Room);
        }
        else
        {
            CheckAxis("y", "height", margins.Y, _panel.Y);
        }

        if (PlaceColorBar(margins) is { } bar)
        {
            _bar!.FindFaults(bar, _panel.Key, _place, _page, faults);
        }

        return faults.DrainToImmutable();

        void CheckTitle(string name, string? title, TitleLines lines, bool isColumnName, string? channel, string direction, double room)
        {
            if (!lines.Fits)
            {
                // The caller may not know where such a title comes from, or that it can go.
                var advice = isColumnName
                    ? $" The title is the name of a column. Replace it with {nameof(Axis)}.{nameof(Axis.WithTitle)}, or hide it with an empty title."
                    : "";
                Report(channel, $"The {name}, '{MessageText.Describe(title!)}',", lines.Need, DescribeRoom(direction, lines), room, advice);
            }
        }

        void CheckAxis(string channel, string direction, AxisFit axis, PreparedScale scale)
        {
            if (!axis.Fits)
            {
                for (var i = 1; i < axis.Ticks.Length; i++)
                {
                    if (axis.Ticks[i].Fraction <= axis.Ticks[i - 1].Fraction)
                    {
                        faults.Add(new(PlotDiagnosticCode.PrecisionLoss,
                            $"Two ticks of the {channel} axis of panel '{_panel.Key}' coincide or change order after projection.",
                            _panel.Key, null, channel));
                        return;
                    }
                }
            }

            if (scale.TickFormat is { } format && TickWriter.FindMisleadingLabel(axis.Ticks, format, scale.RequestedTicks is null) is { } problem)
            {
                faults.Add(new(
                    PlotDiagnosticCode.InvalidData,
                    $"{problem} on the {channel} axis of panel '{_panel.Key}'. {format.Remedy}",
                    _panel.Key, null, channel));
                return;
            }

            if (!axis.Fits)
            {
                var reason = axis.Ticks.IsEmpty ? "" : $" to show {axis.Ticks.Length} tick labels{(axis.ReadsUpward ? " that read upward" : "")}";
                var advice = axis.IsShortened ? " Equal units shorten this axis to match the other one." : "";
                Report(channel, $"The {channel} axis of panel '{_panel.Key}'", axis.Room, $"{direction}{reason}", axis.Length, advice);
            }
        }

        void Report(string? channel, string subject, double need, string what, double room, string advice = "")
        {
            // The title of the figure and the legend have the full width. Everything else is beside the color bar and a legend on the right.
            var (place, size) = channel is null or "legend" ? (_place, _page) : (Beside, _size);
            faults.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                DescribeNeed(subject, need, what, place, size, room) + advice,
                channel is null ? null : _panel.Key,
                null,
                channel));
        }
    }

    internal static string DescribeRoom(string direction, TitleLines lines) =>
        lines.Tried == 1 ? direction : string.Create(CultureInfo.InvariantCulture, $"{direction} on {lines.Tried} lines");

    // Round away from each other, so that the message never shows room for what does not fit.
    internal static string DescribeNeed(string subject, double need, string what, string place, SizeD size, double room) => string.Create(
        CultureInfo.InvariantCulture,
        $"{subject} needs {Math.Ceiling(need):G6} {(need > 1 ? "units" : "unit")} of {what}, but the {place} of {size.Width:G6} by {size.Height:G6} leaves {Math.Max(Math.Floor(room), 0):G6}. Use a larger page or smaller text.");

    // What the size of the axes belongs to, for messages.
    private string Beside => (_colorStrip > 0, _legendSide > 0) switch
    {
        (false, false) => _place,
        (true, false) => "space beside the color bar",
        (false, true) => "space beside the legend",
        _ => "space beside the color bar and the legend",
    };

    // The three strips for titles. None of them overlaps another.
    private (double Start, double Length) TitleRow => (Padding, _page.Width - (2 * Padding));

    private (double Start, double Length) XTitleRow =>
        (Padding + _yTitleStrip, _size.Width - (2 * Padding) - _yTitleStrip);

    private (double Start, double Length) YTitleColumn =>
        (Padding + _titleStrip, LegendColumn.Length - _legendStrip);

    // The room for a legend beside the plot. A legend below it shares this room with the plot.
    private (double Start, double Length) LegendColumn =>
        (Padding + _titleStrip, _size.Height - (2 * Padding) - _titleStrip);

    private DrawnPanel? Draw(
        Margins margins, RectD bounds, FigureStyle style, Rgba32 page, ImmutableArray<LegendEntry> series,
        ImmutableArray<PlotDiagnostic>.Builder diagnostics, CancellationToken cancellationToken)
    {
        var area = new RectD(margins.X.Start, margins.Y.Start, margins.X.Length, margins.Y.Length);
        var x = Scale(_panel.X, area.X, area.Right);
        var y = Scale(_panel.Y, area.Bottom, area.Y);

        var measurer = _text.ForPanel();
        if (PlaceTexts(measurer, x, y, style.Theme, diagnostics, cancellationToken) is not { } texts)
        {
            return null;
        }

        var levels = _text.ForPanel();
        if (PlaceLevels(levels, area, x, y, style.Theme, texts.Values.SelectMany(layer => layer), diagnostics, cancellationToken)
            is not { } contours)
        {
            return null;
        }

        var numbers = _text.ForPanel();
        if (PlaceCellLabels(numbers, x, y, style, diagnostics, cancellationToken) is not { } cells)
        {
            return null;
        }

        // The picture uses local coordinates. An offset can make distinct positions round together on the page.
        var placed = new RectD(bounds.X + area.X, bounds.Y + area.Y, area.Width, area.Height);
        var pageX = bounds.X == 0 ? x : Scale(_panel.X, placed.X, placed.Right);
        var pageY = bounds.Y == 0 ? y : Scale(_panel.Y, placed.Bottom, placed.Y);
        CheckPositions(_panel, pageX, pageY, diagnostics, cancellationToken);

        // A legend that the caller draws needs series that look different too.
        CheckStyles(series, _ => _panel.Key, diagnostics);
        var labels = PlaceLabels(margins, area, x, y);
        CheckOverlaps(texts, labels, diagnostics, cancellationToken);
        var builder = PanelPainter.Paint(
            _panel, _page, area, x, y, AxisMarks.Create(_panel.X, x, margins.X.Ticks), AxisMarks.Create(_panel.Y, y, margins.Y.Ticks),
            TickLength, style, page, layer => contours[layer].Path, DrawTexts, cancellationToken);
        foreach (var label in labels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _text.Draw(builder, label, PanelPainter.Ink(style.Theme));
        }

        _legend.DrawSamples(builder, style, PlaceLegend(area));

        var barLabels = PlaceColorBar(margins) is { } bar ? _bar!.Draw(builder, bar, style) : [];

        // The painter has named each layer. The panel also has the axes, the labels, its own legend and its color bar.
        var picture = new PictureBuilder(_page);
        picture.DrawPart(builder.Build(), _panel.Key);
        return new(
            picture.Build(), new(_panel.Key, bounds, placed, pageX, pageY),
            [.. labels, .. barLabels, .. texts.Values.SelectMany(layer => layer), .. contours.Values.SelectMany(layer => layer.Labels),
                .. cells.Values.SelectMany(layer => layer).Select(cell => cell.Label)],
            diagnostics.DrainToImmutable());

        void DrawTexts(PictureBuilder marks, string layer, Rgba32 color)
        {
            if (cells.TryGetValue(layer, out var values))
            {
                foreach (var (label, ink, backing) in values)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (backing is { } fill)
                    {
                        var box = label.Box;
                        marks.FillRectangle(new(box.X - CellPadding, box.Y, box.Width + (2 * CellPadding), box.Height), fill);
                    }

                    numbers.Draw(marks, label, ink);
                }

                return;
            }

            var (content, source) = contours.TryGetValue(layer, out var lines) ? (lines.Labels, levels) : (texts[layer], measurer);
            foreach (var label in content)
            {
                if (label.Connector is { } connector)
                {
                    DrawTextConnector(marks, connector, color);
                }

                source.Draw(marks, label, color);
            }
        }
    }

    private static PlotScale? Scale(PreparedScale scale, double start, double end)
    {
        if (scale.Reversed)
        {
            (start, end) = (end, start);
        }

        return scale.Domain is { } domain ? new(domain, start, end, scale.Kind) : null;
    }

    // Two series look alike without color when they have the same kinds of marks with the same pattern, dashes and marker. Widths and
    // sizes do not count, because a small difference is hard to see. Report the first such pair.
    private static void CheckStyles(
        ImmutableArray<LegendEntry> legend, Func<PreparedLayer, string> panel, ImmutableArray<PlotDiagnostic>.Builder problems)
    {
        var seen = new Dictionary<(bool Fills, FillPattern Pattern, LineDashes? Dashes, MarkerShape? Marker), PreparedLayer>();
        foreach (var entry in legend)
        {
            var layer = entry.Layer;
            // A band uses a solid fill in every series. Another mark in the legend can supply a noncolor cue.
            var onlyBands = entry is { Fills: true, Patterned: null, Lined: null, Pointed: null };
            var look = (
                entry.Fills,
                entry.Patterned is { } patterned ? PanelPainter.Pattern(patterned) : FillPattern.Plain,
                entry.Lined is { } lined ? PanelPainter.Dashes(lined) : (LineDashes?)null,
                entry.Pointed is { } pointed ? PanelPainter.Shape(pointed) : (MarkerShape?)null);
            if (!seen.TryAdd(look, layer) && seen[look].Series != layer.Series)
            {
                problems.Add(new(
                    PlotDiagnosticCode.IndistinctSeries,
                    $"The series '{MessageText.Describe(layer.Title!)}' looks like '{MessageText.Describe(seen[look].Title!)}' without color. "
                        + (onlyBands || seen[look].Kind == MarkKind.Band
                            ? "Pair a solid band with a line or points to distinguish it."
                            : "Choose another marker, dashes or fill pattern for one of them."),
                    panel(layer),
                    layer.Key,
                    "legend"));
                return;
            }
        }
    }

    // Compare exact values only when two positions coincide. Keep at most one warning for each axis.
    private static void CheckPositions(
        PreparedPanel panel, PlotScale? x, PlotScale? y, ImmutableArray<PlotDiagnostic>.Builder problems, CancellationToken cancellationToken)
    {
        Check("x", x);
        Check("y", y);

        void Check(string name, PlotScale? scale)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (scale is null)
            {
                return;
            }

            // A range, band, stacked bar or rectangle can put two coordinates per row on the same axis.
            var length = panel.Layers.Sum(layer => FindGrid(layer) is { } grid
                ? grid.Sum(column => column.Length)
                : layer.Runs.Sum(run => run.Length) * (layer.Kind is MarkKind.Rectangles or MarkKind.Band || layer.IsRange || layer.IsStacked ? 2 : 1));
            // Even a single bar has two y values. Its zero baseline is implicit in the mark.
            var baseline = name == "y" && panel.Layers.Any(layer => layer.Kind is MarkKind.Bars or MarkKind.Ecdf && !layer.Runs.IsEmpty)
                ? scale.ZeroPosition
                : null;
            if (length < 2 && baseline is null)
            {
                return;
            }

            // Sort a pooled buffer instead of retaining a hash entry per position. Adjacent ties suffice.
            var buffer = ArrayPool<Projection>.Shared.Rent(length);
            try
            {
                var count = 0;
                foreach (var layer in panel.Layers)
                {
                    var grid = FindGrid(layer);
                    var channels = grid ?? layer.Channels;
                    for (var i = 0; i < channels.Length; i++)
                    {
                        var column = channels[i];
                        var horizontal = layer.Kind == MarkKind.Rectangles ? i < 2 : column.Name == "x";
                        if (horizontal != (name == "x"))
                        {
                            continue;
                        }

                        foreach (var run in grid is null ? layer.Runs : [new(0, column.Length)])
                        {
                            for (var row = run.Start; row < run.Start + run.Length; row++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (scale.Place(column, row, out var position) == 0)
                                {
                                    if (layer.Kind is MarkKind.Bars or MarkKind.Ecdf && position == baseline && !column.ReadExact(row).IsZero)
                                    {
                                        var message = layer.Kind == MarkKind.Bars
                                            ? "A nonzero bar rounds to its baseline."
                                            : "A positive cumulative probability rounds to zero.";
                                        problems.Add(new(PlotDiagnosticCode.PrecisionLoss, message,
                                            panel.Key, layer.Key, name, layer.FindSourceRow(row)));
                                        return;
                                    }

                                    buffer[count++] = new(position, column, row, layer);
                                }
                            }
                        }
                    }
                }

                var points = buffer.AsSpan(0, count);
                if (!IsOrdered(points, cancellationToken))
                {
                    Sort(points, cancellationToken);
                }

                for (var i = 1; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var previous = points[i - 1];
                    var current = points[i];
                    if (previous.Position == current.Position
                        && previous.Column.ReadExact(previous.Row) != current.Column.ReadExact(current.Row))
                    {
                        // An area repeats one reference level along its whole curve. Identify the observation that
                        // rounds to it. Two distinct baselines can also coincide, with no observation involved.
                        var location = current.IsAreaBaseline ? previous : current;
                        problems.Add(new(PlotDiagnosticCode.PrecisionLoss, "Distinct values share a position on the page.",
                            panel.Key, location.Layer.Key, name, location.IsAreaBaseline || FindGrid(location.Layer) is not null ? null : location.Layer.FindSourceRow(location.Row)));
                        return;
                    }
                }
            }
            finally
            {
                ArrayPool<Projection>.Shared.Return(buffer, clearArray: true);
            }

            if (panel.Layers.FirstOrDefault(layer => layer.Source is ContourSource contours
                && ContourLines.HaveLevelsSharingAPosition(contours.Grid, contours.Levels, name == "x", scale, cancellationToken)) is { } close)
            {
                problems.Add(new(PlotDiagnosticCode.PrecisionLoss, "Lines of different levels share a position on the page.",
                    panel.Key, close.Key, name));
                return;
            }

            if (name == "y" && panel.Layers.FirstOrDefault(layer => HasFlatShape(layer, scale)) is { } flat)
            {
                problems.Add(new(PlotDiagnosticCode.PrecisionLoss, "The shape of a violin has no height on the page.",
                    panel.Key, flat.Key, name));
            }
        }
    }

    /// <summary>Gets the positions of a grid along x and y, which are not rows of the layer, or null for any other layer.</summary>
    /// <remarks>The points of a contour are calculated, so two of them can differ by only a rounding error. Its grid has the given ones.</remarks>
    private static ImmutableArray<PreparedColumn>? FindGrid(PreparedLayer layer) => layer.Source switch
    {
        ContourSource contours => contours.Positions,
        HeatMapSource => layer.Channels,
        _ => null,
    };

    /// <summary>Says whether the visible part of a violin has different values at its two ends but only one position.</summary>
    /// <remarks>The rows of a violin are its quartiles, which can be equal while the shape is not flat.</remarks>
    private static bool HasFlatShape(PreparedLayer layer, PlotScale scale)
    {
        return layer.Source is ViolinSource violins && violins.Outlines.Any(outline =>
        {
            if (outline is null)
            {
                return false;
            }

            var points = outline.Curve.Points.Span;
            var (first, last) = (ExactNumber.FromDouble(points[0]), ExactNumber.FromDouble(points[^1]));
            first = first.CompareTo(scale.Domain.Start) < 0 ? scale.Domain.Start : first;
            last = last.CompareTo(scale.Domain.End) > 0 ? scale.Domain.End : last;
            return first.CompareTo(last) < 0 && scale.ToPosition(first) == scale.ToPosition(last);
        });
    }

    // An unordered axis can spend most of its time here. Use the same sort and tie order for diagnostics.
    private static readonly Comparison<Projection> _byPosition = ByPosition(CancellationToken.None);

    private static Comparison<Projection> ByPosition(CancellationToken cancellationToken) => (a, b) =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        return a.Position.CompareTo(b.Position);
    };

    private static void Sort(Span<Projection> points, CancellationToken cancellationToken)
    {
        try
        {
            points.Sort(cancellationToken.CanBeCanceled ? ByPosition(cancellationToken) : _byPosition);
        }
        catch (InvalidOperationException error) when (error.InnerException is OperationCanceledException canceled)
        {
            // Span.Sort wraps exceptions from its comparison.
            ExceptionDispatchInfo.Throw(canceled);
        }
    }

    // Sorted observations already put equal positions together, even on a reversed axis.
    private static bool IsOrdered(ReadOnlySpan<Projection> points, CancellationToken cancellationToken)
    {
        var descending = points.Length > 1 && points[0].Position > points[^1].Position;
        for (var i = 1; i < points.Length; i++)
        {
            var previous = points[i - 1].Position;
            var current = points[i].Position;
            if (descending ? current > previous : current < previous)
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        return true;
    }

    private readonly record struct Projection(double Position, PreparedColumn Column, int Row, PreparedLayer Layer)
    {
        public bool IsAreaBaseline => Layer.Source is AreaSource && ReferenceEquals(Column, Layer.Channels[2]);
    }

    private ImmutableArray<PlacedLabel> PlaceLabels(Margins margins, RectD area, PlotScale? x, PlotScale? y)
    {
        var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
        AddLines(LabelRole.FigureTitle, _titleLines, TitleRow, Padding);
        AddLines(
            LabelRole.XTitle, _xTitleLines, XTitleRow,
            _size.Height - Padding - _legendStrip - _xTitleLines.Height(_lineHeight) - margins.XTitleRise);
        for (var i = 0; i < _yTitleLines.Lines.Length; i++)
        {
            // It reads upward, so its baseline starts at the bottom of the box and its ascent is on the left. The next line is to the right.
            var line = _yTitleLines.Lines[i];
            AddTurned(
                LabelRole.YTitle, line, Padding + margins.YTitleShift + (i * _lineHeight), Center(line, area.Y + (area.Height / 2), YTitleColumn));
        }

        for (var i = 0; i < margins.X.Ticks.Length; i++)
        {
            var tick = margins.X.Ticks[i];
            var center = x!.PositionAt(tick.Fraction);
            var top = area.Bottom + margins.XLabelOffset;
            if (margins.X.ReadsUpward)
            {
                AddTurned(LabelRole.XTick, tick.Label, center - (_lineHeight / 2), top);
                continue;
            }

            var lines = margins.X.Lines.IsEmpty ? [tick.Label] : margins.X.Lines[i];
            for (var line = 0; line < lines.Length; line++)
            {
                AddLevel(LabelRole.XTick, lines[line], center - (_text.Measure(lines[line]) / 2), top + (line * _lineHeight));
            }
        }

        foreach (var tick in margins.Y.Ticks)
        {
            var center = y!.PositionAt(tick.Fraction);
            AddLevel(
                LabelRole.YTick, tick.Label, area.X - TickLength - Gap - _text.Measure(tick.Label), center - (_lineHeight / 2));
        }

        labels.AddRange(_legend.PlaceLabels(PlaceLegend(area)));
        return labels.DrainToImmutable();

        void AddLevel(LabelRole role, string text, double left, double top)
        {
            labels.Add(new(role, text, new(left, top + _text.Ascent), new(left, top, _text.Measure(text), _lineHeight)));
        }

        void AddTurned(LabelRole role, string text, double left, double top)
        {
            var length = _text.Measure(text);
            labels.Add(new(role, text, new(left + _text.Ascent, top + length), new(left, top, _lineHeight, length)) { IsTurned = true });
        }

        void AddLines(LabelRole role, TitleLines title, (double Start, double Length) strip, double top)
        {
            for (var i = 0; i < title.Lines.Length; i++)
            {
                AddLevel(role, title.Lines[i], Center(title.Lines[i], area.X + (area.Width / 2), strip), top + (i * _lineHeight));
            }
        }
    }

    /// <summary>Finds the corner where the legend starts: under everything else, or beside the top of the plot area.</summary>
    private PointD PlaceLegend(RectD area) => _legendSide == 0
        ? new(Padding, _size.Height - Padding - _legendStrip + Gap)
        : new(_page.Width - Padding - _legend.Width, Math.Min(area.Y, _size.Height - Padding - _legend.Height + Gap));

    /// <summary>Centers a line of a title on the plot area, but keeps it inside its strip.</summary>
    private double Center(string text, double center, (double Start, double Length) strip)
    {
        var length = _text.Measure(text);
        return Math.Max(strip.Start, Math.Min(center - (length / 2), strip.Start + strip.Length - length));
    }

    /// <summary>One axis with its ticks.</summary>
    /// <param name="Ticks">The ticks, or none when the axis has no limits.</param>
    /// <param name="Start">The left end of a horizontal axis, or the top of a vertical one.</param>
    /// <param name="Length">The length of the axis on the page. It is negative when the margins are too large.</param>
    /// <param name="Room">The length that the labels need.</param>
    private sealed record AxisFit(ImmutableArray<Tick> Ticks, double Start, double Length, double Room)
    {
        // Written so that NaN, which huge text can give, does not fit.
        public bool Fits => Length + Slack >= Room;

        /// <summary>Gets whether equal units make the axis shorter than the space allows.</summary>
        public bool IsShortened { get; init; }

        /// <summary>Gets the lines of each label, or nothing when each label has one line.</summary>
        public ImmutableArray<ImmutableArray<string>> Lines { get; init; } = [];

        /// <summary>Gets whether the labels are turned by 90 degrees.</summary>
        public bool ReadsUpward { get; init; }
    }

    private sealed record Margins(double XLabelOffset, AxisFit X, AxisFit Y)
    {
        public bool Fits => X.Fits && Y.Fits;

        /// <summary>Gets how the names of the horizontal axis are drawn, if it has any.</summary>
        public NameShape Names { get; init; }

        /// <summary>Gets how far the title of the horizontal axis moves up from its place at the bottom.</summary>
        public double XTitleRise { get; init; }

        /// <summary>Gets how far the title of the vertical axis moves right from its place at the left edge.</summary>
        public double YTitleShift { get; init; }
    }
}
