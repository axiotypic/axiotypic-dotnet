// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

/// <summary>Reads the marks of the layers back from an SVG file.</summary>
/// <param name="Layers">Each layer that painted something, as <c>points</c> or <c>line</c>, in paint order.</param>
/// <param name="Colors">The color of each of those layers.</param>
/// <param name="Points">The centers of all points.</param>
/// <param name="Lines">The points of each part of every line.</param>
internal sealed record SvgFile(string[] Layers, string[] Colors, PointD[] Points, PointD[][] Lines)
{
    public static string Write(Picture picture)
    {
        using var stream = new MemoryStream();
        SvgWriter.Write(picture, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static SvgFile Read(Picture picture)
    {
        // The page and the axes come first, after the description of a file with text. Each text has a title.
        var layers = XDocument.Parse(Write(picture)).Root!.Elements()
            .Where(element => element.Name.LocalName is not ("defs" or "desc"))
            .Where(element => !element.Descendants().Any(inner => inner.Name.LocalName == "title"))
            .Skip(2).ToArray();
        var lines = layers.Where(IsLine).ToArray();
        return new(
            [.. layers.Select(layer => IsLine(layer) ? "line" : "points")],
            [.. layers.Select(layer => layer.Attribute(IsLine(layer) ? "stroke" : "fill")!.Value)],
            [.. layers.SelectMany(layer => layer.DescendantsAndSelf().Where(element => element.Name.LocalName == "use"))
                .Select(element => new PointD(Number(element.Attribute("x")?.Value ?? "0"), Number(element.Attribute("y")?.Value ?? "0")))],
            [.. lines.SelectMany(line => line.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries)).Select(ReadPart)]);
    }

    /// <summary>Reads where each text starts and whether it is turned, in paint order.</summary>
    public static (string Text, PointD Baseline, bool ReadsUpward)[] ReadTexts(Picture picture)
    {
        return
        [
            .. XDocument.Parse(Write(picture)).Descendants().Where(element => element.Name.LocalName == "title").Select(title =>
            {
                // A level text has a translation. A turned one has it in the matrix of the group around it.
                var group = title.Parent!;
                var isTurned = group.Attribute("transform") is null;
                var parts = (isTurned ? group.Parent! : group).Attribute("transform")!.Value.Split('(', ' ', ')');
                Assert.Equal(isTurned ? ["matrix", "0", "-1", "1", "0"] : ["translate"], parts[..^3]);
                return (title.Value, new PointD(Number(parts[^3]), Number(parts[^2])), isTurned);
            }),
        ];
    }

    private static bool IsLine(XElement element)
    {
        return element.Name.LocalName == "path";
    }

    private static PointD[] ReadPart(string part)
    {
        return [.. part.Split('L').Select(point => point.Split(' ')).Select(pair => new PointD(Number(pair[0]), Number(pair[1])))];
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }
}
