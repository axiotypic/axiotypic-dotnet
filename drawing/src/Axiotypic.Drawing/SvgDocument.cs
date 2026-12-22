// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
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
        var width = SvgNumber.Format(picture.Size.Width, SvgNumber.PositionDecimals(1));
        var height = SvgNumber.Format(picture.Size.Height, SvgNumber.PositionDecimals(1));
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

        if (options.Description is not null)
        {
            xml.WriteElementString("desc", Svg, options.Description);
        }

        WriteDefinitions();
        WriteMarks(picture);
        xml.WriteEndElement();
        xml.WriteWhitespace("\n");
    }

    private void WriteDefinitions()
    {
        if (plan.Symbols.Count == 0 && plan.Shared.Count == 0 && !plan.Clips.Any())
        {
            return;
        }

        xml.WriteStartElement("defs", Svg);
        foreach (var symbol in plan.Symbols)
        {
            xml.WriteStartElement("path", Svg);
            xml.WriteAttributeString("id", plan.IdOf(symbol));
            WriteShape(symbol, plan.DecimalsOf(symbol));
            xml.WriteEndElement();
        }

        foreach (var (area, decimals, id) in plan.Clips)
        {
            // A path keeps each edge in its place. The far edges of a rect element come from a sum, which rounds twice.
            xml.WriteStartElement("clipPath", Svg);
            xml.WriteAttributeString("id", id);
            xml.WriteStartElement("path", Svg);
            xml.WriteStartAttribute("d");
            Append('M', new(area.X, area.Y), decimals);
            Append('L', new(area.Right, area.Y), decimals);
            Append('L', new(area.Right, area.Bottom), decimals);
            Append('L', new(area.X, area.Bottom), decimals);
            Append('Z');
            EndNumbers();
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
        // Running out of stack would end the process. This throws an exception first.
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var scale = plan.ScaleOf(picture);
        var decimals = plan.DecimalsOf(picture);
        foreach (var command in picture.Commands)
        {
            switch (command)
            {
                case PictureCommand.Fill fill:
                    xml.WriteStartElement("path", Svg);
                    WriteShape(fill.Path, decimals);
                    WriteColor("fill", fill.Color);
                    xml.WriteEndElement();
                    break;
                case PictureCommand.Stroke stroke:
                    xml.WriteStartElement("path", Svg);
                    WriteShape(stroke.Path, decimals);
                    xml.WriteAttributeString("fill", "none");
                    WritePen(stroke.Pen, scale);
                    xml.WriteEndElement();
                    break;
                case PictureCommand.Symbols symbols:
                    WriteSymbols(symbols, scale);
                    break;
                case PictureCommand.Nested nested:
                    WriteNested(nested, scale);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown step {command.GetType().Name}.");
            }
        }
    }

    private void WriteSymbols(PictureCommand.Symbols symbols, double scale)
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
            WriteNumber("x", position.X, decimals);
            WriteNumber("y", position.Y, decimals);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private void WriteNested(PictureCommand.Nested nested, double scale)
    {
        var id = plan.IdOf(nested.Picture);
        xml.WriteStartElement(id is null ? "g" : "use", Svg);
        if (id is not null)
        {
            xml.WriteAttributeString("xlink", "href", XLink, $"#{id}");
        }

        // A clip on the same element as a transform is in the coordinates inside it, as the clip of a picture is.
        WriteTransform(nested.Transform, SvgNumber.TransformDecimals(scale, nested.Picture.InkBounds!.Value));
        if (nested.Clip is { } clip)
        {
            xml.WriteAttributeString("clip-path", $"url(#{plan.IdOf(clip, nested.Picture)})");
        }

        if (id is null)
        {
            WriteMarks(nested.Picture);
        }

        xml.WriteEndElement();
    }

    private void WriteTransform(Affine2D transform, int decimals)
    {
        double[] numbers =
            [transform.M11, transform.M12, transform.M21, transform.M22, transform.OffsetX, transform.OffsetY];

        // Compare the rounded text. A turn and its opposite can leave a factor one digit away from 1 on some platforms.
        var text = Array.ConvertAll(numbers, number => SvgNumber.Format(number, decimals)) switch
        {
            ["1", "0", "0", "1", "0", "0"] => null,
            ["1", "0", "0", "1", var x, var y] => $"translate({x} {y})",
            var all => $"matrix({string.Join(' ', all)})",
        };
        if (text is not null)
        {
            xml.WriteAttributeString("transform", text);
        }
    }

    private void WriteShape(Path2D path, int decimals)
    {
        xml.WriteStartAttribute("d");
        var points = path.Points;
        foreach (var command in path.Commands)
        {
            var (letter, count) = command switch
            {
                PathCommand.Move => ('M', 1),
                PathCommand.Line => ('L', 1),
                PathCommand.Quadratic => ('Q', 2),
                PathCommand.Cubic => ('C', 3),
                PathCommand.Close or _ => ('Z', 0),
            };
            if (count == 0)
            {
                Append(letter);
            }

            foreach (var point in points[..count])
            {
                Append(letter, point, decimals);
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
        var factorDecimals = SvgNumber.FactorDecimals(scale);
        WriteColor("stroke", pen.Color);
        WriteNumber("stroke-width", pen.Width, SvgNumber.PositionDecimals(scale));
        if (pen.Cap != LineCap.Butt)
        {
            xml.WriteAttributeString("stroke-linecap", pen.Cap == LineCap.Round ? "round" : "square");
        }

        if (pen.Join != LineJoin.Miter)
        {
            xml.WriteAttributeString("stroke-linejoin", pen.Join == LineJoin.Round ? "round" : "bevel");
        }
        else if (SvgNumber.Format(pen.MiterLimit, factorDecimals) is not "4" and var limit)
        {
            xml.WriteAttributeString("stroke-miterlimit", limit);
        }

        if (!pen.Dashes.IsEmpty)
        {
            WriteDashes(pen.Dashes, factorDecimals);
            if (SvgNumber.Format(pen.DashPhase, factorDecimals) is not "0" and var phase)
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

            Append(dashes[i], decimals);
        }

        EndNumbers();
    }

    private void WriteNumber(string name, double value, int decimals)
    {
        xml.WriteStartAttribute(name);
        Append(value, decimals);
        EndNumbers();
    }

    private void Append(char letter, PointD point, int decimals)
    {
        Append(letter);
        Append(point.X, decimals);
        Append(' ');
        Append(point.Y, decimals);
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
