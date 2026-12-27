// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Svg;

/// <summary>Writes accessible SVG with outlined labels. The caller keeps the stream open.</summary>
/// <remarks>
/// Preparation and layout finish before the first byte is written. Characters that XML cannot represent in the title
/// or generated summary become U+FFFD, as they do in the outlined labels' accessible text.
/// </remarks>
public static class PlotSvg
{
    /// <summary>Writes a panel at 640 by 480 in DejaVu Sans at 12 logical units.</summary>
    public static void Write(Panel panel, Stream stream)
    {
        Write(Figure.Single(panel), stream);
    }

    /// <summary>Writes a panel at the given size and style with invariant labels.</summary>
    public static void Write(Panel panel, Stream stream, SizeD size, TextStyle style)
    {
        Write(Figure.Single(panel), stream, size, style, CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a figure at 640 by 480 in DejaVu Sans at 12 logical units.</summary>
    public static void Write(Figure figure, Stream stream)
    {
        Write(figure, stream, new(640, 480), new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a figure at the given size and style with invariant labels.</summary>
    public static void Write(Figure figure, Stream stream, SizeD size, TextStyle style)
    {
        Write(figure, stream, size, style, CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a figure with localized tick labels. Coordinates always use invariant numbers.</summary>
    public static void Write(Figure figure, Stream stream, SizeD size, TextStyle style, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(stream);
        var prepared = figure.Prepare();
        var layout = prepared.Layout(size, style, culture);
        SvgWriter.Write(layout.Picture, stream, new()
        {
            Title = string.IsNullOrWhiteSpace(prepared.Title) ? "Plot" : SvgText.ToXml(prepared.Title),
            Description = prepared.Description ?? SvgText.ToXml(prepared.Summary),
        });
    }
}
