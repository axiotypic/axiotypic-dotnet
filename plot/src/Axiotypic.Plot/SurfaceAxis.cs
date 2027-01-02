// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>One axis of a surface, along an edge at the outline of its box.</summary>
internal sealed class SurfaceAxis
{
    // A direction this far from level or upright counts as slanted. A label beside a slanted edge starts or ends at its tick.
    private const double Slant = 0.2;

    private readonly BoxPoint _start;
    private readonly BoxPoint _end;
    private readonly SurfaceView _view;

    private SurfaceAxis(
        string channel, PreparedScale scale, BoxPoint start, BoxPoint end, SurfaceView view, TickWriter ticks, LabelRole tickRole,
        LabelRole titleRole)
    {
        Channel = channel;
        Scale = scale;
        Box = scale.Domain is { } domain ? SurfaceBox.Scale(domain, scale.Kind, scale.Reversed) : null;
        Title = string.IsNullOrWhiteSpace(scale.Title) ? null : scale.Title;
        Choices = ticks.ListAll(scale);
        (_start, _end, _view) = (start, end, view);
        (TickRole, TitleRole) = (tickRole, titleRole);

        var (from, to) = (view.See(start), view.See(end));
        var (right, down) = (to.Right - from.Right, to.Down - from.Down);
        Length = Math.Sqrt((right * right) + (down * down));
        Middle = view.See(BoxPoint.Between(start, end, 0.5));
        Outward = IsVertical ? new(from.Right < 0 ? -1 : 1, 0)
            // The floor is above its near edges, or to the left of one that points away.
            : down == 0 || Length == 0 ? new(0, 1)
            : right == 0 ? new(1, 0)
            : new(Math.Abs(down) / Length * (Middle.Right < 0 ? -1 : 1), Math.Abs(right) / Length);
    }

    /// <summary>Gets the corners of the box.</summary>
    public static ImmutableArray<BoxPoint> Corners { get; } =
    [
        .. from u in new[] { -BoxPoint.Limit, BoxPoint.Limit }
           from v in new[] { -BoxPoint.Limit, BoxPoint.Limit }
           from w in new[] { -BoxPoint.Limit, BoxPoint.Limit }
           select new BoxPoint(u, v, w),
    ];

    public string Channel { get; }

    public PreparedScale Scale { get; }

    /// <summary>Gets the scale that places the values in the box, or null when the axis has no limits.</summary>
    public PlotScale? Box { get; }

    /// <summary>Gets the title, or null when it is blank.</summary>
    public string? Title { get; }

    /// <summary>Gets the choices of ticks, from many to few.</summary>
    public ImmutableArray<ImmutableArray<Tick>> Choices { get; }

    /// <summary>Gets or sets which of the choices to use.</summary>
    public int Choice { get; set; }

    /// <summary>Gets the ticks of the present choice.</summary>
    public ImmutableArray<Tick> Ticks => Choices[Choice];

    public bool HasFewerTicks => Choice < Choices.Length - 1;

    public LabelRole TickRole { get; }

    public LabelRole TitleRole { get; }

    public bool IsVertical => TitleRole == LabelRole.ZTitle;

    /// <summary>Gets the length on the page in a box one unit wide.</summary>
    public double Length { get; }

    /// <summary>Gets the two ends of the edge.</summary>
    public (SeenPoint From, SeenPoint To) Ends => (_view.See(_start), _view.See(_end));

    /// <summary>Gets the middle of the axis.</summary>
    public SeenPoint Middle { get; }

    /// <summary>Gets the direction on the page straight out from the edge, one unit long.</summary>
    public VectorD Outward { get; }

    /// <summary>Makes the axes of x, y and z, in this order.</summary>
    public static SurfaceAxis[] Create(PreparedSurface surface, SurfaceView view, TickWriter ticks)
    {
        const double floor = -BoxPoint.Limit, top = BoxPoint.Limit;
        var (nearU, nearV) = (-view.FarU, -view.FarV);

        // The near edges of the floor meet at the nearest corner. Their other ends are at the left and the right of the outline, where
        // the upright edges have nothing beside them.
        var (endOfX, endOfY) = (new BoxPoint(view.FarU, nearV, floor), new BoxPoint(nearU, view.FarV, floor));
        var (flatX, flatY) = (Flatness(endOfX), Flatness(endOfY));
        var (left, right) = view.See(endOfX).Right < view.See(endOfY).Right ? (endOfX, endOfY) : (endOfY, endOfX);
        var foot = Math.Abs(flatX - flatY) <= 1e-9 ? left : flatX > flatY ? endOfX : endOfY;
        return
        [
            new("x", surface.X, new(-BoxPoint.Limit, nearV, floor), new(BoxPoint.Limit, nearV, floor), view, ticks, LabelRole.XTick, LabelRole.XTitle),
            new("y", surface.Y, new(nearU, -BoxPoint.Limit, floor), new(nearU, BoxPoint.Limit, floor), view, ticks, LabelRole.YTick, LabelRole.YTitle),
            new("z", surface.Z, foot, foot with { W = top }, view, ticks, LabelRole.ZTick, LabelRole.ZTitle),
        ];

        // Edges of equal length on the floor are flatter on the page when they reach farther across it, at any elevation.
        double Flatness(BoxPoint end) => Math.Abs(view.See(end).Right - view.See(new(nearU, nearV, floor)).Right);
    }

    public bool TakeFewerTicks()
    {
        if (!HasFewerTicks)
        {
            return false;
        }

        Choice++;
        return true;
    }

    /// <summary>Returns where a share of the axis is in the box, from −½ to ½.</summary>
    public double PositionOf(double share) => Box!.PositionAt(share);

    /// <summary>Returns the point of the axis at a share of its limits.</summary>
    public SeenPoint At(double share) => _view.See(BoxPoint.Between(_start, _end, PositionOf(share) + BoxPoint.Limit));

    /// <summary>Returns how far a text of some size reaches in the direction away from the edge.</summary>
    public double Reach(double width, double height) => (Math.Abs(Outward.X) * width) + (Math.Abs(Outward.Y) * height);

    /// <summary>Finds the middle of a text beyond a distance from the edge, measured straight out from a point on it.</summary>
    /// <remarks>
    /// Below a level edge the text is centered. Beside a slanted one it ends at the left or starts at the right, so that the texts of
    /// two edges that meet go separate ways.
    /// </remarks>
    public (double X, double Y) Beyond(double distance, double width, double height)
    {
        var (across, down) = (Math.Clamp(Outward.X / Slant, -1, 1), Math.Clamp(Outward.Y / Slant, -1, 1));

        // The nearest corner of a centered text can be closer than the distance. Move the text out by what is missing.
        var missing = Reach((1 - Math.Abs(across)) * width / 2, (1 - Math.Abs(down)) * height / 2);
        return (
            (Outward.X * (distance + missing)) + (across * width / 2),
            (Outward.Y * (distance + missing)) + (down * height / 2));
    }
}
