// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Chooses the ticks and the margins of a prepared figure, then draws it. It never sees the figure itself.</summary>
/// <remarks>
/// Working inward from an edge of the page, there is a title, then the tick labels, then the plot area. The titles and the
/// tick labels each have a strip of their own, so they cannot overlap. Only neighboring tick labels can.
/// </remarks>
internal sealed class FigureLayout
{
    // Distances in units of the page.
    private const double Padding = 8;
    private const double TickLength = 5;
    private const double Gap = 4;

    private const int MaxAttempts = 3;
    private const int MaxIntervals = 10;
    private const int MinIntervals = 4;

    // The room for each interval at first, as a multiple of the height of a line.
    private const double LinesPerInterval = 4;

    private readonly string? _title;
    private readonly PreparedPanel _panel;
    private readonly SizeD _size;
    private readonly TextMeasurer _text;
    private readonly double _lineHeight;

    // The strips for the three titles, each with the gap after it. A strip without a title has no height.
    private readonly double _titleStrip;
    private readonly double _xTitleStrip;
    private readonly double _yTitleStrip;

    private FigureLayout(string? title, PreparedPanel panel, SizeD size, TextMeasurer text)
    {
        _title = title;
        _panel = panel;
        _size = size;
        _text = text;
        _lineHeight = text.Ascent + text.Descent;
        _titleStrip = Strip(title);
        _xTitleStrip = Strip(panel.X.Title);
        _yTitleStrip = Strip(panel.Y.Title);

        double Strip(string? content)
        {
            return string.IsNullOrWhiteSpace(content) ? 0 : _lineHeight + Gap;
        }
    }

    /// <summary>Returns the layout, or null when the page is too small.</summary>
    /// <param name="figure">The prepared figure.</param>
    /// <param name="size">The size of the page.</param>
    /// <param name="text">Measures the labels.</param>
    /// <param name="diagnostics">Why there is no layout, or the problems that did not stop it.</param>
    public static PlotLayout? Create(
        PreparedFigure figure, SizeD size, TextMeasurer text, out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        // A figure with several panels will first divide the page between them.
        var layout = new FigureLayout(figure.Title, figure.Panels.Single(), size, text);
        var margins = layout.ChooseMargins();
        diagnostics = layout.FindFaults(margins);
        if (!diagnostics.IsEmpty)
        {
            return null;
        }

        var result = layout.Draw(margins);
        diagnostics = result.Diagnostics;
        return result;
    }

    /// <summary>Settles the vertical axis first. Its labels are all one line high, so the horizontal axis cannot change it.</summary>
    private Margins ChooseMargins()
    {
        // The label of a tick at the end of the vertical axis reaches half a line past the plot area.
        var overhang = _panel.Y.Domain is null ? 0 : _lineHeight / 2;
        var top = Padding + _titleStrip + overhang;
        var xLabelOffset = Math.Max(TickLength + Gap, overhang);
        var bottom = Padding + _xTitleStrip + (_panel.X.Domain is null ? overhang : xLabelOffset + _lineHeight);
        var height = _size.Height - top - bottom;
        var y = Fit(_panel.Y, height, ticks => new(ticks, 0, height, RoomY(ticks)), RoomY);

        var yLabels = y.Ticks.IsEmpty ? 0 : y.Ticks.Max(tick => _text.Measure(tick.Label)) + Gap + TickLength;
        var left = Padding + _yTitleStrip + yLabels;
        var x = Fit(_panel.X, _size.Width - Padding - left, ticks => FitX(ticks, left), ticks => WidthFor(ticks, left));
        return new(top, xLabelOffset, x, y);
    }

    /// <summary>Finds the widest plot area that leaves room beside it for the ends of the labels below it.</summary>
    private AxisFit FitX(ImmutableArray<Tick> ticks, double left)
    {
        if (ticks.IsEmpty)
        {
            return new(ticks, left, _size.Width - Padding - left, RoomX(ticks));
        }

        // Keep every label off the edge of the page. A label at a share f of the plot area ends at left + f × width + half of
        // its own length.
        left = StartX(ticks, left);
        var room = _size.Width - Padding - left;
        var width = room;
        foreach (var tick in ticks.Where(tick => tick.Fraction > 0))
        {
            width = Math.Min(width, (room - (_text.Measure(tick.Label) / 2)) / tick.Fraction);
        }

        return new(ticks, left, width, RoomX(ticks));
    }

    /// <summary>Finds how wide the page must be for some ticks, apart from the margin on the right. It is how FitX turns out.</summary>
    private double WidthFor(ImmutableArray<Tick> ticks, double left)
    {
        var room = RoomX(ticks);
        return StartX(ticks, left)
            + Math.Max(room, ticks.Max(tick => (room * tick.Fraction) + (_text.Measure(tick.Label) / 2)));
    }

    /// <summary>Keeps the first label out of the strip of the vertical title, wherever its tick is.</summary>
    private double StartX(ImmutableArray<Tick> ticks, double left)
    {
        return Math.Max(left, Padding + _yTitleStrip + (_text.Measure(ticks[0].Label) / 2));
    }

    private double RoomX(ImmutableArray<Tick> ticks)
    {
        // Half a line between labels stops two numbers from looking like one.
        return Room(ticks, tick => _text.Measure(tick.Label), _lineHeight / 2);
    }

    private double RoomY(ImmutableArray<Tick> ticks)
    {
        return Room(ticks, _ => _lineHeight, 0);
    }

    /// <summary>Lays an axis out at most three times. The second has fewer ticks, and the third needs the least room.</summary>
    /// <param name="scale">The scale. One with no limits has no ticks.</param>
    /// <param name="length">About how long the axis will be.</param>
    /// <param name="arrange">Finds the length of the axis and the length that some ticks need.</param>
    /// <param name="measure">Finds how much of the page some ticks need, without a layout.</param>
    private AxisFit Fit(
        PreparedScale scale,
        double length,
        Func<ImmutableArray<Tick>, AxisFit> arrange,
        Func<ImmutableArray<Tick>, double> measure)
    {
        if (scale.Domain is not { } domain)
        {
            return arrange([]);
        }

        // The length can be negative, and huge text can make this NaN. Both give the fewest intervals.
        var wanted = length / (LinesPerInterval * _lineHeight);
        var intervals = wanted >= MinIntervals ? (int)Math.Min(wanted, MaxIntervals) : MinIntervals;
        var fit = arrange(Turn(Ticks.Choose(domain, intervals), scale));
        for (var attempt = 2; attempt < MaxAttempts && !fit.Fits; attempt++)
        {
            intervals /= 2;
            fit = arrange(Turn(Ticks.Choose(domain, intervals), scale));
        }

        // The fewest ticks do not always need the least room, because the labels of a step of 2.5 are longer than those of 2.
        return fit.Fits ? fit : arrange(Ticks.ListSparse(domain).Select(ticks => Turn(ticks, scale)).MinBy(measure));
    }

    /// <summary>
    /// Puts the ticks in the order of the page, from the left or from the bottom. The rest of the layout then needs no other step for
    /// a reversed axis.
    /// </summary>
    private static ImmutableArray<Tick> Turn(ImmutableArray<Tick> ticks, PreparedScale scale)
    {
        if (!scale.IsReversed || scale.Domain is not { } domain)
        {
            return ticks;
        }

        // Measure from the other end again. Taking the rounded fraction from one would round twice.
        var (width, zero) = (domain.End - domain.Start, ExactNumber.FromInteger(0));
        return [.. ticks.Reverse().Select(tick => tick with { Fraction = (domain.End - tick.Value).ToShare(zero, width) })];
    }

    /// <summary>Finds the shortest axis on which the labels do not touch. It is at least 1 unit long.</summary>
    private static double Room(ImmutableArray<Tick> ticks, Func<Tick, double> measure, double gap)
    {
        var room = 1.0;
        for (var i = 1; i < ticks.Length; i++)
        {
            var needed = ((measure(ticks[i - 1]) + measure(ticks[i])) / 2) + gap;
            room = Math.Max(room, needed / (ticks[i].Fraction - ticks[i - 1].Fraction));
        }

        return room;
    }

    private ImmutableArray<PlotDiagnostic> FindFaults(Margins margins)
    {
        // Check everything, so that one fault does not hide another.
        var faults = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        CheckTitle("title of the figure", _title, null, "width", TitleRow.Length);
        CheckTitle($"title of the x axis of panel '{_panel.Key}'", _panel.X.Title, "x", "width", XTitleRow.Length);
        CheckTitle($"title of the y axis of panel '{_panel.Key}'", _panel.Y.Title, "y", "height", YTitleColumn.Length);
        CheckAxis("x", "width", margins.X);
        CheckAxis("y", "height", margins.Y);
        return faults.DrainToImmutable();

        void CheckTitle(string name, string? title, string? channel, string direction, double room)
        {
            // Written so that NaN, which huge text can give, does not fit.
            if (!string.IsNullOrWhiteSpace(title) && !(_text.Measure(title) <= room))
            {
                Report(
                    channel, $"The {name}, '{Preparation.Shorten(title)}',", _text.Measure(title), direction, room);
            }
        }

        void CheckAxis(string channel, string direction, AxisFit axis)
        {
            if (!axis.Fits)
            {
                var reason = axis.Ticks.IsEmpty ? "" : $" to show {axis.Ticks.Length} tick labels";
                Report(channel, $"The {channel} axis of panel '{_panel.Key}'", axis.Room, $"{direction}{reason}", axis.Length);
            }
        }

        void Report(string? channel, string subject, double need, string what, double room)
        {
            // Round away from each other, so that the message never shows room for what does not fit.
            faults.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{subject} needs {Math.Ceiling(need):G6} {(need > 1 ? "units" : "unit")} of {what}, but the page of {_size.Width:G6} by {_size.Height:G6} leaves {Math.Max(Math.Floor(room), 0):G6}. Use a larger page or smaller text."),
                channel is null ? null : _panel.Key,
                null,
                channel));
        }
    }

    // The three strips for titles. None of them overlaps another.
    private (double Start, double Length) TitleRow => (Padding, _size.Width - (2 * Padding));

    private (double Start, double Length) XTitleRow =>
        (Padding + _yTitleStrip, _size.Width - (2 * Padding) - _yTitleStrip);

    private (double Start, double Length) YTitleColumn =>
        (Padding + _titleStrip, _size.Height - (2 * Padding) - _titleStrip);

    private PlotLayout Draw(Margins margins)
    {
        var area = new RectD(margins.X.Start, margins.Top, margins.X.Length, margins.Y.Length);
        var x = MakeScale(_panel.X, area.X, area.Right, area.Width);
        var y = MakeScale(_panel.Y, area.Bottom, area.Y, -area.Height);
        var losses = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var picture = PanelPainter.Paint(_panel, _size, area, x, y, margins.X.Ticks, margins.Y.Ticks, TickLength, losses);
        return new(picture, [new(_panel.Key, area, x, y)], PlaceLabels(margins, area), losses.DrainToImmutable());

        static PlotScale? MakeScale(PreparedScale scale, double start, double end, double length)
        {
            return scale.Domain is not { } domain ? null
                : scale.IsReversed ? new(domain, end, -length)
                : new(domain, start, length);
        }
    }

    private ImmutableArray<PlacedLabel> PlaceLabels(Margins margins, RectD area)
    {
        var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
        if (_titleStrip > 0)
        {
            AddLevel(LabelRole.FigureTitle, _title!, Center(_title!, area.X + (area.Width / 2), TitleRow), Padding);
        }

        if (_xTitleStrip > 0)
        {
            var title = _panel.X.Title!;
            AddLevel(LabelRole.XTitle, title, Center(title, area.X + (area.Width / 2), XTitleRow), _size.Height - Padding - _lineHeight);
        }

        if (_yTitleStrip > 0)
        {
            // It reads upward, so its baseline starts at the bottom of the box and its ascent is on the left.
            var title = _panel.Y.Title!;
            var length = _text.Measure(title);
            var start = Center(title, area.Y + (area.Height / 2), YTitleColumn);
            labels.Add(new(
                LabelRole.YTitle,
                title,
                new(Padding + _text.Ascent, start + length),
                new(Padding, start, _lineHeight, length)));
        }

        foreach (var tick in margins.X.Ticks)
        {
            var center = area.X + (tick.Fraction * area.Width);
            AddLevel(LabelRole.XTick, tick.Label, center - (_text.Measure(tick.Label) / 2), area.Bottom + margins.XLabelOffset);
        }

        foreach (var tick in margins.Y.Ticks)
        {
            var center = area.Bottom - (tick.Fraction * area.Height);
            AddLevel(
                LabelRole.YTick, tick.Label, area.X - TickLength - Gap - _text.Measure(tick.Label), center - (_lineHeight / 2));
        }

        return labels.DrainToImmutable();

        void AddLevel(LabelRole role, string text, double left, double top)
        {
            labels.Add(new(role, text, new(left, top + _text.Ascent), new(left, top, _text.Measure(text), _lineHeight)));
        }

        // Centers a title on the plot area, but keeps it inside its strip.
        double Center(string text, double center, (double Start, double Length) strip)
        {
            var length = _text.Measure(text);
            return Math.Max(strip.Start, Math.Min(center - (length / 2), strip.Start + strip.Length - length));
        }
    }

    /// <summary>One axis with its ticks.</summary>
    /// <param name="Ticks">The ticks from the left or from the bottom, or none when the axis has no limits.</param>
    /// <param name="Start">The left end of a horizontal axis. A vertical axis does not use it.</param>
    /// <param name="Length">The length of the axis on the page. It is negative when the margins are too large.</param>
    /// <param name="Room">The length that the labels need.</param>
    private sealed record AxisFit(ImmutableArray<Tick> Ticks, double Start, double Length, double Room)
    {
        // Written so that NaN, which huge text can give, does not fit.
        public bool Fits => Length >= Room;
    }

    private sealed record Margins(double Top, double XLabelOffset, AxisFit X, AxisFit Y);
}
