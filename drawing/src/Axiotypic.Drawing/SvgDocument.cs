// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Writes the elements of one SVG file.</summary>
internal sealed class SvgDocument(XmlWriter xml, SvgPlan plan, char[] buffer, SvgOptions options)
{
    private const string Svg = "http://www.w3.org/2000/svg";

    // SVG 2 also accepts a plain href. Older viewers know only this one, and newer ones still read it.
    private const string XLink = "http://www.w3.org/1999/xlink";

    // Long paths go to the XML writer in pieces. Only the first _length characters belong to this piece.
    private int _length;

    internal void Write(Picture picture, Picture labels)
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

        WriteDescription(labels, ReferenceEquals(picture, labels), options.Description);
        WriteDefinitions();
        WriteMarks(picture);
        xml.WriteEndElement();
        xml.WriteWhitespace("\n");

        static string PageLength(double value)
        {
            return SvgNumber.Format(value, SvgNumber.LengthDecimals(value, SvgNumber.PositionDecimals(1)));
        }
    }

    private void WriteDescription(Picture labels, bool isComplete, string? description)
    {
        List<string> texts = plan.HasText || !isComplete
            ? [.. SvgPlan.TextsOf(labels).Select(SvgText.ToXml).Distinct(StringComparer.Ordinal)]
            : [];
        if (description is null && texts.Count == 0)
        {
            return;
        }

        // Some viewers only read the page description. Send the distinct labels to it one at a time.
        xml.WriteStartElement("desc", Svg);
        if (description is not null)
        {
            xml.WriteString(description);
        }

        var separate = description is not null;
        foreach (var text in texts)
        {
            if (separate)
            {
                xml.WriteString("\n");
            }

            xml.WriteString(text);
            separate = true;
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
            WriteId(plan.IdOf(symbol));
            WriteShape(symbol, default, plan.ScaleOf(symbol), plan.IsOutlined(symbol));
            xml.WriteEndElement();
        }

        foreach (var (shape, id) in plan.Clips)
        {
            // A path keeps each edge in its place. The far edges of a rect element come from a sum, which rounds twice.
            xml.WriteStartElement("clipPath", Svg);
            WriteId(id);
            xml.WriteStartElement("path", Svg);
            xml.WriteAttributeString("d", shape);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        foreach (var picture in plan.Shared)
        {
            xml.WriteStartElement("g", Svg);
            WriteId(plan.IdOf(picture)!);
            WriteMarks(picture);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private void WriteId(string id)
    {
        xml.WriteStartAttribute("id");
        WriteName(id);
        xml.WriteEndAttribute();
    }

    private void WriteReference(string id)
    {
        xml.WriteStartAttribute("xlink", "href", XLink);
        xml.WriteString("#");
        WriteName(id);
        xml.WriteEndAttribute();
    }

    private void WriteName(string id)
    {
        // Stream the prefix separately so the plan never stores a copy per definition.
        if (options.IdPrefix is { Length: > 0 } prefix)
        {
            xml.WriteString(prefix);
        }

        xml.WriteString(id);
    }

    private void WriteMarks(Picture picture)
    {
        // Save a position only when descending into a picture. Marks and references can stay in the same loop.
        // An explicit stack keeps deep nesting from using up the stack of the thread.
        var open = new Stack<(Picture Picture, int Next, bool HasElement)>();
        var place = (Picture: picture, Next: 0, HasElement: false);
        do
        {
            var (current, next, hasElement) = place;
            var origin = plan.OriginOf(current);
            var scale = plan.ScaleOf(current);
            for (; next < current.Commands.Length; next++)
            {
                var command = current.Commands[next];
                if (command is not PictureCommand.Nested nested)
                {
                    WriteMark(command, origin, scale);
                    continue;
                }

                var id = plan.IdOf(nested.Picture);
                var childHasElement = StartNested(nested, current, id);
                if (id is null)
                {
                    open.Push((current, next + 1, hasElement));
                    open.Push((nested.Picture, 0, childHasElement));
                    break;
                }

                xml.WriteEndElement();
            }

            if (hasElement && next == current.Commands.Length)
            {
                xml.WriteEndElement();
            }
        }
        while (open.TryPop(out place));
    }

    private bool StartNested(PictureCommand.Nested nested, Picture parent, string? id)
    {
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
            WriteReference(id);
        }

        if (transform is not null)
        {
            xml.WriteAttributeString("transform", transform);
        }

        if (clip is not null)
        {
            // A clip on the same element as a transform is in the coordinates inside it, as the clip of a picture is.
            xml.WriteStartAttribute("clip-path");
            xml.WriteString("url(#");
            WriteName(clip);
            xml.WriteString(")");
            xml.WriteEndAttribute();
        }

        if (nested.Text is not null)
        {
            xml.WriteElementString("title", Svg, SvgText.ToXml(nested.Text));
        }

        return hasElement;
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
            case PictureCommand.Image image:
                WriteImage(image, origin, scale);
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
        var id = plan.IdOf(symbols.Symbol);
        foreach (var position in symbols.Positions)
        {
            xml.WriteStartElement("use", Svg);
            WriteReference(id);
            WriteNumber("x", position.X - origin.X, decimals);
            WriteNumber("y", position.Y - origin.Y, decimals);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private void WriteImage(PictureCommand.Image image, PointD origin, double scale)
    {
        // The edges lie between pixels of the page. Three more decimals than a mark needs keep them there, so that a
        // viewer need not blend neighboring pixels.
        var decimals = SvgNumber.PositionDecimals(scale) + 3;
        xml.WriteStartElement("image", Svg);
        WriteNumber("x", image.Area.X - origin.X, decimals);
        WriteNumber("y", image.Area.Y - origin.Y, decimals);
        WriteNumber("width", image.Area.Width, SvgNumber.LengthDecimals(image.Area.Width, decimals));
        WriteNumber("height", image.Area.Height, SvgNumber.LengthDecimals(image.Area.Height, decimals));

        // Rounding the two lengths can change their ratio. The image has to fill the rectangle all the same.
        xml.WriteAttributeString("preserveAspectRatio", "none");
        xml.WriteStartAttribute("xlink", "href", XLink);
        xml.WriteString("data:image/png;base64,");
        xml.WriteBase64(image.Png.Array!, image.Png.Offset, image.Png.Count);
        xml.WriteEndAttribute();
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
        if (buffer.Length - _length < SvgNumber.MaximumLength)
        {
            Flush();
        }

        _length += SvgNumber.Format(value, decimals, buffer.AsSpan(_length));
    }

    private void Append(char character)
    {
        if (_length == buffer.Length)
        {
            Flush();
        }

        buffer[_length] = character;
        _length++;
    }

    private void EndNumbers()
    {
        Flush();
        xml.WriteEndAttribute();
    }

    private void Flush()
    {
        xml.WriteChars(buffer, 0, _length);
        _length = 0;
    }
}
