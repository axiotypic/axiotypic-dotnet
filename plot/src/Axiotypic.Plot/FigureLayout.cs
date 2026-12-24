// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Chooses the ticks and the margins of a prepared figure, then draws it. It never sees the figure itself.</summary>
/// <remarks>
/// <para>
/// Working inward from an edge of the page, there is a title, then the tick labels, then the plot area. A title has a strip of
/// its own. The labels of the vertical axis end above those of the horizontal axis. Only neighboring labels can then overlap.
/// </para>
/// <para>
/// <b>The rule.</b> A page is refused only when no step for one axis and no step for the other fit together, among those that
/// give at least two ticks. A label counts for the room that it really takes: one that is well inside the plot area needs none
/// beside it. A larger page can therefore never be refused when a smaller one is not.
/// </para>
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

    // Lengths that differ by less than this are equal. It is far more than rounding can add on a page that anyone can see, and far
    // less than anyone can see.
    private const double Slack = 1e-6;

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

    /// <summary>Returns the layout, or null when <paramref name="faults"/> has an item.</summary>
    public static PlotLayout? Create(
        PreparedFigure figure, SizeD size, TextMeasurer text, out ImmutableArray<PlotDiagnostic> faults)
    {
        // A figure with several panels will first divide the page between them.
        var layout = new FigureLayout(figure.Title, figure.Panels.Single(), size, text);
        var margins = layout.ChooseMargins();
        faults = layout.FindFaults(margins);
        return faults.IsEmpty ? layout.Draw(margins) : null;
    }

    private Margins ChooseMargins()
    {
        // The labels of the vertical axis are all one line high, so its ticks can be settled first.
        var hasX = _panel.X.Domain is not null;
        var top = Padding + _titleStrip;
        var bottom = _size.Height - Padding - _xTitleStrip - (hasX ? _lineHeight : 0);
        var below = hasX ? TickLength + Gap : 0;
        var y = Fit(
            _panel.Y,
            bottom - below - top,
            FitY,
            domain => ListLast(_panel.Y, domain).MinBy(ticks => PageFor(HalvesY(ticks), RoomY(ticks), top, top, below)));

        var right = _size.Width - Padding;
        var first = Padding + _yTitleStrip;
        var x = Fit(
            _panel.X,
            right - StartX(y),
            ticks => FitX(ticks, StartX(y)),
            domain =>
            {
                var ticks = ChooseLeastX(domain, StartX(y));
                if (!(NeedX(ticks, StartX(y)) <= right + Slack))
                {
                    // Shorter labels on the vertical axis leave more room beside them.
                    y = FindNarrowest(y);
                    ticks = ChooseLeastX(domain, StartX(y));
                }

                return ticks;
            });

        // A low label of the vertical axis can reach past the plot area. The horizontal labels go below it.
        var reach = y.Ticks.IsEmpty ? 0 : (_lineHeight / 2) - (y.Ticks[0].Fraction * y.Length);
        return new(Math.Max(TickLength + Gap, reach), x, y);

        AxisFit FitY(ImmutableArray<Tick> ticks)
        {
            if (ticks.Length == 1 && !(_lineHeight <= bottom - top + Slack))
            {
                return new(ticks, top, bottom - top, _lineHeight);
            }

            var (start, length) = Stretch(HalvesY(ticks), top, top, bottom, below);
            return new(ticks, start, length, RoomY(ticks));
        }

        AxisFit FitX(ImmutableArray<Tick> ticks, double left)
        {
            // Two labels need some length of axis between them. One needs only its own room, which no length of axis changes.
            if (ticks.Length == 1 && !(LongestLabel(ticks) <= right - first + Slack))
            {
                return new(ticks, first, right - first, LongestLabel(ticks));
            }

            var (start, length) = Stretch(HalvesX(ticks), first, left, right, 0);
            return new(ticks, start, length, RoomX(ticks));
        }

        double StartX(AxisFit axis)
        {
            return first + (axis.Ticks.IsEmpty ? 0 : LongestLabel(axis.Ticks) + Gap + TickLength);
        }

        double NeedX(ImmutableArray<Tick> ticks, double left)
        {
            return PageFor(HalvesX(ticks), RoomX(ticks), first, left, 0);
        }

        ImmutableArray<Tick> ChooseLeastX(PreparedDomain domain, double left)
        {
            // The fewest ticks do not always need the least room, because the labels of a step of 2.5 are longer than those of 2.
            return ListLast(_panel.X, domain).MinBy(ticks => NeedX(ticks, left));
        }

        // Of the ticks that fit, this keeps the present ones if no others have shorter labels, and then prefers more ticks.
        AxisFit FindNarrowest(AxisFit axis)
        {
            return _panel.Y.Domain is not { } domain
                ? axis
                : ListLast(_panel.Y, domain).Reverse().Select(FitY).Where(other => other.Fits || !axis.Fits)
                    .Prepend(axis).MinBy(other => LongestLabel(other.Ticks))!;
        }
    }

    /// <summary>Lists the sets of ticks to choose from when no other set fits. A category axis has only one.</summary>
    private static ImmutableArray<ImmutableArray<Tick>> ListLast(PreparedScale scale, PreparedDomain domain)
    {
        return scale.Categories is { } categories ? [FindBands(categories)] : [.. Ticks.ListSparse(domain)];
    }

    // Without its label, no reader could tell which category a band is. So show all of them, or report that they do not fit.
    private static ImmutableArray<Tick> FindBands(PreparedCategories categories)
    {
        var count = categories.Texts.Length;
        return ImmutableArray.CreateRange(categories.Texts.Select(
            (text, i) => new Tick(ExactNumber.FromInteger(i), ((2.0 * i) + 1) / (2.0 * count), text)));
    }

    /// <summary>Finds the length of the longest label.</summary>
    private double LongestLabel(ImmutableArray<Tick> ticks)
    {
        return ticks.Max(tick => _text.Measure(tick.Label));
    }

    /// <summary>Lists how far along the axis each label is, from the left, with half of its length.</summary>
    private (double Share, double Half)[] HalvesX(ImmutableArray<Tick> ticks)
    {
        return [.. ticks.Select(tick => (tick.Fraction, _text.Measure(tick.Label) / 2))];
    }

    /// <summary>Lists how far along the axis each label is, from the top, with half of its height.</summary>
    private (double Share, double Half)[] HalvesY(ImmutableArray<Tick> ticks)
    {
        return [.. ticks.Select(tick => (1 - tick.Fraction, _lineHeight / 2))];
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

    /// <summary>Lays an axis out at most three times. The second has fewer ticks, and the third is the last resort.</summary>
    /// <param name="scale">The scale. It has no ticks if it has no limits.</param>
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

        if (scale.Categories is { } categories)
        {
            var all = arrange(FindBands(categories));
            return all.Fits ? all : arrange(chooseLast(domain));
        }

        // The length can be negative, and huge text can make this NaN. Both give the fewest intervals.
        var wanted = length / (LinesPerInterval * _lineHeight);
        var intervals = wanted >= MinIntervals ? (int)Math.Min(wanted, MaxIntervals) : MinIntervals;
        var fit = arrange(Ticks.Choose(domain, intervals));
        for (var attempt = 2; attempt < MaxAttempts && !fit.Fits; attempt++)
        {
            intervals /= 2;
            fit = arrange(Ticks.Choose(domain, intervals));
        }

        return fit.Fits ? fit : arrange(chooseLast(domain));
    }

    /// <summary>Finds the longest axis that leaves every label its room, and where it starts.</summary>
    /// <remarks>
    /// A label at a share s of an axis that starts at a and has the length n reaches from a + sn − h to a + sn + h. That must lie
    /// between two fixed places, and so must the axis. Each pair of these conditions, one for each side, leaves no a when n is too
    /// long, and the result is the smallest of those lengths. It is negative when there is no room at all.
    /// </remarks>
    /// <param name="labels">The share and the half length of each label.</param>
    /// <param name="first">Where a label can start.</param>
    /// <param name="start">Where the axis can start. It is not before <paramref name="first"/>.</param>
    /// <param name="end">Where a label must end.</param>
    /// <param name="after">How far before that the axis must end.</param>
    internal static (double Start, double Length) Stretch(
        (double Share, double Half)[] labels, double first, double start, double end, double after)
    {
        // Checking every pair would take too long for thousands of categories. Start with the longest axis instead. Take the two
        // conditions that disagree most and the length at which they agree, and repeat. This only gets shorter, and ends after a few
        // rounds, because the disagreement is a convex function of the length.
        var length = end - after - start;
        while (true)
        {
            var (low, high) = ((From: start, Half: 0.0, Share: 0.0), (To: end - after, Half: 0.0, Share: 1.0));
            foreach (var (share, half) in labels)
            {
                low = first + half - (share * length) > low.From + low.Half - (low.Share * length) ? (first, half, share) : low;
                high = end - half - (share * length) < high.To - high.Half - (high.Share * length) ? (end, half, share) : high;
            }

            var excess = low.From + low.Half - (low.Share * length) - (high.To - high.Half - (high.Share * length));
            var room = high.To - low.From - low.Half - high.Half;
            if (excess <= 0)
            {
                break;
            }

            if (high.Share <= low.Share)
            {
                // A shorter axis does not bring these two closer.
                length = excess <= Slack ? length : Math.Min(length, -excess);
                break;
            }

            var next = room / (high.Share - low.Share);
            if (!(next < length))
            {
                // Only rounding is left, or huge text gave NaN.
                length = double.IsNaN(next) ? next : length;
                break;
            }

            length = next;
        }

        return (FindStart(labels, first, start, length), length);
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
                var reason = axis.Ticks.IsEmpty ? "" : $" to show {axis.Ticks.Length} tick {(axis.Ticks.Length == 1 ? "label" : "labels")}";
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
        var area = new RectD(margins.X.Start, margins.Y.Start, margins.X.Length, margins.Y.Length);
        var x = _panel.X.Domain is { } xDomain ? new PlotScale(xDomain, area.X, area.Right) : null;
        var y = _panel.Y.Domain is { } yDomain ? new PlotScale(yDomain, area.Bottom, area.Y) : null;
        var picture = PanelPainter.Paint(_panel, _size, area, x, y, margins.X.Ticks, margins.Y.Ticks, TickLength);
        var place = new PanelLayout(
            _panel.Key,
            area,
            _panel.X.Categories is null ? x : null,
            _panel.Y.Categories is null ? y : null,
            FindCategories(_panel.X, x),
            FindCategories(_panel.Y, y));
        return new(picture, [place], PlaceLabels(margins, area, x, y));

        static CategoryScale? FindCategories(PreparedScale scale, PlotScale? positions)
        {
            return scale.Categories is { } categories && positions is not null ? new(categories, positions) : null;
        }
    }

    private ImmutableArray<PlacedLabel> PlaceLabels(Margins margins, RectD area, PlotScale? x, PlotScale? y)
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
            var center = x!.PositionAt(tick.Fraction);
            AddLevel(LabelRole.XTick, tick.Label, center - (_text.Measure(tick.Label) / 2), area.Bottom + margins.XLabelOffset);
        }

        foreach (var tick in margins.Y.Ticks)
        {
            var center = y!.PositionAt(tick.Fraction);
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
    /// <param name="Ticks">The ticks, or none when the axis has no limits.</param>
    /// <param name="Start">The left end of a horizontal axis, or the top of a vertical one.</param>
    /// <param name="Length">The length of the axis on the page. It is negative when the margins are too large.</param>
    /// <param name="Room">The length that the labels need.</param>
    private sealed record AxisFit(ImmutableArray<Tick> Ticks, double Start, double Length, double Room)
    {
        // Written so that NaN, which huge text can give, does not fit.
        public bool Fits => Length + Slack >= Room;
    }

    private sealed record Margins(double XLabelOffset, AxisFit X, AxisFit Y);
}
