// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Writes the elements of one SVG file.</summary>
internal sealed class SvgDocument(XmlWriter xml, SvgPlan plan)
{
    private const string Svg = "http://www.w3.org/2000/svg";

    // SVG 2 also accepts a plain href. Older viewers know only this one, and newer ones still read it.
    private const string XLink = "http://www.w3.org/1999/xlink";

    // Long paths go to the XML writer in pieces, so no string holds a whole one.
    private readonly char[] _buffer = new char[8 * SvgNumber.MaximumLength];
    private int _length;

    internal void Write(Picture picture, SvgOptions options)
    {
        var width = PageLength(picture.Size.Width);
        var height = PageLength(picture.Size.Height);
        xml.WriteStartElement("svg", Svg);
        xml.WriteAttributeString("xmlns", Svg);
        xml.WriteAttributeString("xmlns", "xlink", null, XLink);
        xml.WriteAttributeString("width", width);
        xml.WriteAttributeString("height", height);
        xml.WriteAttributeString("viewBox", $"0 0 {width} {height}");
        if (options.Title is not null)
        {
            // This makes screen readers present the whole file as one image, named by its title.
            xml.WriteAttributeString("role", "img");
            xml.WriteElementString("title", Svg, options.Title);
        }

        WriteDescription(picture, options.Description);
        WriteDefinitions();
        WriteMarks(picture);
        xml.WriteEndElement();
        xml.WriteWhitespace("\n");

        static string PageLength(double value)
        {
            return SvgNumber.Format(value, SvgNumber.LengthDecimals(value, SvgNumber.PositionDecimals(1)));
        }
    }

    private void WriteDescription(Picture picture, string? description)
    {
        if (description is null && !plan.HasText)
        {
            return;
        }

        // Some viewers only read the page description. Send the distinct labels to it one at a time.
        xml.WriteStartElement("desc", Svg);
        if (description is not null)
        {
            xml.WriteString(description);
        }

        if (plan.HasText)
        {
            var separate = description is not null;
            foreach (var text in SvgPlan.TextsOf(picture).Select(ToXml).Distinct(StringComparer.Ordinal))
            {
                if (separate)
                {
                    xml.WriteString("\n");
                }

                xml.WriteString(text);
                separate = true;
            }
        }

        xml.WriteEndElement();
    }

    private void WriteDefinitions()
    {
        if (plan.Symbols.Count == 0 && plan.Clips.Count == 0 && plan.Shared.Count == 0)
        {
            return;
        }

        xml.WriteStartElement("defs", Svg);
        if (plan.HasText && plan.Shared.Count > 0)
        {
            // Chromium offers the titles in here to a screen reader, as well as those of each copy on the page.
            xml.WriteAttributeString("aria-hidden", "true");
        }

        foreach (var symbol in plan.Symbols)
        {
            xml.WriteStartElement("path", Svg);
            xml.WriteAttributeString("id", plan.IdOf(symbol));
            WriteShape(symbol, default, plan.ScaleOf(symbol), plan.IsOutlined(symbol));
            xml.WriteEndElement();
        }

        foreach (var (shape, id) in plan.Clips)
        {
            // A path keeps each edge in its place. The far edges of a rect element come from a sum, which rounds twice.
            xml.WriteStartElement("clipPath", Svg);
            xml.WriteAttributeString("id", id);
            xml.WriteStartElement("path", Svg);
            xml.WriteAttributeString("d", shape);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        foreach (var picture in plan.Shared)
        {
            xml.WriteStartElement("g", Svg);
            xml.WriteAttributeString("id", plan.IdOf(picture));
            WriteMarks(picture);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private void WriteMarks(Picture picture)
    {
        // The pictures that are not finished wait here, not on the stack of the thread. Deep nesting could otherwise
        // use up that stack and stop the writer halfway through a file.
        var open = new Stack<(Picture Picture, int Next, bool HasElement)>();
        open.Push((picture, 0, false));
        while (open.TryPop(out var place))
        {
            var (current, next, hasElement) = place;
            if (next < current.Commands.Length)
            {
                open.Push((current, next + 1, hasElement));
                if (current.Commands[next] is PictureCommand.Nested nested)
                {
                    WriteNested(nested, current, open);
                }
                else
                {
                    WriteMark(current.Commands[next], plan.OriginOf(current), plan.ScaleOf(current));
                }
            }
            else if (hasElement)
            {
                xml.WriteEndElement();
            }
        }
    }

    private void WriteNested(
        PictureCommand.Nested nested,
        Picture parent,
        Stack<(Picture Picture, int Next, bool HasElement)> open)
    {
        var id = plan.IdOf(nested.Picture);
        var transform = plan.TransformOf(nested, parent);
        var clip = plan.IdOfClip(nested);

        // A group with no attributes and no title changes nothing, and some viewers reject more than 255 elements inside
        // each other.
        var hasElement = id is not null || transform is not null || clip is not null || nested.Text is not null;
        if (hasElement)
        {
            xml.WriteStartElement(id is null ? "g" : "use", Svg);
        }

        if (id is not null)
        {
            xml.WriteAttributeString("xlink", "href", XLink, $"#{id}");
        }

        if (transform is not null)
        {
            xml.WriteAttributeString("transform", transform);
        }

        if (clip is not null)
        {
            // A clip on the same element as a transform is in the coordinates inside it, as the clip of a picture is.
            xml.WriteAttributeString("clip-path", $"url(#{clip})");
        }

        if (nested.Text is not null)
        {
            xml.WriteElementString("title", Svg, ToXml(nested.Text));
        }

        if (id is null)
        {
            open.Push((nested.Picture, 0, hasElement));
        }
        else
        {
            xml.WriteEndElement();
        }
    }

    /// <summary>Puts U+FFFD in place of each character that XML does not allow.</summary>
    /// <remarks>Text can hold a control character or half of a surrogate pair when its outlines show a box there.</remarks>
    private static string ToXml(string text)
    {
        char[]? characters = null;
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
            {
                continue;
            }

            if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                i++;
            }
            else
            {
                characters ??= text.ToCharArray();
                characters[i] = '\uFFFD';
            }
        }

        return characters is null ? text : new(characters);
    }

    private void WriteMark(PictureCommand command, PointD origin, double scale)
    {
        switch (command)
        {
            case PictureCommand.Fill fill:
                xml.WriteStartElement("path", Svg);
                WriteShape(fill.Path, origin, scale, isStroked: false);
                WriteColor("fill", fill.Color);
                xml.WriteEndElement();
                break;
            case PictureCommand.Stroke stroke:
                xml.WriteStartElement("path", Svg);
                WriteShape(stroke.Path, origin, scale, isStroked: true);
                xml.WriteAttributeString("fill", "none");
                WritePen(stroke.Pen, scale);
                xml.WriteEndElement();
                break;
            case PictureCommand.Symbols symbols:
                WriteSymbols(symbols, origin, scale);
                break;
            default:
                throw new InvalidOperationException($"Unknown step {command.GetType().Name}.");
        }
    }

    private void WriteSymbols(PictureCommand.Symbols symbols, PointD origin, double scale)
    {
        // The shape has no paint of its own, so each copy takes the paint of this group.
        xml.WriteStartElement("g", Svg);
        if (symbols.FillColor is { } color)
        {
            WriteColor("fill", color);
        }
        else
        {
            xml.WriteAttributeString("fill", "none");
        }

        if (symbols.Outline is { } outline)
        {
            WritePen(outline, scale);
        }

        var decimals = SvgNumber.PositionDecimals(scale);
        var reference = $"#{plan.IdOf(symbols.Symbol)}";
        foreach (var position in symbols.Positions)
        {
            xml.WriteStartElement("use", Svg);
            xml.WriteAttributeString("xlink", "href", XLink, reference);
            WriteNumber("x", position.X - origin.X, decimals);
            WriteNumber("y", position.Y - origin.Y, decimals);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private void WriteShape(Path2D path, PointD origin, double scale, bool isStroked)
    {
        // A pen turns with every segment, however short it is. A fill does not.
        var track = new SvgTrack(isStroked ? SvgNumber.Nearby(scale) : 0);
        var decimals = SvgNumber.PositionDecimals(isStroked ? Math.Max(scale, 0.1 / track.Shortest(path)) : scale);
        xml.WriteStartAttribute("d");
        var points = path.Points;
        foreach (var command in path.Commands)
        {
            var count = command.PointCount();
            var letter = command switch
            {
                PathCommand.Move => 'M',
                PathCommand.Line => 'L',
                PathCommand.Quadratic => 'Q',
                PathCommand.Cubic => 'C',
                PathCommand.Close => 'Z',
                _ => throw new InvalidOperationException($"Unknown path command {command}."),
            };
            if (count == 0)
            {
                Append(letter);
            }

            foreach (var point in points[..count])
            {
                var place = isStroked ? track.Next(point, command == PathCommand.Move) : point;
                Append(letter);
                Append(place.X - origin.X, decimals);
                Append(' ');
                Append(place.Y - origin.Y, decimals);
                letter = ' ';
            }

            points = points[count..];
        }

        EndNumbers();
        if (path.FillRule == FillRule.EvenOdd)
        {
            xml.WriteAttributeString("fill-rule", "evenodd");
        }
    }

    private void WriteColor(string name, Rgba32 color)
    {
        xml.WriteAttributeString(
            name,
            string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}"));
        if (color.A < byte.MaxValue)
        {
            // Three decimals are enough to tell all 256 values apart.
            WriteNumber($"{name}-opacity", color.A / 255.0, 3);
        }
    }

    private void WritePen(Pen pen, double scale)
    {
        WriteColor("stroke", pen.Color);
        WriteNumber("stroke-width", pen.Width, SvgNumber.LengthDecimals(pen.Width, SvgNumber.PositionDecimals(scale)));
        if (pen.Cap != LineCap.Butt)
        {
            xml.WriteAttributeString("stroke-linecap", pen.Cap == LineCap.Round ? "round" : "square");
        }

        if (pen.Join != LineJoin.Miter)
        {
            xml.WriteAttributeString("stroke-linejoin", pen.Join == LineJoin.Round ? "round" : "bevel");
        }
        else if (SvgNumber.FormatLimit(pen.MiterLimit) is not "4" and var limit)
        {
            xml.WriteAttributeString("stroke-miterlimit", limit);
        }

        if (!pen.Dashes.IsEmpty)
        {
            var decimals = SvgNumber.FactorDecimals(scale);
            WriteDashes(pen.Dashes, decimals);
            var phase = SvgNumber.Format(pen.DashPhase, SvgNumber.LengthDecimals(pen.DashPhase, decimals));
            if (phase != "0")
            {
                xml.WriteAttributeString("stroke-dashoffset", phase);
            }
        }
    }

    private void WriteDashes(ImmutableArray<double> dashes, int decimals)
    {
        // The pattern repeats along the path, and so does any error in it, so it gets the decimals of a factor.
        xml.WriteStartAttribute("stroke-dasharray");
        for (var i = 0; i < dashes.Length; i++)
        {
            if (i > 0)
            {
                Append(' ');
            }

            Append(dashes[i], SvgNumber.LengthDecimals(dashes[i], decimals));
        }

        EndNumbers();
    }

    private void WriteNumber(string name, double value, int decimals)
    {
        xml.WriteStartAttribute(name);
        Append(value, decimals);
        EndNumbers();
    }

    private void Append(double value, int decimals)
    {
        if (_buffer.Length - _length < SvgNumber.MaximumLength)
        {
            Flush();
        }

        _length += SvgNumber.Format(value, decimals, _buffer.AsSpan(_length));
    }

    private void Append(char character)
    {
        if (_length == _buffer.Length)
        {
            Flush();
        }

        _buffer[_length] = character;
        _length++;
    }

    private void EndNumbers()
    {
        Flush();
        xml.WriteEndAttribute();
    }

    private void Flush()
    {
        xml.WriteChars(_buffer, 0, _length);
        _length = 0;
    }
}
