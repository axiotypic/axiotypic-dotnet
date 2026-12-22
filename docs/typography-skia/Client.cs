// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Publish four small consumers independently so trimming only sees the selected provider.
using Meziantou.Framework;
#if HBOPEN || SKIA
using HB = HarfBuzzSharp;
#endif
#if HBOPEN
using OpenFontSharp;
#elif SKIA
using SkiaSharp;
#endif

var data = File.ReadAllBytes(args[0]);
#if HYBRID
var face = new HybridTrial.Face(data);
#elif HBOPEN
var face = new OpenFontReader().ReadWithOptions(new MemoryStream(data), new FontReadOptions
{
    CharacterMapMode = CharacterMapMode.Unicode, RetainOriginalFontData = false, AlignCompositePoints = true
})!;
#elif SKIA
using var tf = SKTypeface.FromStream(new MemoryStream(data), 0);
using var face = new SKFont(tf, tf.UnitsPerEm);
#endif
#if HBOPEN || SKIA
using var blob = FontBytes.Copy(data);
using var hface = new HB.Face(blob, 0);
using var font = new HB.Font(hface);
font.SetFunctionsOpenType();
font.SetScale(hface.UnitsPerEm, hface.UnitsPerEm);
#endif
foreach (var s in args.Skip(1))
{
    var parts = s.Split('|');
    var text = parts[0];
    var ranges = new List<Range>();
    foreach (var range in Unicode.EnumerateGraphemeClusters(text.AsSpan())) ranges.Add(range);
    int count = 0;
    var result = new List<string>();
#if HYBRID
    foreach (var g in face.Shape(text, parts[1], parts[2], parts[3] == "rtl", parts.Skip(4).ToArray()).Glyphs)
    {
        count += face.CountPoints(checked((ushort)g.Id));
        result.Add($"{g.Id},{g.Cluster},{g.Advance},{g.X},{g.Y}");
    }
#elif HBOPEN || SKIA
    using var b = new HB.Buffer();
    b.AddUtf16(text);
    b.Script = HB.Script.Parse(parts[1]);
    b.Language = new HB.Language(parts[2]);
    b.Direction = parts[3] == "rtl" ? HB.Direction.RightToLeft : HB.Direction.LeftToRight;
    font.Shape(b, parts.Skip(4).Select(x => HB.Feature.Parse(x)).ToArray());
    var info = b.GlyphInfos;
    var pos = b.GlyphPositions;
    for (int i = 0; i < info.Length; i++)
    {
        var g = info[i];
        var p = pos[i];
#if HBOPEN
        count += face.GetGlyph(checked((ushort)g.Codepoint)).GlyphPoints?.Length ?? 0;
#else
        using var path = face.GetGlyphPath(checked((ushort)g.Codepoint));
        count += path?.PointCount ?? 0;
#endif
        result.Add($"{g.Codepoint},{g.Cluster},{p.XAdvance},{p.XOffset},{p.YOffset}");
    }
#endif
    Console.WriteLine($"{data.Length} {ranges.Count} {count} {string.Join(' ', result)}");
}
