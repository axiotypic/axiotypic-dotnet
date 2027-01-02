// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <remarks>
/// <para>
/// <b>The color bar.</b> It takes a strip on the right of a panel or of the whole grid. Everything else is then laid out as on a page
/// without the strip, except that a title above and a legend below keep the full width. A legend on the right has its own strip
/// outside that of the bar. From left to right, the strip has a gap, the bar, its tick labels and its title. A key for missing
/// values is below the bar.
/// </para>
/// <para>
/// The strip has room for the widest labels that the bar can have at any height. Its width therefore never depends on the height
/// of the plot area, which in turn depends on the width.
/// </para>
/// </remarks>
internal sealed partial class FigureLayout
{
    /// <summary>The distance from the room of the plot area to the color bar, or to the key for missing values.</summary>
    private const double BarGap = 16;

    private sealed class ColorBarLayout
    {
        private const double BarWidth = 12;

        // The length of the point at an end of the bar that stands for numbers outside the limits.
        private const double TipLength = 10;

        private readonly PreparedColorBar _bar;
        private readonly TextMeasurer _text;
        private readonly string _owner;
        private readonly double _lineHeight;
        private readonly TitleLines _title;
        private readonly double _titleRoom;
        private readonly double _markerWidth;
        private readonly double _sampleWidth;
        private readonly double _keyHeight;
        private readonly ImmutableArray<ImmutableArray<Tick>> _choices = [];

        /// <param name="bar">What to show.</param>
        /// <param name="owner">Names the panel or the grid in messages.</param>
        /// <param name="text">Measures the labels.</param>
        /// <param name="height">The room from the top of the strip to its bottom.</param>
        public ColorBarLayout(PreparedColorBar bar, string owner, TextMeasurer text, double height)
        {
            _bar = bar;
            _text = text;
            _owner = owner;
            var labelWidth = 0.0;
            if (bar.Scale is not null)
            {
                _choices = new TickWriter(text).ListAll(bar.Ticks);
                labelWidth = _choices.Max(WidthOf);
            }

            var keyWidth = bar.HasMissing ? text.Measure(bar.MissingLabel) : 0;
            if (bar.Scale is not null && !string.IsNullOrWhiteSpace(bar.Ticks.Title))
            {
                text.Measure(bar.Ticks.Title);
            }

            // Text in a fallback font can be taller, so this comes after each text has been measured.
            _lineHeight = text.Ascent + text.Descent;
            if (bar.Missing is { } missing)
            {
                var marker = Marker.MaxHeight(PanelPainter.MarkerSize(missing));
                _markerWidth = Math.Max(BarWidth, marker);
                _keyHeight = marker;
            }

            if (bar.HasMissing)
            {
                // A point and a cell without a number look different, so the key can need both samples.
                var cell = bar.HasMissingCells ? PanelPainter.MissingCellSize : default;
                _sampleWidth = _markerWidth + (_markerWidth > 0 && cell.Width > 0 ? Gap : 0) + cell.Width;
                _keyHeight = Math.Max(_lineHeight, Math.Max(_keyHeight, cell.Height));
                keyWidth += _sampleWidth + Gap;
            }

            // The title and the key can both reach into the middle of the strip, so the title ends above the key.
            _titleRoom = Math.Max(0, height - (bar.HasMissing ? _keyHeight + Gap : 0));
            _title = TitleLines.Break(bar.Scale is null ? null : bar.Ticks.Title, _titleRoom, text);

            var barWidth = bar.Scale is null ? 0
                : BarWidth + TickLength + Gap + labelWidth + (_title.Lines.IsEmpty ? 0 : Gap + _title.Height(_lineHeight));
            Width = Math.Max(barWidth, keyWidth);
        }

        /// <summary>Gets the width of the bar with its labels, or of the key if that is wider.</summary>
        public double Width { get; }

        private double WidthOf(ImmutableArray<Tick> ticks) => ticks.Max(tick => _text.Measure(tick.Label));

        /// <summary>Reports text that the font cannot draw.</summary>
        public bool Check(Placement placement, string? panel, ImmutableArray<PlotDiagnostic>.Builder problems)
        {
            var valid = true;
            foreach (var label in Texts())
            {
                valid &= _text.Check(label, panel, ColorPreparation.Channel, problems);
            }

            return valid;

            IEnumerable<string> Texts()
            {
                if (!_title.Lines.IsEmpty)
                {
                    yield return _bar.Ticks.Title!;
                }

                foreach (var tick in placement.Axis?.Ticks ?? [])
                {
                    yield return tick.Label;
                }

                if (_bar.HasMissing)
                {
                    yield return _bar.MissingLabel;
                }
            }
        }

        /// <summary>Puts the bar beside a plot area or, if that is too low for it, in the whole height of the strip.</summary>
        /// <param name="left">Where the bar starts.</param>
        /// <param name="first">The top of the strip.</param>
        /// <param name="last">The bottom of the strip.</param>
        /// <param name="top">The top of the plot area.</param>
        /// <param name="bottom">The bottom of the plot area.</param>
        public Placement Place(double left, double first, double last, double top, double bottom)
        {
            var beside = Arrange(top, bottom);
            var title = _title.Lines.Select(_text.Measure).DefaultIfEmpty(0).Max();
            return beside.Fits && title <= beside.TitleEnd - first + Slack ? beside : Arrange(first, last);

            Placement Arrange(double start, double end)
            {
                var key = Math.Max(0, end - _keyHeight);
                if (_bar.Scale is null)
                {
                    // Without a bar, the key goes to the top. It is the first thing that a reader looks for there.
                    return new(null, left, start, first, last, last, end - start + Slack >= _keyHeight);
                }

                var lowest = last;
                if (_bar.HasMissing)
                {
                    end = key - Padding;
                    lowest = key - Gap;
                }

                start += _bar.HasAbove ? TipLength : 0;
                end -= _bar.HasBelow ? TipLength : 0;
                var axis = Choose(first, start, end, Math.Max(lowest, end));
                return new(axis, left, key, first, last, _bar.HasMissing ? key - Gap : last, axis.Fits);
            }
        }

        private AxisFit Choose(double first, double start, double end, double last)
        {
            var wanted = (end - start) / (LinesPerInterval * _lineHeight);
            var intervals = wanted >= MinIntervals ? (int)Math.Min(wanted, TickWriter.MaxIntervals) : MinIntervals;
            var fits = _choices.Where(ticks => ticks.Length <= intervals + 1).Select(Arrange).ToArray();
            return fits.FirstOrDefault(fit => fit.Fits) ?? _choices.Select(Arrange).MinBy(fit => fit.Room - fit.Length)!;

            AxisFit Arrange(ImmutableArray<Tick> ticks) => Stretch(
                ticks, [.. ticks.Select(tick => (1 - tick.Fraction, _lineHeight / 2))], Room(ticks, _ => _lineHeight, 0),
                first, start, last, last - end, double.PositiveInfinity);
        }

        /// <summary>Reports a bar, a title or a key that has too little room.</summary>
        /// <param name="placement">The place of the bar.</param>
        /// <param name="panel">The key of the panel, or null for the bar of a grid.</param>
        /// <param name="place">What the size belongs to.</param>
        /// <param name="size">The size of the page or the panel.</param>
        /// <param name="faults">Receives the problems.</param>
        public void FindFaults(Placement placement, string? panel, string place, SizeD size, ImmutableArray<PlotDiagnostic>.Builder faults)
        {
            // Written so that NaN, which huge text can give, does not fit.
            var room = size.Width - (2 * Padding) - BarGap;
            if (!(Width <= room))
            {
                Report($"The color bar of {_owner}", Width, "width", room);
            }

            if (!_title.Fits)
            {
                var advice = _bar.Ticks.HasColumnTitle
                    ? $" The title is the name of a column. Replace it with {nameof(ColorScale)}.{nameof(ColorScale.WithTitle)}, or hide it with an empty title."
                    : "";
                Report(
                    $"The title of the color bar of {_owner}, '{MessageText.Describe(_bar.Ticks.Title!)}',", _title.Need,
                    DescribeRoom("height", _title), _titleRoom, advice);
            }

            if (!placement.Fits)
            {
                var (need, length, reason) = placement.Axis is { } axis
                    ? (axis.Room, axis.Length, string.Create(CultureInfo.InvariantCulture, $" to show {axis.Ticks.Length} tick labels"))
                    : (_keyHeight, placement.Last - placement.First, "");
                Report($"The color bar of {_owner}", need, $"height{reason}", length);
            }

            void Report(string subject, double need, string what, double length, string advice = "")
            {
                faults.Add(new(
                    PlotDiagnosticCode.NotEnoughSpace, DescribeNeed(subject, need, what, place, size, length) + advice, panel,
                    channel: ColorPreparation.Channel));
            }
        }

        /// <summary>Says whether the bar, its key or one of their texts is too close to one of these boxes to read both.</summary>
        public bool Touches(Placement placement, IEnumerable<RectD> others)
        {
            var boxes = PlaceLabels(placement).Select(label => label.Box).ToList();
            if (placement.Axis is { } axis)
            {
                var start = axis.Start - (_bar.HasAbove ? TipLength : 0);
                var end = axis.Start + axis.Length + (_bar.HasBelow ? TipLength : 0);
                boxes.Add(new(placement.Left, start, BarWidth + TickLength, end - start));
            }

            if (_bar.HasMissing)
            {
                boxes.Add(new(placement.Left, placement.KeyTop, _sampleWidth, _keyHeight));
            }

            return others.Any(other => boxes.Any(box =>
                box.X < other.Right + Gap && other.X < box.Right + Gap && box.Y < other.Bottom && other.Y < box.Bottom));
        }

        /// <summary>Paints the bar and its labels, and returns the labels.</summary>
        public ImmutableArray<PlacedLabel> Draw(PictureBuilder builder, Placement placement, FigureStyle style)
        {
            if (placement.Axis is { } axis)
            {
                PanelPainter.PaintColorBar(
                    builder, _bar, new(placement.Left, axis.Start, BarWidth, axis.Length), TipLength, axis.Ticks, TickLength, style);
            }

            if (_bar.Missing is { } missing)
            {
                PanelPainter.PaintMissing(
                    builder, missing, new(placement.Left + (_markerWidth / 2), placement.KeyTop + (_keyHeight / 2)), style.Theme);
            }

            if (_bar.HasMissingCells)
            {
                var cell = PanelPainter.MissingCellSize;
                PanelPainter.PaintMissingCell(
                    builder,
                    new(placement.Left + _sampleWidth - cell.Width, placement.KeyTop + ((_keyHeight - cell.Height) / 2), cell.Width, cell.Height),
                    style);
            }

            var labels = PlaceLabels(placement);
            foreach (var label in labels)
            {
                _text.Draw(builder, label, PanelPainter.Ink(style.Theme));
            }

            return labels;
        }

        private ImmutableArray<PlacedLabel> PlaceLabels(Placement placement)
        {
            var labels = ImmutableArray.CreateBuilder<PlacedLabel>();
            if (placement.Axis is { } axis)
            {
                var box = new RectD(placement.Left, axis.Start, BarWidth, axis.Length);
                var left = box.Right + TickLength + Gap;
                foreach (var tick in axis.Ticks)
                {
                    Add(LabelRole.ColorTick, tick.Label, left, box.Bottom - (tick.Fraction * box.Height) - (_lineHeight / 2));
                }

                for (var i = 0; i < _title.Lines.Length; i++)
                {
                    // It reads upward, as the title of a vertical axis does.
                    var line = _title.Lines[i];
                    var length = _text.Measure(line);
                    var start = Math.Max(placement.First, Math.Min(box.Y + ((box.Height - length) / 2), placement.TitleEnd - length));
                    var edge = left + WidthOf(axis.Ticks) + Gap + (i * _lineHeight);
                    labels.Add(new(LabelRole.ColorTitle, line, new(edge + _text.Ascent, start + length), new(edge, start, _lineHeight, length)) { IsTurned = true });
                }
            }

            if (_bar.HasMissing)
            {
                Add(
                    LabelRole.ColorMissing, _bar.MissingLabel, placement.Left + _sampleWidth + Gap,
                    placement.KeyTop + ((_keyHeight - _lineHeight) / 2));
            }

            return labels.DrainToImmutable();

            void Add(LabelRole role, string text, double left, double top)
            {
                labels.Add(new(role, text, new(left, top + _text.Ascent), new(left, top, _text.Measure(text), _lineHeight)));
            }
        }

        /// <summary>The place of a bar and its key.</summary>
        /// <param name="Axis">The bar with its ticks, or null without limits.</param>
        /// <param name="Left">The left edge of the bar and the key.</param>
        /// <param name="KeyTop">The top of the key for missing values.</param>
        /// <param name="First">The top of the strip.</param>
        /// <param name="Last">The bottom of the strip.</param>
        /// <param name="TitleEnd">Where the title must end.</param>
        /// <param name="Fits">Whether the bar and the key have enough height.</param>
        public sealed record Placement(AxisFit? Axis, double Left, double KeyTop, double First, double Last, double TitleEnd, bool Fits);
    }

    /// <summary>Puts the color bar of the panel beside its plot area.</summary>
    private ColorBarLayout.Placement? PlaceColorBar(Margins margins)
    {
        if (_bar is null)
        {
            return null;
        }

        var strip = _size.Width - Padding + BarGap;
        if (margins.Fits && margins.X.IsShortened && !_panel.Layers.Any(layer => layer.Kind == MarkKind.Text))
        {
            // Equal units can leave much of the width empty. The bar then follows the plot area, unless a text is in the way. A tick
            // label or the title of the horizontal axis can reach far past the plot area.
            var area = new RectD(margins.X.Start, margins.Y.Start, margins.X.Length, margins.Y.Length);
            var left = area.Right + Math.Max(BarGap, _edge.X);
            if (left < strip && Place(left) is { Fits: true } near && !_bar.Touches(near, BelowPlotArea(area)))
            {
                return near;
            }
        }

        return Place(strip);

        ColorBarLayout.Placement Place(double left)
        {
            var (first, length) = YTitleColumn;
            return _bar.Place(left, first, first + length, margins.Y.Start, margins.Y.Start + margins.Y.Length);
        }

        IEnumerable<RectD> BelowPlotArea(RectD area) =>
            PlaceLabels(margins, area, Scale(_panel.X, area.X, area.Right), Scale(_panel.Y, area.Bottom, area.Y))
                .Where(label => label.Role is LabelRole.XTick or LabelRole.XTitle)
                .Select(label => label.Box);
    }
}
