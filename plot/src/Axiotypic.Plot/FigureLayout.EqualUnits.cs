// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <remarks>
/// <para>
/// <b>Equal units.</b> Only the lengths of the axes change, never their limits. Find the longest axes, shorten one of them, choose
/// its ticks again and repeat if the new labels leave less room. If that does not end with labels that fit, start again and choose the
/// ticks that allow the longest unit. A lower limit then rules out ticks and never adds any, so this finds the longest unit that fits.
/// </para>
/// <para>
/// Panels that share an axis need the same length for it. Equal units tie the two axes of a panel together. So all axes that are tied
/// to each other get one length for a unit, and the axis with the least room sets it. Every other axis only gets shorter, so the two
/// requests never conflict.
/// </para>
/// </remarks>
internal sealed partial class FigureLayout
{
    // The lengths settle in a few passes. This stops the search even if rounding keeps changing them.
    private const int MaxUnitPasses = 50;

    /// <summary>Limits the axes of a panel, for a second look at its margins.</summary>
    /// <param name="MostX">The greatest length of the horizontal axis.</param>
    /// <param name="MostY">The greatest length of the vertical axis.</param>
    /// <param name="X">The ticks to keep, or null to choose them for the length.</param>
    /// <param name="Y">The ticks to keep, or null to choose them for the length.</param>
    private sealed record AxisRequest(double MostX, double MostY, ImmutableArray<Tick>? X = null, ImmutableArray<Tick>? Y = null)
    {
        /// <summary>Gets the number of units on the horizontal axis, in any scale, or zero if its length has no tie.</summary>
        public double UnitsX { get; init; }

        /// <summary>Gets the number of units on the vertical axis, in the same scale, or zero if its length has no tie.</summary>
        public double UnitsY { get; init; }

        /// <summary>Gets whether to choose the ticks that allow the longest unit, and not as many ticks as usual.</summary>
        public bool Lengthen { get; init; }

        public bool HasTie => UnitsX > 0 || UnitsY > 0;
    }

    /// <summary>Chooses the margins of a panel that shares no axis.</summary>
    private Margins ChooseOwnMargins()
    {
        return _panel.EqualUnits
            ? EqualizeUnits([_panel], GridShape.Single, Choose)[0].Margins
            : ChooseMargins();

        (FigureLayout Layout, Margins Margins)[] Choose(AxisRequest[]? requests)
        {
            LengthenUnits([0], [this], null, requests, vertical: true);
            LengthenUnits([0], [this], null, requests, vertical: false);
            return [(this, ChooseMargins(request: requests?[0]))];
        }
    }

    /// <summary>Chooses the ticks of one axis, which the panels of a group can share, so that a unit can be as long as possible.</summary>
    /// <remarks>
    /// It changes the requests of the group, unless they keep the usual choice. The vertical axes come first, because their labels
    /// take room from the horizontal ones. Without ticks that fit, it leaves the usual choice, which then reports the fault.
    /// </remarks>
    private static void LengthenUnits(
        ReadOnlySpan<int> group, FigureLayout[] layouts, SharedSpace[]? spaces, AxisRequest[]? requests, bool vertical)
    {
        if (requests is null || !requests[group[0]].Lengthen)
        {
            return;
        }

        var first = layouts[group[0]];
        ImmutableArray<Tick>? best = null;
        var longest = double.NegativeInfinity;
        var tied = false;
        foreach (var ticks in first.ListSteps(vertical ? first._panel.Y : first._panel.X))
        {
            var unit = double.PositiveInfinity;
            foreach (var i in group)
            {
                tied |= requests[i].HasTie;
                unit = Math.Min(unit, layouts[i].FindUnit(spaces?[i], requests[i], ticks, vertical));
            }

            if (unit > longest)
            {
                (best, longest) = (ticks, unit);
            }
        }

        if (tied && best is not null)
        {
            foreach (var i in group)
            {
                requests[i] = vertical ? requests[i] with { Y = best } : requests[i] with { X = best };
            }
        }
    }

    /// <summary>Finds the longest unit that some ticks allow, or negative infinity if their labels do not fit within the limit.</summary>
    private double FindUnit(SharedSpace? space, AxisRequest request, ImmutableArray<Tick> ticks, bool vertical)
    {
        // The horizontal labels do not matter yet when the vertical axis chooses. They take no room from it.
        var free = new AxisRequest(double.PositiveInfinity, double.PositiveInfinity, vertical ? [] : ticks, vertical ? ticks : request.Y);
        var margins = ChooseMargins(space, free);
        var (x, y) = (margins.X, margins.Y);
        var (axis, most) = vertical ? (y, request.MostY) : (x, request.MostX);
        return Math.Min(axis.Length, most) + Slack >= axis.Room
            ? Math.Min(Unit(x, request.UnitsX), Unit(y, request.UnitsY))
            : double.NegativeInfinity;

        static double Unit(AxisFit axis, double units) => units > 0 ? axis.Length / units : double.PositiveInfinity;
    }

    /// <summary>Lists the automatic ticks to try on a short axis, from many to few, or none if the ticks cannot change.</summary>
    private ImmutableArray<Tick>[] ListSteps(PreparedScale scale)
    {
        return scale is { Domain: { } domain, RequestedTicks: null, Categories.IsEmpty: true } ? [.. _ticks.ListSparse(domain, scale).Reverse()] : [];
    }

    private static (FigureLayout Layout, Margins Margins)[] AlignUnits(
        PreparedFigure figure, SizeD size, TextMeasurer text, LegendRequest legend, CancellationToken cancellationToken)
    {
        var edges = SharedEdges(figure);
        return EqualizeUnits(figure.Panels, figure.Shape, requests => Align(figure, size, text, legend, edges, requests, cancellationToken));
    }

    private static (FigureLayout Layout, Margins Margins)[] EqualizeUnits(
        ImmutableArray<PreparedPanel> panels, GridShape shape, Func<AxisRequest[]?, (FigureLayout Layout, Margins Margins)[]> choose)
    {
        var chosen = choose(null);
        // If the labels do not fit on the longest axes, equal units are not the cause.
        if (!panels.Any(NeedsEqualUnits) || !chosen.All(item => item.Margins.Fits))
        {
            return chosen;
        }

        var ties = new UnitTies(panels, shape);
        var usual = Search(chosen, lengthen: false);
        if (usual.All(item => item.Margins.Fits))
        {
            return usual;
        }

        // The labels of one axis change the room for the other, so ticks that suit each axis alone can fail together.
        var longer = Search(choose([.. panels.Select((_, i) => ties.Limit(i, null) with { Lengthen = true })]), lengthen: true);
        return longer.All(item => item.Margins.Fits) ? longer : usual;

        (FigureLayout Layout, Margins Margins)[] Search(ReadOnlySpan<(FigureLayout Layout, Margins Margins)> longest, bool lengthen)
        {
            var limits = ties.FindUnits(longest);
            for (var pass = 1; ; pass++)
            {
                // Choose ticks for the shorter axes. Their labels can leave more or less room, so measure the space again.
                var ticks = choose([.. panels.Select((_, i) => ties.Limit(i, limits) with { Lengthen = lengthen })]);
                var settled = Settle(ticks, out var units);

                // A limit never rises. With several groups of axes, one could otherwise fall while another rises, again and again. Each
                // choice of ticks gives one length for a unit, and there are few choices, so the limits soon stop falling.
                var next = units.Zip(limits, Math.Min).ToArray();
                if (settled.All(item => item.Margins.Fits) || pass == MaxUnitPasses || !next.Zip(limits).Any(pair => pair.First < pair.Second))
                {
                    return settled;
                }

                limits = next;
            }
        }

        // Finds the longest axes with some ticks, then shortens them without another choice of ticks.
        (FigureLayout Layout, Margins Margins)[] Settle((FigureLayout Layout, Margins Margins)[] ticks, out double[] units)
        {
            var longest = choose([.. ticks.Select(item => Keep(new(double.PositiveInfinity, double.PositiveInfinity), item.Margins))]);
            var found = ties.FindUnits(longest);
            var settled = choose([.. ticks.Select((item, i) => Keep(ties.Limit(i, found), item.Margins))]);
            units = found;
            return [.. settled.Select((item, i) => (item.Layout, item.Layout.MoveTitles(item.Margins, longest[i].Margins)))];
        }

        static AxisRequest Keep(AxisRequest request, Margins margins) => request with { X = margins.X.Ticks, Y = margins.Y.Ticks };
    }

    /// <summary>Moves the titles of shortened axes toward the plot area, as far as the tick labels let them.</summary>
    private Margins MoveTitles(Margins margins, Margins longest)
    {
        var (x, y) = (margins.X, margins.Y);
        var bottom = _size.Height - Padding - BottomStrip(margins.Names);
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

    private static bool NeedsEqualUnits(PreparedPanel panel) =>
        panel is { EqualUnits: true, X.Domain: not null, Y.Domain: not null };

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
            var tied = new bool[axes.Length];
            for (var i = 0; i < _count; i++)
            {
                if (NeedsEqualUnits(panels[i]))
                {
                    var root = Root(i);
                    axes[Root(_count + i)] = root;
                    tied[root] = true;
                }
            }

            // An axis without a tie keeps all of its space.
            _axes = [.. Enumerable.Range(0, axes.Length).Select(Root).Select(axis => tied[axis] ? axis : -1)];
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

            // Link whole groups by their roots. Shorten the path on each visit so that a chain of
            // panels with equal units does not need a scan of all the axes for each panel.
            int Root(int axis)
            {
                while (axes[axis] != axis)
                {
                    axes[axis] = axes[axes[axis]];
                    axis = axes[axis];
                }

                return axis;
            }
        }

        /// <summary>Finds the length of a unit for each axis. It is infinite for an axis without a tie.</summary>
        public double[] FindUnits(ReadOnlySpan<(FigureLayout Layout, Margins Margins)> longest)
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

        /// <summary>Limits the axes of a panel to the length that a unit gives them, or leaves them free without such a length.</summary>
        public AxisRequest Limit(int panel, double[]? units)
        {
            return new(Most(panel), Most(_count + panel)) { UnitsX = Units(panel), UnitsY = Units(_count + panel) };

            double Most(int axis) => units is null || _axes[axis] < 0 ? double.PositiveInfinity : units[axis] * _widths[axis];

            double Units(int axis) => _axes[axis] < 0 ? 0 : _widths[axis];
        }
    }
}
