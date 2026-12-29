// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

/// <summary>A line of text in a drawing. The tests read it from the SVG file, so it shows what a reader sees.</summary>
internal sealed partial record DrawnText(string Text, double Size, RectD Ink)
{
    private const int UnitsPerEm = 2048; // The design units of DejaVu Sans.
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";

    /// <summary>Gives each line in the order that it is painted.</summary>
    internal static DrawnText[] Read(DiagramLayout view) => [.. Load(view).Elements(s_svg + "g").Select(group =>
    {
        // The outer group moves to the start of the baseline. The inner one scales from the units of the font.
        double[] start = Numbers((string)group.Attribute("transform")!);
        double size = Numbers((string)group.Element(s_svg + "g")!.Attribute("transform")!)[0] * UnitsPerEm;
        string text = group.Element(s_svg + "title")!.Value;
        var ink = TextLayout.SingleLine(text, new TextStyle(DejaVuSans.Regular, size)).InkBounds.GetValueOrDefault();
        return new DrawnText(text, size, new(start[0] + ink.Left, start[1] + ink.Top, ink.Right - ink.Left, ink.Bottom - ink.Top));
    })];

    /// <summary>Gives the corners of each filled triangle.</summary>
    internal static PointD[][] Triangles(DiagramLayout view) => [.. Load(view).Elements(s_svg + "path")
        .Where(path => (string?)path.Attribute("fill") != "none")
        .Select(path => Numbers((string)path.Attribute("d")!))
        .Where(numbers => numbers.Length == 6)
        .Select(numbers => new PointD[] { new(numbers[0], numbers[1]), new(numbers[2], numbers[3]), new(numbers[4], numbers[5]) })];

    private static XElement Load(DiagramLayout view)
    {
        using var stream = new MemoryStream(DiagramTests.Svg(view));
        return XElement.Load(stream);
    }

    private static double[] Numbers(string text) =>
        [.. Number.Matches(text).Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture))];

    [GeneratedRegex(@"-?\d+(\.\d+)?(e-?\d+)?")]
    private static partial Regex Number { get; }
}
