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

    private static string Read(Figure figure, string name)
    {
        var root = XDocument.Parse(Svg(figure)).Root!;
        return root.Element(root.Name.Namespace + name)!.Value;
    }
}
