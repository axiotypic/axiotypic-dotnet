// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A proposed panel that holds one surface and three axes. It has no layers.</summary>
public sealed class SurfacePanel
{
    private SurfacePanel()
    {
    }

    public SurfacePanel WithX(Axis axis) => throw null!;

    public SurfacePanel WithY(Axis axis) => throw null!;

    public SurfacePanel WithZ(Axis axis) => throw null!;

    public SurfacePanel WithView(double turn, double elevation) => throw null!;

    public SurfacePanel WithFloorLines() => throw null!;

    public SurfacePanel WithFloorLines(double[] levels) => throw null!;

    public SurfacePanel WithColor(Rgba32 color) => throw null!;
}
