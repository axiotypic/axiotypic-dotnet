// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Xml.Linq;
using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

/// <summary>Reads the SVG of a figure, and its title and description.</summary>
internal static class FigureText
{
    internal static string Title(Figure figure) => Read(figure, "title");

    internal static string Description(Figure figure) => Read(figure, "desc");

    internal static string Svg(Figure figure)
    {
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Gets each color of the marks with the dashes of their lines or the outline of their markers.</summary>
    /// <remarks>This leaves out everything in black, which is the axes and the letters.</remarks>
    internal static HashSet<string> Styles(Figure figure)
    {
        var root = XDocument.Parse(Svg(figure)).Root!;
        var name = root.Name.Namespace;
        var outlines = root.Descendants(name + "path").Where(path => path.Attribute("id") is not null)
            .ToDictionary(path => "#" + path.Attribute("id")!.Value, path => path.Attribute("d")!.Value, StringComparer.Ordinal);
        var lines = root.Descendants(name + "path").Where(path => path.Attribute("stroke") is not null)
            .Select(path => $"{path.Attribute("stroke")!.Value} dashes {path.Attribute("stroke-dasharray")?.Value ?? "none"}");
        var markers = root.Descendants(name + "g").SelectMany(group => group.Elements(name + "use")
            .Select(use => $"{group.Attribute("fill")?.Value} marker {outlines[use.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!.Value]}"));
        return [.. lines.Concat(markers).Where(style => !style.StartsWith("#000000", StringComparison.Ordinal))];
    }

    private static string Read(Figure figure, string name)
    {
        var root = XDocument.Parse(Svg(figure)).Root!;
        return root.Element(root.Name.Namespace + name)!.Value;
    }
}
