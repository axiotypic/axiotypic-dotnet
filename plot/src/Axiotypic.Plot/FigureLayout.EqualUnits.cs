// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <remarks>
/// <para>
/// <b>Equal units.</b> Only the lengths of the axes change, never their limits. Find the longest axes, shorten one of them, choose
/// its ticks again and repeat if the new labels leave less room.
/// </para>
/// <para>
/// Panels that share an axis need the same length for it. Equal units tie the two axes of a panel together. So all axes that are tied
/// to each other get one length for a unit, and the axis with the least room sets it. Every other axis only gets shorter, so the two
/// requests never conflict.
/// </para>
/// </remarks>
internal sealed partial class FigureLayout
{
    /// <summary>Limits the axes of a panel, for a second look at its margins.</summary>
    /// <param name="MostX">The greatest length of the horizontal axis.</param>
    /// <param name="MostY">The greatest length of the vertical axis.</param>
    /// <param name="X">The ticks to keep, or null to choose them for the length.</param>
    /// <param name="Y">The ticks to keep, or null to choose them for the length.</param>
    private sealed record AxisRequest(double MostX, double MostY, ImmutableArray<Tick>? X = null, ImmutableArray<Tick>? Y = null);

    /// <summary>Chooses the margins of a panel that shares no axis.</summary>
    private Margins ChooseOwnMargins()
    {
        return _panel.EqualUnits
            ? EqualizeUnits([_panel], GridShape.Single, requests => [(this, ChooseMargins(request: requests?[0]))])[0].Margins
            : ChooseMargins();
    }

    private static (FigureLayout Layout, Margins Margins)[] AlignUnits(
        PreparedFigure figure, SizeD size, TextMeasurer text, CancellationToken cancellationToken)
    {
        return EqualizeUnits(figure.Panels, figure.Shape, requests => Align(figure, size, text, cancellationToken, requests));
    }

    private static (FigureLayout Layout, Margins Margins)[] EqualizeUnits(
        ImmutableArray<PreparedPanel> panels, GridShape shape, Func<AxisRequest[]?, (FigureLayout Layout, Margins Margins)[]> choose)
    {
        var chosen = choose(null);
        var ties = new UnitTies(panels, shape);

        // If the labels do not fit on the longest axes, equal units are not the cause.
        if (ties.IsEmpty || !chosen.All(item => item.Margins.Fits))
        {
            return chosen;
        }

        var units = ties.FindUnits(chosen);
        while (true)
        {
            // Choose ticks for the shorter axes. Their labels can leave more or less room, so measure the space again.
            var limits = units;
            chosen = choose([.. panels.Select((_, i) => ties.Limit(i, limits))]);
            var settled = Settle(i => (chosen[i].Margins.X.Ticks, chosen[i].Margins.Y.Ticks), out units);
            if (settled.All(item => item.Margins.Fits))
            {
                return settled;
            }

            // Each set of ticks gives one length for a unit, and there are few sets. The length falls each time, so this ends.
            if (!units.Zip(limits).Any(pair => pair.First < pair.Second))
            {
                return FindOtherTicks() ?? settled;
            }
        }

        // Finds the longest axes with some ticks, then shortens them without another choice of ticks.
        (FigureLayout Layout, Margins Margins)[] Settle(
            Func<int, (ImmutableArray<Tick> X, ImmutableArray<Tick> Y)> ticks, out double[] units)
        {
            var kept = Enumerable.Range(0, panels.Length).Select(ticks).ToArray();
            var longest = choose([.. kept.Select(item => new AxisRequest(double.PositiveInfinity, double.PositiveInfinity, item.X, item.Y))]);
            var found = ties.FindUnits(longest);
            var settled = choose([.. kept.Select((item, i) => ties.Limit(i, found) with { X = item.X, Y = item.Y })]);
            units = found;
            return [.. settled.Select((item, i) => (item.Layout, item.Layout.MoveTitles(item.Margins, longest[i].Margins)))];
        }

        // The labels of one axis change the room for the other, so the ticks that suit each axis alone can fail together. Try the other
        // steps in pairs, so that a larger page is not refused when a smaller one is drawn.
        (FigureLayout Layout, Margins Margins)[]? FindOtherTicks()
        {
            var steps = chosen.Select((item, i) => (
                X: ties.IsTied(i, false) ? item.Layout.ListSteps(panels[i].X, item.Margins.X.Ticks) : [item.Margins.X.Ticks],
                Y: ties.IsTied(i, true) ? item.Layout.ListSteps(panels[i].Y, item.Margins.Y.Ticks) : [item.Margins.Y.Ticks])).ToArray();
            for (var x = 0; x < steps.Max(item => item.X.Length); x++)
            {
                for (var y = 0; y < steps.Max(item => item.Y.Length); y++)
                {
                    var settled = Settle(i => (Pick(steps[i].X, x), Pick(steps[i].Y, y)), out _);
                    if (settled.All(item => item.Margins.Fits))
                    {
                        return settled;
                    }
                }
            }

            return null;
        }

        static ImmutableArray<Tick> Pick(ImmutableArray<Tick>[] steps, int index) => steps[Math.Min(index, steps.Length - 1)];
    }

    /// <summary>Lists the automatic ticks to try on a short axis, from many to few, or the present ones if they cannot change.</summary>
    private ImmutableArray<Tick>[] ListSteps(PreparedScale scale, ImmutableArray<Tick> present)
    {
        return scale is { Domain: { } domain, RequestedTicks: null, Categories.IsEmpty: true } ? [.. Sparse(domain, scale).Reverse()] : [present];
    }

    /// <summary>Moves the titles of shortened axes toward the plot area, as far as the tick labels let them.</summary>
    private Margins MoveTitles(Margins margins, Margins longest)
    {
        var (x, y) = (margins.X, margins.Y);
        var bottom = _size.Height - Padding - BottomStrip;
        var rise = Math.Min(longest.Y.Start + longest.Y.Length - y.Start - y.Length, bottom - y.Start - y.Length - (HasXTicks ? margins.XLabelOffset : 0));
        foreach (var (share, half) in HalvesY(y.Ticks))
        {
            rise = Math.Min(rise, bottom - y.Start - (share * y.Length) - half);
        }

        rise = y.IsShortened ? Math.Max(0, rise) : 0;
        var shift = x.Start - longest.X.Start;
        foreach (var (share, half) in HalvesX(x.Ticks))
        {
            shift = Math.Min(shift, x.Start + (share * x.Length) - half - Padding - _yTitleStrip);
        }

        // A title that is longer than its axis can reach past the title of the other axis.
        var lowest = _yTitleLines.Lines.Select(line => Center(line, y.Start + (y.Length / 2), YTitleColumn) + _text.Measure(line)).Append(0).Max();
        if (lowest > _size.Height - Padding - _legendStrip - _xTitleLines.Height(_lineHeight) - rise)
        {
            foreach (var line in _xTitleLines.Lines)
            {
                shift = Math.Min(shift, Center(line, x.Start + (x.Length / 2), XTitleRow) - XTitleRow.Start);
            }
        }

        return margins with { XTitleRise = rise, YTitleShift = x.IsShortened ? Math.Max(0, shift) : 0 };
    }

    /// <summary>Finds which axes need the same length for a unit.</summary>
    private sealed class UnitTies
    {
        // One entry for each horizontal axis, then one for each vertical axis. Panels that share an axis have the same entry.
        private readonly int[] _axes;

        // The width of each axis as a share of the widest one that it is tied to. A double holds a share even if it cannot hold the width.
        private readonly double[] _widths;

        private readonly int _count;

        public UnitTies(ImmutableArray<PreparedPanel> panels, GridShape shape)
        {
            _count = panels.Length;
            var axes = Enumerable.Range(0, 2 * _count).ToArray();
            Share(shape.Groups(shape.Sharing.X), 0);
            Share(shape.Groups(shape.Sharing.Y), _count);
            IsEmpty = true;
            var tied = new HashSet<int>();
            for (var i = 0; i < _count; i++)
            {
                if (panels[i] is { EqualUnits: true, X.Domain: not null, Y.Domain: not null })
                {
                    IsEmpty = false;
                    Merge(axes[_count + i], axes[i]);
                    tied.Add(i);
                }
            }

            // An axis without a tie keeps all of its space.
            var ends = tied.Select(i => axes[i]).ToHashSet();
            _axes = [.. axes.Select(axis => ends.Contains(axis) ? axis : -1)];
            var domains = panels.Select(panel => panel.X.Domain).Concat(panels.Select(panel => panel.Y.Domain))
                .Select(domain => domain is null ? ExactNumber.FromInteger(0) : domain.End - domain.Start).ToArray();
            _widths = new double[2 * _count];
            foreach (var group in Enumerable.Range(0, 2 * _count).Where(i => _axes[i] >= 0).GroupBy(i => _axes[i]))
            {
                var widest = group.Select(i => domains[i]).Aggregate((a, b) => a.CompareTo(b) >= 0 ? a : b);
                foreach (var i in group)
                {
                    _widths[i] = (domains[i] / widest).ToDouble();
                }
            }

            void Share(IEnumerable<IGrouping<int, int>> groups, int offset)
            {
                foreach (var group in groups)
                {
                    var first = group.First();
                    foreach (var i in group)
                    {
                        axes[offset + i] = offset + first;
                    }
                }
            }

            void Merge(int from, int to)
            {
                for (var i = 0; i < axes.Length; i++)
                {
                    axes[i] = axes[i] == from ? to : axes[i];
                }
            }
        }

        public bool IsEmpty { get; }

        /// <summary>Says whether equal units decide the length of an axis.</summary>
        public bool IsTied(int panel, bool vertical) => _axes[vertical ? _count + panel : panel] >= 0;

        /// <summary>Finds the length of a unit for each axis. It is infinite for an axis without a tie.</summary>
        public double[] FindUnits((FigureLayout Layout, Margins Margins)[] longest)
        {
            var least = new double[2 * _count];
            Array.Fill(least, double.PositiveInfinity);
            for (var i = 0; i < 2 * _count; i++)
            {
                if (_axes[i] >= 0)
                {
                    var margins = longest[i % _count].Margins;
                    least[_axes[i]] = Math.Min(least[_axes[i]], (i < _count ? margins.X : margins.Y).Length / _widths[i]);
                }
            }

            return [.. _axes.Select(axis => axis < 0 ? double.PositiveInfinity : least[axis])];
        }

        public AxisRequest Limit(int panel, double[] units)
        {
            return new(Most(panel), Most(_count + panel));

            double Most(int axis) => _axes[axis] < 0 ? double.PositiveInfinity : units[axis] * _widths[axis];
        }
    }
}
