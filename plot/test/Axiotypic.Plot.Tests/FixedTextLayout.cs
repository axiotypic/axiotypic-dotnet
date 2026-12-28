// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

/// <summary>Draws a figure without the outlines of its labels, for tests of where the marks are.</summary>
internal static class FixedTextLayout
{
    /// <summary>Draws a figure on a page of 1200 by 800 and checks that the layout has nothing to report.</summary>
    public static PlotLayout Create(PreparedFigure figure)
    {
        var layout = FigureLayout.Create(
            figure, new(1200, 800), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        Assert.Empty(diagnostics);
        Assert.NotNull(layout);
        return layout;
    }

    /// <summary>Checks a point that was read from an SVG file, which has three decimals.</summary>
    public static void CheckPoint(PointD expected, PointD actual)
    {
        Assert.Equal(expected.X, actual.X, 0.001);
        Assert.Equal(expected.Y, actual.Y, 0.001);
    }

    /// <summary>Checks a line that was read from an SVG file and should have one segment.</summary>
    public static void CheckSegment(PointD[] actual, PointD start, PointD end)
    {
        Assert.Equal(2, actual.Length);
        CheckPoint(start, actual[0]);
        CheckPoint(end, actual[1]);
    }
}
