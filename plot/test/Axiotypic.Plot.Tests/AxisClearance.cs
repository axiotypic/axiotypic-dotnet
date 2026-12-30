// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;

namespace Axiotypic.Plot.Tests;

/// <summary>Reads where a figure draws its marks, to check that none of them touches an axis line.</summary>
/// <remarks>The tests of other packages compile this file too, so it reads only the SVG.</remarks>
internal static class AxisClearance
{
    // No marker reaches this far from its center at the default size.
    private const double Smallest = 5;

    /// <summary>Checks every point, end of a line and end of a cap in every panel.</summary>
    /// <remarks>A rule runs across the whole panel, so only its position on the other axis counts.</remarks>
    public static void Check(string svg)
    {
        var panels = 0;
        foreach (var frame in XDocument.Parse(svg).Descendants().Where(IsFrame))
        {
            panels++;
            var corners = Points((string)frame.Attribute("d")!)[0];
            var (left, top, right, bottom) = (corners[0].X, corners[0].Y, corners[2].X, corners[2].Y);
            var marks = Marks(frame);
            Assert.NotEmpty(marks);
            foreach (var mark in marks)
            {
                var isRow = mark.Length == 2 && mark[0] == (left, mark[0].Y) && mark[1] == (right, mark[0].Y);
                var isColumn = mark.Length == 2 && mark[0] == (mark[0].X, top) && mark[1] == (mark[0].X, bottom);
                foreach (var (x, y) in mark)
                {
                    Assert.True(isRow || (x - left >= Smallest && right - x >= Smallest), $"x = {x} is not clear of {left} and {right}.");
                    Assert.True(isColumn || (y - top >= Smallest && bottom - y >= Smallest), $"y = {y} is not clear of {top} and {bottom}.");
                }
            }
        }

        Assert.NotEqual(0, panels);
    }

    // The axis lines run down the left side and along the bottom. The ticks follow them in the same path.
    private static bool IsFrame(XElement element)
    {
        return element.Name.LocalName == "path" && (string?)element.Attribute("stroke") == "#000000"
            && Points((string)element.Attribute("d")!)[0] is [var first, var corner, var last]
            && first.X == corner.X && corner.Y == last.Y;
    }

    // Plot draws the marks straight after the axis lines, and then the text.
    private static (double X, double Y)[][] Marks(XElement frame)
    {
        var marks = frame.ElementsAfterSelf()
            .TakeWhile(element => element.Attribute("transform") is null && element.Elements().All(child => child.Name.LocalName != "title"));
        return
        [
            .. marks.SelectMany(mark => mark.Name.LocalName == "path"
                ? Points((string)mark.Attribute("d")!)
                : mark.Elements().Select(use => new[] { ((double)use.Attribute("x")!, (double)use.Attribute("y")!) })),
        ];
    }

    private static (double X, double Y)[][] Points(string path)
    {
        return
        [
            .. path.Split('M', StringSplitOptions.RemoveEmptyEntries).Select(part => part.Split('L').Select(point =>
            {
                var pair = point.Split(' ');
                Assert.Equal(2, pair.Length);
                return (double.Parse(pair[0], CultureInfo.InvariantCulture), double.Parse(pair[1], CultureInfo.InvariantCulture));
            }).ToArray()),
        ];
    }
}
