// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

/// <summary>Reads the ticks and the grid lines of a page with one panel from its SVG file, which has three decimals.</summary>
internal static class AxisSvg
{
    public static XDocument Read(PlotLayout layout) => XDocument.Parse(SvgFile.Write(layout.Picture));

    public static XElement FindGrid(XDocument page) => Assert.Single(page.Descendants(), IsGrid);

    // Nothing else is a clipped group around one translucent path.
    public static bool IsGrid(XElement element) =>
        element.Attribute("clip-path") is not null && element.Elements().Count() == 1
        && element.Elements().Single().Attribute("stroke-opacity")?.Value == "0.165";

    public static PointD[][] Lines(PlotLayout layout)
    {
        var grid = Read(layout).Descendants().SingleOrDefault(IsGrid);
        return grid is null ? [] : [.. ReadPath(grid.Elements().Single())];
    }

    /// <summary>Reads the ends of the ticks that touch each axis.</summary>
    public static (double[] Vertical, double[] Horizontal) Ticks(PlotLayout layout)
    {
        var marks = Marks(layout);
        return ([.. marks.X.Select(mark => mark.Position)], [.. marks.Y.Select(mark => mark.Position)]);
    }

    /// <summary>Reads the position and the length of each tick of the two axes. A tick has a positive length outside the plot area.</summary>
    public static ((double Position, double Length)[] X, (double Position, double Length)[] Y) Marks(PlotLayout layout)
    {
        // The first three points are the two axes.
        var parts = ReadPath(Read(layout).Root!.Elements().First(
            element => element.Attribute("stroke") is not null && element.Attribute("stroke-width")?.Value == "1")).Skip(1).ToArray();
        return (
            [.. parts.Where(part => part[0].X == part[1].X).Select(part => (part[0].X, Math.Round(part[1].Y - part[0].Y, 3)))],
            [.. parts.Where(part => part[0].Y == part[1].Y).Select(part => (part[0].Y, Math.Round(part[0].X - part[1].X, 3)))]);
    }

    private static IEnumerable<PointD[]> ReadPath(XElement path) =>
        path.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries).Select(SvgFile.ReadPart);
}
