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
/// beside it. A larger page can therefore never be refused when a smaller one is not.
/// </para>
/// </remarks>
internal sealed partial class FigureLayout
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

    // What the size belongs to, for messages: the page, or a panel when several share the page.
    private readonly string _place;
    private readonly string? _title;
    private readonly PreparedPanel _panel;
    private readonly SizeD _size;
    private readonly TextMeasurer _text;
    private readonly double _lineHeight;
    private readonly ImmutableArray<LegendEntry> _entries;
    private readonly ImmutableArray<LegendEntry> _legend;
    private readonly double _legendHeight;
    private readonly double _legendStrip;
    private const double SampleWidth = 24;

    // The legend of this panel at the right, and the room kept there. Panels that share a horizontal axis keep the same room.
    private readonly SideLegend? _sideLegend;
    private readonly SideStrip _side;

    private readonly TitleLines _titleLines;
    private readonly TitleLines _xTitleLines;
    private readonly TitleLines _yTitleLines;

    // The strips for the three titles, each with the gap after it. A strip without a title has no height.
    private readonly double _titleStrip;
    private readonly double _xTitleStrip;
    private readonly double _yTitleStrip;

    private FigureLayout(
        string place, string? title, PreparedPanel panel, SizeD size, TextMeasurer text, PanelLegend legend, SideStrip? side = null)
    {
        _place = place;
        _title = title;
        _panel = panel;
        _size = size;
        _text = text;
        _entries = legend.Entries;
        _legend = legend.Trial is null ? legend.Entries : [];
        _lineHeight = text.Ascent + text.Descent;
        _legendHeight = _legend.IsEmpty ? 0 : Math.Max(_lineHeight, _legend.Max(entry => entry.MinimumHeight));
        _legendStrip = _legend.Length * (_legendHeight + Gap);

        // The strip of each title shortens the room for the next.
        _titleLines = TitleLines.Break(title, TitleRow.Length, text);
        _titleStrip = Strip(_titleLines);
        _sideLegend = legend.Trial?.Arrange(legend.Entries, SideColumn.Length, size.Width, text);
        _side = side ?? (_sideLegend is null ? SideStrip.Empty : new([_sideLegend]));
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
        if (figure.LegendPosition == LegendPosition.Bottom)
        {
            return CreateOnce(figure, size, text, null, out faults, cancellationToken);
        }

        // Prefer few lines, but not a legend that fills the page. If every fitting legend is wide, take the narrowest.
        PlotLayout? best = null;
        var narrowest = double.PositiveInfinity;
        var mostLines = figure.Panels.SelectMany(panel => panel.Layers)
            .Where(layer => !string.IsNullOrWhiteSpace(layer.Title)).Select(layer => TitleLines.CountUsefulLines(layer.Title!)).DefaultIfEmpty(1).Max();
        faults = [];
        for (var lines = 1; lines <= mostLines; lines++)
        {
            var trial = new LegendTrial(lines);
            var layout = CreateOnce(figure, size, text.ForPanel(), trial, out var found, cancellationToken);
            if (layout is not null && trial.Share < narrowest)
            {
                (best, narrowest) = (layout, trial.Share);
            }

            if (best is null)
            {
                faults = found;
            }
            else if (narrowest <= MaxLegendShare)
            {
                break;
            }
        }

        faults = best?.Diagnostics ?? faults;
        return best;
    }

    // A wider legend at the right breaks its entries into more lines, if that helps.
    private const double MaxLegendShare = 1.0 / 3;

    /// <summary>One way to break the entries of the legends at the right. It records how much of the width they take.</summary>
    private sealed class LegendTrial(int maxLines)
    {
        /// <summary>Gets the largest share of the width of a page or cell that a legend takes.</summary>
        public double Share { get; private set; }

        public SideLegend? Arrange(ImmutableArray<LegendEntry> entries, double height, double width, TextMeasurer text)
        {
            if (entries.IsEmpty)
            {
                return null;
            }

            var legend = new SideLegend(entries, height, width, maxLines, SampleWidth, text);
            Share = Math.Max(Share, legend.Width / width);
            return legend;
        }
    }

    /// <summary>The legend entries of a panel. They go at the bottom unless there is a trial.</summary>
    private readonly record struct PanelLegend(ImmutableArray<LegendEntry> Entries, LegendTrial? Trial);

    private static PlotLayout? CreateOnce(
        PreparedFigure figure, SizeD size, TextMeasurer text, LegendTrial? trial, out ImmutableArray<PlotDiagnostic> faults,
        CancellationToken cancellationToken)
    {
        if (figure.Shape != GridShape.Single)
        {
            return CreateGrid(figure, size, text, trial, out faults, cancellationToken);
        }

        var panel = CreatePanel("page", figure.Title, figure.Panels[0], new(0, 0, size.Width, size.Height), text, figure.Theme, trial, out faults,
            cancellationToken);
        return panel is null ? null : new(panel.Picture, [panel.Panel], panel.Labels, faults, figure);
    }

    private sealed record DrawnPanel(
        Picture Picture, PanelLayout Panel, ImmutableArray<PlacedLabel> Labels, ImmutableArray<PlotDiagnostic> Diagnostics);

    private static DrawnPanel? CreatePanel(
        string place, string? title, PreparedPanel panel, RectD bounds, TextMeasurer text, PlotTheme theme, LegendTrial? trial,
        out ImmutableArray<PlotDiagnostic> faults,
        CancellationToken cancellationToken, bool sharedLegend = false, (FigureLayout Layout, Margins Margins)? aligned = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var problems = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var valid = Check(title, null);
        valid &= Check(panel.X.Title, "x");
        valid &= Check(panel.Y.Title, "y");
        var legend = new PanelLegend(sharedLegend ? [] : LegendEntry.Group(panel.Layers), trial);
        foreach (var entry in legend.Entries)
        {
            valid &= Check(entry.Layer.Title, "legend");
        }

        var size = new SizeD(bounds.Width, bounds.Height);
        var layout = aligned?.Layout ?? new FigureLayout(place, title, panel, size, text, legend);
        var margins = aligned?.Margins ?? layout.ChooseMargins();
        // A new tick step can introduce a taller glyph or a fallback font. The measured height can only grow.
        while (aligned is null && layout._lineHeight < text.Ascent + text.Descent)
        {
            layout = new FigureLayout(place, title, panel, size, text, legend);
            margins = layout.ChooseMargins();
        }

        foreach (var tick in margins.X.Ticks)
        {
            valid &= Check(tick.Label, "x");
        }

        foreach (var tick in margins.Y.Ticks)
        {
            valid &= Check(tick.Label, "y");
        }

        var errors = layout.FindFaults(margins);
        problems.AddRange(errors);
        if (!valid || !errors.IsEmpty)
        {
            faults = problems.DrainToImmutable();
            return null;
        }

        var result = layout.Draw(margins, bounds, theme, problems, cancellationToken);
        faults = result.Diagnostics;
        return result;

        bool Check(string? label, string? channel)
        {
            return string.IsNullOrWhiteSpace(label) || text.Check(label, channel is null ? null : panel.Key, channel, problems);
        }
    }

    private bool HasXTicks => _panel.X.Domain is not null && _panel.X.RequestedTicks is not { IsEmpty: true };

    private double BottomStrip => _legendStrip + _xTitleStrip + (HasXTicks ? _lineHeight : 0);

    private double BelowAxis => HasXTicks ? TickLength + Gap : 0;

    private Margins ChooseMargins(SharedSpace? space = null)
    {
        // The labels of the vertical axis are all one line high, so its ticks can be settled first.
        var top = Padding + _titleStrip;
        var bottom = _size.Height - Padding - (space?.Bottom ?? BottomStrip);
        var below = space?.Below ?? BelowAxis;
        var y = Fit(
            _panel.Y,
            bottom - below - top,
            FitY,
            domain => Sparse(domain, _panel.Y).MinBy(ticks => PageFor(HalvesY(ticks), RoomY(ticks), top, top, below)));

        if (space?.Narrow == true)
        {
            y = FindNarrowest(y);
        }

        var first = Padding + (space?.YTitle ?? _yTitleStrip);
        var x = FitX(first, StartX(y));
        if (!x.Fits && space is null)
        {
            // Shorter vertical labels also help category axes and axes without ticks.
            y = FindNarrowest(y);
            x = FitX(first, StartX(y), x.Ticks);
        }

        // A low label of the vertical axis can reach past the plot area. The horizontal labels go below it.
        var reach = y.Ticks.IsEmpty ? 0 : (_lineHeight / 2) - ((_panel.Y.Reversed ? 1 - y.Ticks[^1].Fraction : y.Ticks[0].Fraction) * y.Length);
        return new(Math.Max(TickLength + Gap, reach), x, y);

        AxisFit FitY(ImmutableArray<Tick> ticks)
        {
            return Stretch(ticks, HalvesY(ticks), RoomY(ticks), top, top, bottom, below);
        }

        double StartX(AxisFit axis)
        {
            return space?.Left is { } margin ? Padding + margin : first + YLabelWidth(axis);
        }

        // Of the ticks that fit, this keeps the present ones if no others have shorter labels, and then prefers more ticks.
        AxisFit FindNarrowest(AxisFit axis)
        {
            return _panel.Y.Domain is not { } domain || !_panel.Y.Categories.IsEmpty || _panel.Y.RequestedTicks is not null
                ? axis
                : Sparse(domain, _panel.Y).Reverse().Select(FitY).Where(other => other.Fits || !axis.Fits)
                    .Prepend(axis).MinBy(other => WidthY(other.Ticks))!;
        }
    }

    private AxisFit FitX(double first, double left, ImmutableArray<Tick>? retry = null)
    {
        var right = _size.Width - Padding - _side.Width;
        if (retry is { } ticks)
        {
            // A retry can change automatic ticks only.
            return Arrange(_panel.X.Domain is { } domain && _panel.X.Categories.IsEmpty && _panel.X.RequestedTicks is null
                ? ChooseLeastX(domain)
                : ticks);
        }

        return Fit(_panel.X, right - left, Arrange, ChooseLeastX);

        AxisFit Arrange(ImmutableArray<Tick> values) =>
            Stretch(values, HalvesX(values), RoomX(values), first, left, right, 0);

        // The fewest ticks do not always need the least room, because the labels of a step of 2.5 are longer than those of 2.
        ImmutableArray<Tick> ChooseLeastX(PreparedDomain domain) =>
            Sparse(domain, _panel.X).MinBy(values => PageFor(HalvesX(values), RoomX(values), first, left, 0));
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
        return Room(ticks, tick => _text.Measure(tick.Label), _lineHeight / 2);
    }

    private double RoomY(ImmutableArray<Tick> ticks)
    {
        return Room(ticks, _ => _lineHeight, 0);
    }

    private ImmutableArray<Tick> Localize(ImmutableArray<Tick> ticks)
    {
        var format = _text.Culture.NumberFormat;
        if (format.NegativeSign == "-" && format.PositiveSign == "+" && format.NumberDecimalSeparator == ".")
        {
            return ticks;
        }

        // A custom sign can disappear or make two different values read alike. Keep the whole axis consistent.
        if (string.IsNullOrWhiteSpace(format.NegativeSign))
        {
            return ticks;
        }

        var localized = ImmutableArray.CreateRange(ticks, tick => tick with { Label = _text.Format(tick.Label) });
        return localized.Select(tick => tick.Label).Distinct(StringComparer.Ordinal).Count() == ticks.Length ? localized : ticks;
    }

    private IEnumerable<ImmutableArray<Tick>> Sparse(PreparedDomain domain, PreparedScale scale) =>
        scale.Kind == ScaleKind.Utc
            ? UtcTicks.Choices(domain, MaxIntervals, _text.Culture).Reverse()
            : Ticks.ListSparse(domain, scale.Kind, scale.WholeNumbers).Select(Localize);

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

        if (scale.RequestedTicks is { } requested)
        {
            if (scale.Kind == ScaleKind.Utc && !scale.LiteralTickLabels)
            {
                return arrange(UtcTicks.Label(requested, domain, _text.Culture));
            }

            var ticks = ImmutableArray.CreateRange(requested, tick => new Tick(tick.Value, tick.Fraction, tick.Label!));
            return arrange(scale.LiteralTickLabels ? ticks : Localize(ticks));
        }

        if (!scale.Categories.IsEmpty)
        {
            var ticks = ImmutableArray.CreateRange(scale.Categories.Select((label, i) =>
                new Tick(ExactNumber.FromInteger(i), (i + 0.5) / scale.Categories.Length, label)));
            return arrange(ticks);
        }

        // The length can be negative, and huge text can make this NaN. Both give the fewest intervals.
        var wanted = length / (LinesPerInterval * _lineHeight);
        var intervals = wanted >= MinIntervals ? (int)Math.Min(wanted, MaxIntervals) : MinIntervals;
        if (scale.Kind == ScaleKind.Utc)
        {
            foreach (var ticks in UtcTicks.Choices(domain, intervals, _text.Culture))
            {
                var candidate = arrange(ticks);
                if (candidate.Fits)
                {
                    return candidate;
                }
            }

            return arrange(chooseLast(domain));
        }

        var fit = arrange(Localize(Ticks.Choose(domain, intervals, scale.Kind, scale.WholeNumbers)));
        for (var attempt = 2; attempt < MaxAttempts && !fit.Fits; attempt++)
        {
            intervals /= 2;
            fit = arrange(Localize(Ticks.Choose(domain, intervals, scale.Kind, scale.WholeNumbers)));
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
    private static AxisFit Stretch(
        ImmutableArray<Tick> ticks, (double Share, double Half)[] labels, double required,
        double first, double start, double end, double after)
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

        return new(ticks, FindStart(labels, first, start, length), length, required);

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
    private static double Room(ImmutableArray<Tick> ticks, Func<Tick, double> measure, double gap)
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

            var needed = ((measure(ticks[i - 1]) + measure(ticks[i])) / 2) + gap;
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
        foreach (var entry in _legend)
        {
            // Written so that NaN, which huge text can give, does not fit.
            var room = TitleRow.Length - SampleWidth - Gap;
            var length = _text.Measure(entry.Layer.Title!);
            if (!(length <= room))
            {
                Report("legend", $"The legend entry, '{MessageText.Describe(entry.Layer.Title!)}',", length, "width", room);
            }
        }

        if (_sideLegend is { Fits: false })
        {
            Report("legend", $"One column of {_sideLegend.Description}", _sideLegend.Height, "height", SideColumn.Length);
        }

        // If the vertical labels alone fill the page, check whether x would still fail without them.
        var x = margins.X;
        var labelRoom = TitleRow.Length - _side.Width - _yTitleStrip - TickLength - Gap - 1;
        if (!x.Fits && _panel.Y.RequestedTicks is { IsEmpty: false } && WidthY(margins.Y.Ticks) > labelRoom + Slack)
        {
            Report("y", $"The y tick labels of panel '{_panel.Key}'", WidthY(margins.Y.Ticks), "width", labelRoom);
            x = FitX(XTitleRow.Start, XTitleRow.Start);
        }

        CheckAxis("x", "width", x);
        if (!x.Fits && !_side.Items.IsEmpty)
        {
            faults.Add(new(
                PlotDiagnosticCode.NotEnoughSpace, _side.Explain($"the x axis of panel '{_panel.Key}'"), _panel.Key, null, "legend"));
        }

        CheckAxis("y", "height", margins.Y);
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

        void CheckAxis(string channel, string direction, AxisFit axis)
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

                var reason = axis.Ticks.IsEmpty ? "" : $" to show {axis.Ticks.Length} tick labels";
                Report(channel, $"The {channel} axis of panel '{_panel.Key}'", axis.Room, $"{direction}{reason}", axis.Length);
            }
        }

        void Report(string? channel, string subject, double need, string what, double room, string advice = "")
        {
            faults.Add(new(
                PlotDiagnosticCode.NotEnoughSpace,
                DescribeNeed(subject, need, what, _place, _size, room) + advice,
                channel is null ? null : _panel.Key,
                null,
                channel));
        }
    }

    private static string DescribeRoom(string direction, TitleLines lines) =>
        lines.Tried == 1 ? direction : string.Create(CultureInfo.InvariantCulture, $"{direction} on {lines.Tried} lines");

    // Round away from each other, so that the message never shows room for what does not fit.
    private static string DescribeNeed(string subject, double need, string what, string place, SizeD size, double room) => string.Create(
        CultureInfo.InvariantCulture,
        $"{subject} needs {Math.Ceiling(need):G6} {(need > 1 ? "units" : "unit")} of {what}, but the {place} of {size.Width:G6} by {size.Height:G6} leaves {Math.Max(Math.Floor(room), 0):G6}. Use a larger page or smaller text.");

    // The three strips for titles. None of them overlaps another.
    private (double Start, double Length) TitleRow => (Padding, _size.Width - (2 * Padding));

    private (double Start, double Length) XTitleRow =>
        (Padding + _yTitleStrip, _size.Width - (2 * Padding) - _yTitleStrip - _side.Width);

    private (double Start, double Length) YTitleColumn =>
        (Padding + _titleStrip, _size.Height - (2 * Padding) - _titleStrip - _legendStrip);

    private (double Start, double Length) SideColumn =>
        (Padding + _titleStrip, _size.Height - (2 * Padding) - _titleStrip);

    private DrawnPanel Draw(
        Margins margins, RectD bounds, PlotTheme theme, ImmutableArray<PlotDiagnostic>.Builder diagnostics, CancellationToken cancellationToken)
    {
        var area = new RectD(margins.X.Start, margins.Y.Start, margins.X.Length, margins.Y.Length);
        var x = Scale(_panel.X, area.X, area.Right);
        var y = Scale(_panel.Y, area.Bottom, area.Y);

        // The picture uses local coordinates. An offset can make distinct positions round together on the page.
        var placed = new RectD(bounds.X + area.X, bounds.Y + area.Y, area.Width, area.Height);
        var pageX = bounds.X == 0 ? x : Scale(_panel.X, placed.X, placed.Right);
        var pageY = bounds.Y == 0 ? y : Scale(_panel.Y, placed.Bottom, placed.Y);
        CheckPositions(_panel, pageX, pageY, diagnostics, cancellationToken);
        CheckStyles(_entries, _ => _panel.Key, diagnostics);
        var labels = PlaceLabels(margins, area, x, y);
        var builder = PanelPainter.Paint(_panel, _size, area, x, y, margins.X.Ticks, margins.Y.Ticks, TickLength, theme, cancellationToken);
        foreach (var label in labels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _text.Draw(builder, label, PanelPainter.Ink(theme));
        }

        for (var i = 0; i < _legend.Length; i++)
        {
            var box = labels[labels.Length - _legend.Length + i].Box;
            PanelPainter.Sample(builder, _legend[i], theme, new(Padding, box.Y, SampleWidth, box.Height));
        }

        if (_sideLegend is not null)
        {
            var origin = PlaceSide(_sideLegend, new([_sideLegend]), _side.Width, area.Y, _size);
            var entries = _sideLegend.PlaceLabels(origin, _text).ToArray();
            foreach (var label in entries)
            {
                _text.Draw(builder, label, PanelPainter.Ink(theme));
            }

            _sideLegend.DrawSamples(builder, origin, theme);
            labels = labels.AddRange(entries);
        }

        return new(builder.Build(), new(_panel.Key, bounds, placed, pageX, pageY), labels, diagnostics.DrainToImmutable());

        static PlotScale? Scale(PreparedScale scale, double start, double end)
        {
            if (scale.Reversed)
            {
                (start, end) = (end, start);
            }

            return scale.Domain is { } domain ? new(domain, start, end, scale.Kind) : null;
        }
    }

    /// <summary>Puts a legend level with the top of the plot area, or higher if it would reach below the page.</summary>
    /// <param name="legend">The legend.</param>
    /// <param name="own">The items of this page or panel, which can be narrower than the room for them.</param>
    /// <param name="room">The width that the layout keeps at the right.</param>
    /// <param name="top">The top of the plot area.</param>
    /// <param name="size">The size of the page or cell.</param>
    private static PointD PlaceSide(SideLegend legend, SideStrip own, double room, double top, SizeD size) => new(
        size.Width - Padding - room + own.OffsetOf(legend), Math.Min(top, size.Height - Padding - legend.Height));

    // Two series look alike without color when they have the same style and the same kinds of marks. Report the first such pair.
    private static void CheckStyles(
        ImmutableArray<LegendEntry> legend, Func<PreparedLayer, string> panel, ImmutableArray<PlotDiagnostic>.Builder problems)
    {
        var seen = new Dictionary<(int Style, bool Fills, bool Lines, bool Points), PreparedLayer>();
        foreach (var entry in legend)
        {
            var layer = entry.Layer;
            // A band uses a solid fill in every series. Another mark in the legend can supply a noncolor cue.
            var onlyBands = entry.Fills && !entry.Pattern && !entry.Lines && !entry.Points;
            var look = (onlyBands ? 0 : PanelPainter.Style(layer), entry.Fills, entry.Lines, entry.Points);
            if (!seen.TryAdd(look, layer) && seen[look].Series != layer.Series)
            {
                problems.Add(new(
                    PlotDiagnosticCode.IndistinctSeries,
                    $"The series '{MessageText.Describe(layer.Title!)}' looks like '{MessageText.Describe(seen[look].Title!)}' without color. "
                        + (onlyBands || seen[look].Kind == MarkKind.Band
                            ? "Pair a solid band with a line or points to distinguish it."
                            : "Only the first six series have styles of their own."),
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
            var length = panel.Layers.Sum(layer =>
                layer.Runs.Sum(run => run.Length) * (layer.Kind is MarkKind.Rectangles or MarkKind.Band || layer.IsRange || layer.IsStacked ? 2 : 1));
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
                    for (var i = 0; i < layer.Channels.Length; i++)
                    {
                        var column = layer.Channels[i];
                        var horizontal = layer.Kind == MarkKind.Rectangles ? i < 2 : column.Name == "x";
                        if (horizontal != (name == "x"))
                        {
                            continue;
                        }

                        foreach (var run in layer.Runs)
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
                            panel.Key, location.Layer.Key, name, location.IsAreaBaseline ? null : location.Layer.FindSourceRow(location.Row)));
                        return;
                    }
                }
            }
            finally
            {
                ArrayPool<Projection>.Shared.Return(buffer, clearArray: true);
            }
        }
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
            LabelRole.XTitle, _xTitleLines, XTitleRow, _size.Height - Padding - _legendStrip - _xTitleLines.Height(_lineHeight));
        for (var i = 0; i < _yTitleLines.Lines.Length; i++)
        {
            // It reads upward, so its baseline starts at the bottom of the box and its ascent is on the left. The next line is to the right.
            var line = _yTitleLines.Lines[i];
            var length = _text.Measure(line);
            var start = Center(line, area.Y + (area.Height / 2), YTitleColumn);
            var left = Padding + (i * _lineHeight);
            labels.Add(new(LabelRole.YTitle, line, new(left + _text.Ascent, start + length), new(left, start, _lineHeight, length)));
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

        for (var i = 0; i < _legend.Length; i++)
        {
            var row = _size.Height - Padding - _legendStrip + Gap + (i * (_legendHeight + Gap));
            var top = row + ((_legendHeight - _lineHeight) / 2);
            AddLevel(LabelRole.Legend, _legend[i].Layer.Title!, Padding + SampleWidth + Gap, top);
        }

        return labels.DrainToImmutable();

        void AddLevel(LabelRole role, string text, double left, double top)
        {
            labels.Add(new(role, text, new(left, top + _text.Ascent), new(left, top, _text.Measure(text), _lineHeight)));
        }

        void AddLines(LabelRole role, TitleLines title, (double Start, double Length) strip, double top)
        {
            for (var i = 0; i < title.Lines.Length; i++)
            {
                AddLevel(role, title.Lines[i], Center(title.Lines[i], area.X + (area.Width / 2), strip), top + (i * _lineHeight));
            }
        }

        // Centers a line of a title on the plot area, but keeps it inside its strip.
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
