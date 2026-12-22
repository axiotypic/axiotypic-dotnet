// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axiotypic.Drawing.Tests;

/// <summary>Reads an SVG file back into the marks that it puts on the page.</summary>
/// <remarks>
/// It follows the SVG rules for transforms, clips, references and inherited paint. It knows only what the writer should
/// use, and it rejects any other element, attribute or form of number.
/// </remarks>
internal sealed partial class SvgReader
{
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";

    private readonly Dictionary<string, XElement> _named;
    private readonly List<PageMark> _marks = [];

    private SvgReader(XElement root)
    {
        // A repeated name throws here.
        _named = root.Descendants().Where(element => element.Attribute("id") is not null)
            .ToDictionary(element => element.Attribute("id")!.Value);
    }

    internal static List<PageMark> Read(XElement root)
    {
        Assert.Equal(s_svg + "svg", root.Name);
        var reader = new SvgReader(root);
        foreach (var child in root.Elements().Where(child => child.Name.LocalName is not ("title" or "desc" or "defs")))
        {
            reader.Read(child, Affine2D.Identity, [], []);
        }

        return reader._marks;
    }

    /// <summary>Reads a number, which must have no zeros at the end and no minus sign on zero.</summary>
    internal static double Number(string text)
    {
        Assert.Matches(PlainNumber(), text);
        return double.Parse(text, CultureInfo.InvariantCulture);
    }

    private void Read(
        XElement element,
        Affine2D place,
        PointD[][] clips,
        Dictionary<string, string> inherited)
    {
        var paint = new Dictionary<string, string>(inherited);
        var (x, y) = (0.0, 0.0);
        string? data = null, reference = null, clip = null;
        foreach (var attribute in element.Attributes())
        {
            var value = attribute.Value;
            switch (attribute.Name.LocalName)
            {
                case "id":
                    break;
                case "d":
                    data = value;
                    break;
                case "href" when attribute.Name == s_xlink + "href":
                    Assert.Equal('#', value[0]);
                    reference = value[1..];
                    break;
                case "x":
                    x = Number(value);
                    break;
                case "y":
                    y = Number(value);
                    break;
                case "transform":
                    place = Transform(value).Then(place);
                    break;
                case "clip-path":
                    clip = value;
                    break;
                case "fill" or "fill-rule" or "fill-opacity" or "stroke" or "stroke-opacity" or "stroke-width"
                    or "stroke-linecap" or "stroke-linejoin" or "stroke-miterlimit" or "stroke-dasharray"
                    or "stroke-dashoffset":
                    paint[attribute.Name.LocalName] = value;
                    break;
                default:
                    throw new InvalidOperationException($"Unknown attribute {attribute}.");
            }
        }

        if (clip is not null)
        {
            // The clip is in the coordinates inside the transform of the same element.
            Assert.Equal("url(#)", clip[..5] + clip[^1]);
            var definition = _named[clip[5..^1]];
            Assert.Equal(s_svg + "clipPath", definition.Name);
            var (_, corners) = Path(Assert.Single(definition.Elements()).Attribute("d")!.Value);
            clips = [.. clips, Array.ConvertAll(corners, place.Transform)];
        }

        switch (element.Name.LocalName)
        {
            case "g":
                foreach (var child in element.Elements())
                {
                    Read(child, place, clips, paint);
                }

                break;
            case "use":
                Read(_named[reference!], Affine2D.Translation(x, y).Then(place), clips, paint);
                break;
            case "path":
                var (commands, points) = Path(data!);
                _marks.Add(new(
                    commands,
                    Array.ConvertAll(points, place.Transform),
                    paint.GetValueOrDefault("fill-rule") == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero,
                    Color(paint, "fill", "#000000"),
                    Outline(paint),
                    clips));
                break;
            default:
                throw new InvalidOperationException($"Unknown element {element.Name}.");
        }
    }

    private static Rgba32? Color(Dictionary<string, string> paint, string name, string initial)
    {
        var text = paint.GetValueOrDefault(name, initial);
        if (text == "none")
        {
            return null;
        }

        Assert.Matches(HexColor(), text);
        var channels = Convert.FromHexString(text[1..]);
        var opacity = Number(paint.GetValueOrDefault($"{name}-opacity", "1"));
        return new(channels[0], channels[1], channels[2], (byte)Math.Round(opacity * 255));
    }

    private static Pen? Outline(Dictionary<string, string> paint)
    {
        return Color(paint, "stroke", "none") is not { } color
            ? null
            : new Pen(color, Number(paint.GetValueOrDefault("stroke-width", "1")))
            {
                Cap = Enum.Parse<LineCap>(paint.GetValueOrDefault("stroke-linecap", "butt"), ignoreCase: true),
                Join = Enum.Parse<LineJoin>(paint.GetValueOrDefault("stroke-linejoin", "miter"), ignoreCase: true),
                MiterLimit = Number(paint.GetValueOrDefault("stroke-miterlimit", "4")),
                Dashes = paint.TryGetValue("stroke-dasharray", out var dashes)
                    ? [.. dashes.Split(' ').Select(Number)]
                    : [],
                DashPhase = Number(paint.GetValueOrDefault("stroke-dashoffset", "0")),
            };
    }

    private static Affine2D Transform(string text)
    {
        var parts = text.Split('(', ')');
        Assert.Equal(3, parts.Length);
        Assert.Empty(parts[2]);
        var numbers = parts[1].Split(' ').Select(Number).ToArray();
        return parts[0] switch
        {
            "translate" when numbers is [var x, var y] => Affine2D.Translation(x, y),
            "matrix" when numbers is [var a, var b, var c, var d, var e, var f] => new(a, b, c, d, e, f),
            _ => throw new InvalidOperationException($"Unknown transform {text}."),
        };
    }

    private static (PathCommand[] Commands, PointD[] Points) Path(string data)
    {
        var commands = new List<PathCommand>();
        var points = new List<PointD>();
        Assert.Equal('M', data[0]);
        foreach (Match match in PathStep().Matches(data))
        {
            var (command, count) = data[match.Index] switch
            {
                'M' => (PathCommand.Move, 1),
                'L' => (PathCommand.Line, 1),
                'Q' => (PathCommand.Quadratic, 2),
                'C' => (PathCommand.Cubic, 3),
                'Z' => (PathCommand.Close, 0),
                _ => throw new InvalidOperationException($"Unknown step {match.Value}."),
            };
            var numbers = count == 0 ? [] : match.Value[1..].Split(' ').Select(Number).ToArray();
            Assert.Equal(2 * count, numbers.Length);
            commands.Add(command);
            points.AddRange(numbers.Chunk(2).Select(pair => new PointD(pair[0], pair[1])));
        }

        return ([.. commands], [.. points]);
    }

    [GeneratedRegex(@"^(?!-0$)-?(0|[1-9]\d*)(\.\d*[1-9])?$")]
    private static partial Regex PlainNumber();

    [GeneratedRegex("^#[0-9a-f]{6}$")]
    private static partial Regex HexColor();

    [GeneratedRegex("[A-Za-z][^A-Za-z]*")]
    private static partial Regex PathStep();
}
