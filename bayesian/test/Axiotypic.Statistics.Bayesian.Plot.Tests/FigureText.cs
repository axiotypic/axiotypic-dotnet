// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

/// <summary>Reads the title and the description that a figure writes to its SVG.</summary>
internal static class FigureText
{
    internal static string Title(Figure figure) => Read(figure, "title");

    internal static string Description(Figure figure) => Read(figure, "desc");

    private static string Read(Figure figure, string name)
    {
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        stream.Position = 0;
        var root = XDocument.Load(stream).Root!;
        return root.Element(root.Name.Namespace + name)!.Value;
    }
}
