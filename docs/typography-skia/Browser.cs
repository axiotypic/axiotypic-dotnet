// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Browser WebAssembly probe built by Browser.ps1. Define MANAGED for the managed reader and Unicode
// data, HB for HarfBuzzSharp and SKIA for both native libraries.
using System.IO.Compression;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;

[assembly: SupportedOSPlatform("browser")]

var report = new StringBuilder();

// Framework DEFLATE is available to every configuration without a native relink.
using (var packed = new MemoryStream())
{
    using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
    {
        zlib.Write(new byte[1200 * 4 * 100]);
    }

    report.Append(FormattableString.Invariant($"zlib {packed.Length} bytes; "));
}

// Every configuration reads the same supplied font, so the framework assemblies match.
using var client = new HttpClient { BaseAddress = new Uri(Probe.Origin()) };
byte[] font = await client.GetByteArrayAsync(new Uri("font.ttf", UriKind.Relative));
report.Append(FormattableString.Invariant($"font {font.Length} bytes; "));

#if MANAGED
{
    var face = new OpenFontSharp.OpenFontReader().ReadWithOptions(new MemoryStream(font), new OpenFontSharp.FontReadOptions
    {
        CharacterMapMode = OpenFontSharp.CharacterMapMode.Unicode,
        RetainOriginalFontData = false,
        AlignCompositePoints = true,
    })!;
    int points = 0;
    for (ushort glyph = 36; glyph < 62; glyph++)
    {
        points += face.GetGlyph(glyph).GlyphPoints?.Length ?? 0;
    }

    int graphemes = 0;
    foreach (var range in Meziantou.Framework.Unicode.EnumerateGraphemeClusters("office \u221212.5 \u00B0C".AsSpan()))
    {
        graphemes += range.End.Value > range.Start.Value ? 1 : 0;
    }

    report.Append(FormattableString.Invariant($"managed reader {points} outline points, {graphemes} graphemes; "));
}
#endif

#if HB || SKIA
{
    using var blob = HarfBuzzSharp.Blob.FromStream(new MemoryStream(font));
    using var face = new HarfBuzzSharp.Face(blob, 0);
    using var shapingFont = new HarfBuzzSharp.Font(face);
    shapingFont.SetScale(face.UnitsPerEm, face.UnitsPerEm);
    using var buffer = new HarfBuzzSharp.Buffer();
    buffer.AddUtf16("office \u221212.5 \u00B0C");
    buffer.GuessSegmentProperties();
    shapingFont.Shape(buffer);
    int advance = 0;
    foreach (var position in buffer.GlyphPositions)
    {
        advance += position.XAdvance;
    }

    report.Append(FormattableString.Invariant($"HarfBuzz {buffer.Length} glyphs, advance {advance}; "));
}
#endif

#if SKIA
{
    using var data = SkiaSharp.SKData.CreateCopy(font);
    using var typeface = SkiaSharp.SKTypeface.FromData(data);
    using var drawingFont = new SkiaSharp.SKFont(typeface, 32);
    using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(400, 100));
    var canvas = surface.Canvas;
    canvas.Clear(SkiaSharp.SKColors.White);
    using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Navy, IsAntialias = true, StrokeWidth = 3 };
    canvas.DrawLine(10, 90, 390, 10, paint);
    canvas.DrawCircle(200, 50, 20, paint);
    canvas.DrawText("office", 20, 60, SkiaSharp.SKTextAlign.Left, drawingFont, paint);
    using var image = surface.Snapshot();
    using var png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
    report.Append(FormattableString.Invariant($"Skia PNG {png.Size} bytes; "));
}
#endif

report.Append("done");
Probe.Show(report.ToString());

internal static partial class Probe
{
    internal static string Origin() => Evaluate("globalThis.location.origin + '/'");

    internal static void Show(string text) => Find("out").SetProperty("textContent", text);

    [JSImport("globalThis.document.getElementById")]
    private static partial JSObject Find(string id);

    [JSImport("globalThis.eval")]
    private static partial string Evaluate(string code);
}
