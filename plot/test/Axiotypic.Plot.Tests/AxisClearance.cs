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
    /// <param name="svg">The figure.</param>
    /// <param name="rules">
    /// The reference rules, by panel and place in the drawing order of its marks. Both count from zero. A rule must run across the whole
    /// panel, and only its position on the other axis is checked.
    /// </param>
    public static void Check(string svg, params (int Panel, int Mark)[] rules)
    {
        var panels = 0;
        var found = 0;
        foreach (var frame in XDocument.Parse(svg).Descendants().Where(IsFrame))
        {
            var corners = Points((string)frame.Attribute("d")!)[0];
            var (left, top, right, bottom) = (corners[0].X, corners[0].Y, corners[2].X, corners[2].Y);
            var marks = Marks(frame);
            Assert.NotEmpty(marks);
            for (var i = 0; i < marks.Length; i++)
            {
                var (isRow, isColumn) = (false, false);
                if (rules.Contains((panels, i)))
                {
                    found++;
                    var line = Assert.Single(marks[i]);
                    Assert.Equal(2, line.Length);
                    isRow = line[0] == (left, line[0].Y) && line[1] == (right, line[0].Y);
                    isColumn = line[0] == (line[0].X, top) && line[1] == (line[0].X, bottom);
                    Assert.True(isRow || isColumn, $"Mark {i} of panel {panels} does not run across the panel.");
                }

                foreach (var (x, y) in marks[i].SelectMany(line => line))
                {
                    Assert.True(isRow || (x - left >= Smallest && right - x >= Smallest), $"x = {x} is not clear of {left} and {right}.");
                    Assert.True(isColumn || (y - top >= Smallest && bottom - y >= Smallest), $"y = {y} is not clear of {top} and {bottom}.");
                }
            }

            panels++;
        }

        Assert.NotEqual(0, panels);
        Assert.Equal(rules.Length, found);
    }

    // The axis lines run down the left side and along the bottom. The ticks follow them in the same path.
    private static bool IsFrame(XElement element)
    {
        return element.Name.LocalName == "path" && (string?)element.Attribute("stroke") == "#000000"
            && Points((string)element.Attribute("d")!)[0] is [var first, var corner, var last]
            && first.X == corner.X && corner.Y == last.Y;
    }

    // Plot draws the marks straight after the axis lines, and then the text.
    private static (double X, double Y)[][][] Marks(XElement frame)
    {
        var marks = frame.ElementsAfterSelf()
            .TakeWhile(element => element.Attribute("transform") is null && element.Elements().All(child => child.Name.LocalName != "title"));
        return
        [
            .. marks.Select(mark => mark.Name.LocalName == "path"
                ? Points((string)mark.Attribute("d")!)
                : [.. mark.Elements().Select(use => new[] { ((double)use.Attribute("x")!, (double)use.Attribute("y")!) })]),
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
