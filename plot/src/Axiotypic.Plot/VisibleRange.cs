// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The part of an axis that a view shows, from 0 at the start of the prepared axis to 1 at its end.</summary>
/// <remarks>
/// A share is in proportion to the distance on the page, on every kind of axis. Panning and zooming therefore need no logarithm. The
/// limits are calculated from the prepared ones each time, so the rounding of one range does not carry over to the next.
/// </remarks>
internal readonly record struct VisibleRange(double Start, double End)
{
    // An end this close to that of the prepared axis, as a share of what is visible, is meant to be there.
    private const double Snap = 1e-9;

    public static VisibleRange Whole => new(0, 1);

    public double Length => End - Start;

    /// <summary>Moves the range, as far as the axis can go.</summary>
    /// <param name="distance">How far to move, as a share of the prepared axis.</param>
    /// <param name="reach">How far the axis can go.</param>
    public VisibleRange Pan(double distance, AxisReach reach) => Fit(Start + distance, Length, reach);

    /// <summary>Divides the length by a factor, and keeps one place where it is on the page.</summary>
    /// <param name="fixedShare">The place to keep, as a share of the prepared axis.</param>
    /// <param name="factor">How many times as large to draw everything.</param>
    /// <param name="reach">How far the axis can go.</param>
    public VisibleRange Zoom(double fixedShare, double factor, AxisReach reach)
    {
        var length = Math.Clamp(Length / factor, reach.Shortest, reach.Last - reach.First);
        return length == Length ? this : Fit(fixedShare - ((fixedShare - Start) / Length * length), length, reach);
    }

    private static VisibleRange Fit(double start, double length, AxisReach reach)
    {
        start = Math.Max(reach.First, Math.Min(start, reach.Last - length));
        var end = start + length;
        return new(Math.Abs(start) < Snap * length ? 0 : start, Math.Abs(end - 1) < Snap * length ? 1 : end);
    }
}

/// <summary>The part of both axes that a view shows in one panel.</summary>
internal readonly record struct PanelRange(VisibleRange X, VisibleRange Y)
{
    public static PanelRange Whole => new(VisibleRange.Whole, VisibleRange.Whole);
}

/// <summary>How far a view can pan and zoom an axis, in shares of the prepared axis.</summary>
/// <param name="First">The lowest start.</param>
/// <param name="Last">The highest end.</param>
/// <param name="Shortest">The shortest length.</param>
internal readonly record struct AxisReach(double First, double Last, double Shortest)
{
    // Far enough to look around the data, and near enough to find it again.
    private const double Beyond = 10;

    // A double still has nine digits for a position within so short a range, even at the far end of the reach.
    private const double Least = 1e-6;

    // Farther than any double from 1, and a small number for the arithmetic of a logarithmic axis.
    private const double MostDecades = 300;

    // The ticks need several instants to choose from.
    private const int LeastInstants = 1000;

    /// <summary>Finds how far an axis can go. It is null for an axis without limits and for one with categories, which stays whole.</summary>
    public static AxisReach? Find(PreparedScale scale)
    {
        if (scale.Domain is not { } domain || scale.Kind is ScaleKind.Category or ScaleKind.Ordinal)
        {
            return null;
        }

        var (first, last) = (-Beyond, 1 + Beyond);
        var none = ExactNumber.FromInteger(0);
        switch (scale.Kind)
        {
            case ScaleKind.Utc:
                var width = domain.End - domain.Start;
                return new(
                    Math.Max(first, none.ToShare(domain.Start, width)),
                    Math.Min(last, ExactNumber.FromInteger(DateTime.MaxValue.Ticks).ToShare(domain.Start, width)),
                    Math.Clamp(LeastInstants / width.ToDouble(), Least, 1));
            case ScaleKind.SquareRoot:
                return new(Math.Max(first, new NonlinearScale(domain, scale.Kind).Share(none)), last, Least);
            case ScaleKind.Log10:
                var beyond = Math.Min(Beyond, MostDecades / new NonlinearScale(domain, scale.Kind).Decades);
                return new(-beyond, 1 + beyond, Least);
            default:
                return new(first, last, Least);
        }
    }

    /// <summary>Returns the scale with the limits of a visible range, and the chosen ticks that are within them.</summary>
    public static PreparedScale Show(PreparedScale scale, VisibleRange range)
    {
        if (range == VisibleRange.Whole || scale.Domain is not { } whole)
        {
            return scale;
        }

        var nonlinear = scale.Kind is ScaleKind.Log10 or ScaleKind.SquareRoot ? new NonlinearScale(whole, scale.Kind) : null;
        var width = whole.End - whole.Start;
        var (start, end) = (At(range.Start), At(range.End));
        var (first, firstFromDouble) = Round(start, range.Start == 0, whole.StartFromDouble);
        var (last, lastFromDouble) = Round(end, range.End == 1, whole.EndFromDouble);
        var domain = new PreparedDomain(first, last) { StartFromDouble = firstFromDouble, EndFromDouble = lastFromDouble };
        // An axis without a number says nothing, so choose ticks when every chosen one is out of sight.
        var ticks = scale.TickRequest?.Project(domain, scale.Kind);
        var isOutOfSight = ticks is { IsEmpty: true } && !scale.TickRequest!.Entries.IsEmpty;
        return scale with
        {
            Domain = domain,
            RequestedTicks = isOutOfSight ? null : ticks,
            LiteralTickLabels = scale.LiteralTickLabels && !isOutOfSight,
        };

        ExactNumber At(double share)
        {
            var exact = ExactNumber.FromDouble(share);
            if (nonlinear is not null)
            {
                return nonlinear.Invert(exact);
            }

            var value = whole.Start + (exact * width);
            if (scale.Kind != ScaleKind.Utc)
            {
                return value;
            }

            // The reach is a rounded share, so its ends can be just outside the instants.
            var latest = ExactNumber.FromInteger(DateTime.MaxValue.Ticks);
            return value.Sign < 0 ? ExactNumber.FromInteger(0) : value.CompareTo(latest) > 0 ? latest : value;
        }

        // The limits are in the text for the reader, so keep their digits few. The error is too small to see.
        (ExactNumber Limit, bool FromDouble) Round(ExactNumber limit, bool isPrepared, bool fromDouble)
        {
            if (isPrepared || limit.IsZero || scale.Kind == ScaleKind.Utc)
            {
                return (limit, fromDouble);
            }

            var visible = end - start;
            if (scale.Kind == ScaleKind.SquareRoot && (limit / visible).CompareTo(ExactNumber.PowerOfTen(-15)) < 0)
            {
                // The start of the reach is a rounded share, so it can miss zero.
                return (ExactNumber.FromInteger(0), false);
            }

            return PreparedDomain.Round(limit, nonlinear is not null && limit.CompareTo(visible) < 0 ? limit : visible);
        }
    }
}
