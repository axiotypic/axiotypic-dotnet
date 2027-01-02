// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Plot;

/// <summary>A figure written with the bundled font, and the text that it gives to a screen reader.</summary>
internal sealed class Svg
{
    private readonly byte[] _bytes;

    internal Svg(byte[] bytes)
    {
        _bytes = bytes;
        var root = XDocument.Load(new MemoryStream(bytes)).Root!;
        Title = root.Element(root.Name.Namespace + "title")!.Value;
        Description = root.Element(root.Name.Namespace + "desc")!.Value;

        // Every label is an outline from the bundled font, so a viewer needs no font.
        if (root.Descendants(root.Name.Namespace + "text").Any() || !root.Descendants(root.Name.Namespace + "path").Any())
        {
            throw new InvalidOperationException($"{Title}: expected outlines in place of text.");
        }
    }

    internal string Title { get; }

    /// <summary>The description of the figure, then the labels in the drawing.</summary>
    internal string Description { get; }

    /// <summary>Draws a figure at the size and in the style of the samples.</summary>
    internal static Svg Write(Figure figure, double width, double height)
    {
        using var output = new MemoryStream();
        figure.Layout(new SizeD(width, height), Figure.CreateDefaultTextStyle(14), CultureInfo.InvariantCulture).WriteSvg(output);
        return new Svg(output.ToArray());
    }

    internal void MustEqual(Svg other)
    {
        if (!_bytes.AsSpan().SequenceEqual(other._bytes))
        {
            throw new InvalidOperationException($"{Title}: two programs with the same seeds wrote different files.");
        }
    }

    internal void MustSay(string title, params IEnumerable<string> texts)
    {
        if (Title != title)
        {
            throw new InvalidOperationException($"Expected the title '{title}', found '{Title}'.");
        }

        foreach (var text in texts)
        {
            if (!Description.Contains(text, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{Title}: the description lacks '{text}'. It is: {Description}");
            }
        }
    }
}
