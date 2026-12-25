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
            () => ListSparse(_panel.Y).MinBy(ticks => PageFor(HalvesY(ticks), RoomY(ticks), top, top, below)));

        var right = _size.Width - Padding;
        var first = Padding + _yTitleStrip;
        var x = Fit(
            _panel.X,
            right - StartX(y),
            ticks => FitX(ticks, StartX(y)),
            () =>
            {
                var ticks = ChooseLeastX(StartX(y));
                if (!(NeedX(ticks, StartX(y)) <= right + Slack))
                {
                    // Shorter labels on the vertical axis leave more room beside them.
                    y = FindNarrowest(y);
                    ticks = ChooseLeastX(StartX(y));
                }

                return ticks;
            });

        // A low label of the vertical axis can reach past the plot area. The horizontal labels go below it.
        var reach = y.Ticks.IsEmpty ? 0 : (_lineHeight / 2) - (y.Ticks[0].Fraction * y.Length);
        return new(Math.Max(TickLength + Gap, reach), x, y);

        AxisFit FitY(ImmutableArray<Tick> ticks)
        {
            var (start, length) = Stretch(HalvesY(ticks), top, top, bottom, below);
            return new(ticks, start, length, RoomY(ticks));
        }

        AxisFit FitX(ImmutableArray<Tick> ticks, double left)
        {
            var (start, length) = Stretch(HalvesX(ticks), first, left, right, 0);
            return new(ticks, start, length, RoomX(ticks));
        }

        double StartX(AxisFit axis)
        {
            return first + (axis.Ticks.IsEmpty ? 0 : WidthY(axis.Ticks) + Gap + TickLength);
        }

        double NeedX(ImmutableArray<Tick> ticks, double left)
        {
            return PageFor(HalvesX(ticks), RoomX(ticks), first, left, 0);
        }

        ImmutableArray<Tick> ChooseLeastX(double left)
        {
            // The fewest ticks do not always need the least room, because the labels of a step of 2.5 are longer than those of 2.
            return ListSparse(_panel.X).MinBy(ticks => NeedX(ticks, left));
        }

        // Of the ticks that fit, this keeps the present ones if no others have shorter labels, and then prefers more ticks.
        AxisFit FindNarrowest(AxisFit axis)
        {
            return axis.Ticks.IsEmpty
                ? axis
                : ListSparse(_panel.Y).Reverse().Select(FitY).Where(other => other.Fits || !axis.Fits)
                    .Prepend(axis).MinBy(other => WidthY(other.Ticks))!;
        }
    }

    private double WidthY(ImmutableArray<Tick> ticks)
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
    /// <param name="scale">The scale. One with no limits has no ticks.</param>
    /// <param name="length">About how long the axis will be.</param>
    /// <param name="arrange">Finds the length of the axis and the length that some ticks need.</param>
    /// <param name="chooseLast">Finds the ticks that need the smallest page, without a layout.</param>
    private AxisFit Fit(
        PreparedScale scale,
        double length,
        Func<ImmutableArray<Tick>, AxisFit> arrange,
        Func<ImmutableArray<Tick>> chooseLast)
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

        return fit.Fits ? fit : arrange(chooseLast());
    }

    /// <summary>Lists the ticks of each step that gives a few, with the largest step first, or none for a scale with no limits.</summary>
    private static ImmutableArray<ImmutableArray<Tick>> ListSparse(PreparedScale scale)
    {
        return scale.Domain is { } domain ? [.. Ticks.ListSparse(domain).Select(ticks => Turn(ticks, scale))] : [];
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
    private static (double Start, double Length) Stretch(
        (double Share, double Half)[] labels, double first, double start, double end, double after)
    {
        var length = end - after - start;
        foreach (var (share, half) in labels)
        {
            Limit(end - start - half, share);
            Limit(end - after - first - half, 1 - share);
            foreach (var (otherShare, otherHalf) in labels)
            {
                if (otherShare > share)
                {
                    Limit(end - first - half - otherHalf, otherShare - share);
                }
            }
        }

        return (FindStart(labels, first, start, length), length);

        // The product of the length and the share can be at most this room. A share of zero sets no limit, and needs none. Labels that
        // keep their distance and fit in pairs also fit one at a time.
        void Limit(double room, double share)
        {
            length = share > 0 ? Math.Min(length, room / share) : length;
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
        CheckTitle("title of the figure", _title, false, null, "width", TitleRow.Length);
        CheckTitle($"title of the x axis of panel '{_panel.Key}'", _panel.X.Title, _panel.X.HasColumnTitle, "x", "width", XTitleRow.Length);
        CheckTitle($"title of the y axis of panel '{_panel.Key}'", _panel.Y.Title, _panel.Y.HasColumnTitle, "y", "height", YTitleColumn.Length);
        CheckAxis("x", "width", margins.X);
        CheckAxis("y", "height", margins.Y);
        return faults.DrainToImmutable();

        void CheckTitle(string name, string? title, bool isColumnName, string? channel, string direction, double room)
        {
            // Written so that NaN, which huge text can give, does not fit.
            if (!string.IsNullOrWhiteSpace(title) && !(_text.Measure(title) <= room))
            {
                // The caller may not know where such a title comes from, or that it can go.
                var advice = isColumnName
                    ? $" The title is the name of a column. Replace it with {nameof(Axis)}.{nameof(Axis.WithTitle)}, or hide it with an empty title."
                    : "";
                Report(
                    channel, $"The {name}, '{Preparation.Shorten(title)}',", _text.Measure(title), direction, room, advice);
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

        void Report(string? channel, string subject, double need, string what, double room, string advice = "")
        {
            // Round away from each other, so that the message never shows room for what does not fit.
            faults.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{subject} needs {Math.Ceiling(need):G6} {(need > 1 ? "units" : "unit")} of {what}, but the page of {_size.Width:G6} by {_size.Height:G6} leaves {Math.Max(Math.Floor(room), 0):G6}. Use a larger page or smaller text.{advice}"),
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
        var x = MakeScale(_panel.X, area.X, area.Right);
        var y = MakeScale(_panel.Y, area.Bottom, area.Y);
        var losses = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var picture = PanelPainter.Paint(_panel, _size, area, x, y, margins.X.Ticks, margins.Y.Ticks, TickLength, losses);
        return new(picture, [new(_panel.Key, area, x, y)], PlaceLabels(margins, area, x, y), losses.DrainToImmutable());

        static PlotScale? MakeScale(PreparedScale scale, double start, double end)
        {
            return scale.Domain is not { } domain ? null
                : scale.IsReversed ? new(domain, end, start)
                : new(domain, start, end);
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
            var center = x!.ToPosition(tick.Value);
            AddLevel(LabelRole.XTick, tick.Label, center - (_text.Measure(tick.Label) / 2), area.Bottom + margins.XLabelOffset);
        }

        foreach (var tick in margins.Y.Ticks)
        {
            var center = y!.ToPosition(tick.Value);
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
