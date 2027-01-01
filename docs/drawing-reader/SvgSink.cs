// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using Axiotypic.Drawing;

namespace Axiotypic.DrawingReader;

/// <summary>Writes a picture as SVG with only the public API of Drawing, to show that a sink gets everything it needs.</summary>
/// <remarks>
/// It must give the same bytes as <see cref="SvgWriter"/>. It shares the source of that writer's number format, and it
/// refuses the pictures far from their origin that the writer moves.
/// </remarks>
internal sealed class SvgSink : PictureSink
{
    private const string Svg = "http://www.w3.org/2000/svg";
    private const string XLink = "http://www.w3.org/1999/xlink";

    private readonly XmlWriter _xml;
    private readonly SvgPlan _plan;
    private readonly string? _idPrefix;
    private readonly Stack<(Picture Picture, bool HasElement)> _open = new();

    private SvgSink(XmlWriter xml, SvgPlan plan, string? idPrefix)
    {
        _xml = xml;
        _plan = plan;
        _idPrefix = idPrefix;
    }

    private double Scale => _plan.ScaleOf(_open.Peek().Picture);

    public static void Write(Picture picture, Stream stream, SvgOptions options)
    {
        var plan = new SvgPlan(picture);
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = plan.Depth <= 64,
            NewLineChars = "\n",
        };
        using var xml = XmlWriter.Create(stream, settings);
        new SvgSink(xml, plan, options.IdPrefix).WriteDocument(picture, options);
    }

    public override void FillPath(Path2D path, Rgba32 color)
    {
        _xml.WriteStartElement("path", Svg);
        WriteShape(path, Scale, isStroked: false);
        WriteColor("fill", color);
        _xml.WriteEndElement();
    }

    public override void DrawPath(Path2D path, Pen pen)
    {
        _xml.WriteStartElement("path", Svg);
        WriteShape(path, Scale, isStroked: true);
        _xml.WriteAttributeString("fill", "none");
        WritePen(pen);
        _xml.WriteEndElement();
    }

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
    {
        _xml.WriteStartElement("g", Svg);
        if (fill is { } color)
        {
            WriteColor("fill", color);
        }
        else
        {
            _xml.WriteAttributeString("fill", "none");
        }

        if (outline is not null)
        {
            WritePen(outline);
        }

        var decimals = SvgNumber.PositionDecimals(Scale);
        foreach (var position in positions)
        {
            _xml.WriteStartElement("use", Svg);
            _xml.WriteAttributeString("xlink", "href", XLink, $"#{_idPrefix}{_plan.Symbols[symbol].Id}");
            _xml.WriteAttributeString("x", SvgNumber.Format(position.X, decimals));
            _xml.WriteAttributeString("y", SvgNumber.Format(position.Y, decimals));
            _xml.WriteEndElement();
        }

        _xml.WriteEndElement();
    }

    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => Begin(picture, transform, clip, null);

    public override bool BeginText(string text, Picture outlines, PointD baseline) =>
        Begin(outlines, Affine2D.CreateTranslation(baseline.X, baseline.Y), null, text);

    public override void EndPicture()
    {
        if (_open.Pop().HasElement)
        {
            _xml.WriteEndElement();
        }
    }

    private bool Begin(Picture picture, Affine2D transform, RectD? clip, string? text)
    {
        var id = _plan.IdOf(picture);
        var move = _plan.TransformOf(picture, transform, _open.Peek().Picture);
        var hasElement = id is not null || move is not null || clip is not null || text is not null;
        if (hasElement)
        {
            _xml.WriteStartElement(id is null ? "g" : "use", Svg);
        }

        if (id is not null)
        {
            _xml.WriteAttributeString("xlink", "href", XLink, $"#{_idPrefix}{id}");
        }

        if (move is not null)
        {
            _xml.WriteAttributeString("transform", move);
        }

        if (clip is { } area)
        {
            _xml.WriteAttributeString("clip-path", $"url(#{_idPrefix}{_plan.Clips[_plan.ShapeOf(picture, area)]})");
        }

        if (text is not null)
        {
            _xml.WriteElementString("title", Svg, SvgText.ToXml(text));
        }

        if (id is not null)
        {
            // The definition holds the marks, so do not look into this copy.
            _xml.WriteEndElement();
            return false;
        }

        _open.Push((picture, hasElement));
        return true;
    }

    private void WriteDocument(Picture picture, SvgOptions options)
    {
        var (width, height) = (PageLength(picture.Size.Width), PageLength(picture.Size.Height));
        _xml.WriteStartElement("svg", Svg);
        _xml.WriteAttributeString("xmlns", Svg);
        _xml.WriteAttributeString("xmlns", "xlink", null, XLink);
        _xml.WriteAttributeString("width", width);
        _xml.WriteAttributeString("height", height);
        _xml.WriteAttributeString("viewBox", $"0 0 {width} {height}");
        if (options.Title is not null)
        {
            _xml.WriteAttributeString("role", "img");
            _xml.WriteElementString("title", Svg, options.Title);
        }

        var texts = TextSink.TextsOf(picture).Select(SvgText.ToXml).Distinct(StringComparer.Ordinal);
        string[] description = [.. options.Description is { } own ? [own] : Array.Empty<string>(), .. texts];
        if (description.Length > 0)
        {
            _xml.WriteElementString("desc", Svg, string.Join('\n', description));
        }

        WriteDefinitions();
        WriteMarks(picture);
        _xml.WriteEndElement();
        _xml.WriteWhitespace("\n");

        static string PageLength(double value) =>
            SvgNumber.Format(value, SvgNumber.LengthDecimals(value, SvgNumber.PositionDecimals(1)));
    }

    private void WriteDefinitions()
    {
        if (_plan.Symbols.Count == 0 && _plan.Clips.Count == 0 && _plan.Shared.Count == 0)
        {
            return;
        }

        _xml.WriteStartElement("defs", Svg);
        if (_plan.HasText && _plan.Shared.Count > 0)
        {
            _xml.WriteAttributeString("aria-hidden", "true");
        }

        foreach (var (symbol, use) in _plan.Symbols)
        {
            _xml.WriteStartElement("path", Svg);
            WriteId(use.Id);
            WriteShape(symbol, use.Scale, use.IsOutlined);
            _xml.WriteEndElement();
        }

        foreach (var (shape, id) in _plan.Clips)
        {
            _xml.WriteStartElement("clipPath", Svg);
            WriteId(id);
            _xml.WriteStartElement("path", Svg);
            _xml.WriteAttributeString("d", shape);
            _xml.WriteEndElement();
            _xml.WriteEndElement();
        }

        foreach (var picture in _plan.Shared)
        {
            _xml.WriteStartElement("g", Svg);
            WriteId(_plan.IdOf(picture));
            WriteMarks(picture);
            _xml.WriteEndElement();
        }

        _xml.WriteEndElement();
    }

    private void WriteId(string? id) => _xml.WriteAttributeString("id", $"{_idPrefix}{id}");

    private void WriteMarks(Picture picture)
    {
        _open.Push((picture, false));
        picture.Replay(this);
        _ = _open.Pop();
    }

    private void WriteShape(Path2D path, double scale, bool isStroked)
    {
        var track = new SvgTrack(isStroked ? SvgNumber.Nearby(scale) : 0);
        var decimals = SvgNumber.PositionDecimals(isStroked ? Math.Max(scale, 0.1 / track.Shortest(path)) : scale);
        var data = new StringBuilder();
        var points = path.Points;
        foreach (var command in path.Commands)
        {
            var count = command.PointCount();
            _ = data.Append("MLQCZ"[(int)command]);
            for (var i = 0; i < count; i++)
            {
                var point = isStroked ? track.Next(points[i], command == PathCommand.Move) : points[i];
                _ = data.Append(i == 0 ? "" : " ")
                    .Append(SvgNumber.Format(point.X, decimals)).Append(' ').Append(SvgNumber.Format(point.Y, decimals));
            }

            points = points[count..];
        }

        _xml.WriteAttributeString("d", data.ToString());
        if (path.FillRule == FillRule.EvenOdd)
        {
            _xml.WriteAttributeString("fill-rule", "evenodd");
        }
    }

    private void WriteColor(string name, Rgba32 color)
    {
        _xml.WriteAttributeString(name, string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}"));
        if (color.A < byte.MaxValue)
        {
            _xml.WriteAttributeString($"{name}-opacity", SvgNumber.Format(color.A / 255.0, 3));
        }
    }

    private void WritePen(Pen pen)
    {
        var scale = Scale;
        WriteColor("stroke", pen.Color);
        _xml.WriteAttributeString(
            "stroke-width", SvgNumber.Format(pen.Width, SvgNumber.LengthDecimals(pen.Width, SvgNumber.PositionDecimals(scale))));
        if (pen.Cap != LineCap.Butt)
        {
            _xml.WriteAttributeString("stroke-linecap", pen.Cap == LineCap.Round ? "round" : "square");
        }

        if (pen.Join != LineJoin.Miter)
        {
            _xml.WriteAttributeString("stroke-linejoin", pen.Join == LineJoin.Round ? "round" : "bevel");
        }
        else if (SvgNumber.FormatLimit(pen.MiterLimit) is not "4" and var limit)
        {
            _xml.WriteAttributeString("stroke-miterlimit", limit);
        }

        if (!pen.Dashes.IsEmpty)
        {
            var decimals = SvgNumber.FactorDecimals(scale);
            _xml.WriteAttributeString("stroke-dasharray", string.Join(' ', pen.Dashes.Select(Length)));
            if (Length(pen.DashPhase) is not "0" and var phase)
            {
                _xml.WriteAttributeString("stroke-dashoffset", phase);
            }

            string Length(double value) => SvgNumber.Format(value, SvgNumber.LengthDecimals(value, decimals));
        }
    }
}
