// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Research only. The glyph tuples in both files come from the same HarfBuzz release.
using System.Security.Cryptography;
using System.Text.Json;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using HB = HarfBuzzSharp;

string data = args[0], docs = args[1];
var counts = new Dictionary<string, int>();
string cases = Path.Combine(docs, "../typography/test/Axiotypic.Typography.Tests/ReferenceValues");
foreach (string file in new[] { "feature-cases.json", "shaping-cases.json" })
{
    using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(cases, file)));
    bool selection = file == "feature-cases.json";
    foreach (var entry in json.RootElement.GetProperty("fonts").EnumerateArray())
    {
        string name = entry.GetProperty("file").GetString()!;
        var bytes = File.ReadAllBytes(Path.Combine(data, name));
        if (Convert.ToHexString(SHA256.HashData(bytes)) != entry.GetProperty("sha256").GetString())
            throw new InvalidDataException(name);

        using var blob = FontBytes.Copy(bytes);
        using var face = new HB.Face(blob, 0);
        using var font = new HB.Font(face);
        int em = face.UnitsPerEm;
        font.SetFunctionsOpenType();
        font.SetScale(em, em);
        using var type = SKTypeface.FromStream(new MemoryStream(bytes), 0);
        if (type.UnitsPerEm != em) throw new InvalidDataException(name);

        var samples = entry.GetProperty("cases").EnumerateArray().AsEnumerable();
        if (entry.TryGetProperty("additionalCases", out var extra))
            samples = samples.Concat(extra.EnumerateArray());
        foreach (var c in samples)
        {
            string text = c.GetProperty("text").GetString()!;
            string lang = c.TryGetProperty("language", out var l) ? l.GetString()! : "und";
            var features = c.TryGetProperty("features", out var f)
                ? f.EnumerateArray().Select(x => HB.Feature.Parse(x.GetString()!)).ToArray() : [];
            var script = HB.Script.Parse(c.GetProperty("script").GetString()!);
            var direction = c.GetProperty("direction").GetString() == "rtl"
                ? HB.Direction.RightToLeft : HB.Direction.LeftToRight;
            using var buffer = new HB.Buffer();
            buffer.AddUtf16(text);
            buffer.Direction = direction;
            buffer.Script = script;
            buffer.Language = new HB.Language(lang);
            font.Shape(buffer, features);
            var info = buffer.GlyphInfos;
            var pos = buffer.GlyphPositions;
            var target = c.GetProperty("glyphs").EnumerateArray().ToArray();
            if (info.Length != target.Length)
                throw new InvalidDataException($"{name} {c} got [{string.Join(',', info.Select(g => g.Codepoint))}]");
            for (int i = 0; i < info.Length; i++)
            {
                var g = info[i];
                var p = pos[i];
                int[] row = [checked((int)g.Codepoint), checked((int)g.Cluster), p.XAdvance, p.XOffset, p.YOffset];
                if (!row.SequenceEqual(target[i].EnumerateArray().Select(n => n.GetInt32())))
                    throw new InvalidDataException($"{name} {c} glyph {i}");
            }

            // Some feature switches occur in both files. Keep their counts separate.
            string group = selection ? "Selection" : features.Length != 0 ? "Earlier switches" :
                name.Contains("Hebrew") || name.Contains("Devanagari") ? name : "Earlier defaults";
            counts[group] = counts.GetValueOrDefault(group) + 1;
            Draw(type, info, pos);
            if (selection && features.Length == 0 &&
                (name == "NotoSans-Regular.ttf" && (text == "office" || text == "б" && lang == "sr")
                 || name == "NotoSansArabic-Regular.ttf" && text == "سلام" && lang == "und"))
            {
                using var sk = new SKFont(type, em);
                using var wrapper = new SKShaper(type);
                using var input = new HB.Buffer();
                input.AddUtf16(text);
                input.Direction = direction;
                input.Script = script;
                input.Language = new HB.Language(lang);
                var auto = wrapper.Shape(text, sk);
                var explicitRun = wrapper.Shape(input, sk);
                Console.WriteLine($"{text} ({lang}) SKFont [{string.Join(',', sk.GetGlyphs(text))}], " +
                    $"string [{string.Join(',', auto.Codepoints)}] at [{string.Join(',', auto.Clusters)}], " +
                    $"buffer [{string.Join(',', explicitRun.Codepoints)}] at [{string.Join(',', explicitRun.Clusters)}]");
            }
        }
    }
}
foreach (var (group, n) in counts) Console.WriteLine($"{group} {n} matched and drew ink");
Timing.Compare(File.ReadAllBytes(Path.Combine(data, "NotoSans-Regular.ttf")));

static void Draw(SKTypeface type, HB.GlyphInfo[] glyphs, HB.GlyphPosition[] positions)
{
    // One positioned run. The font and origin use pixels. Positive font y points up.
    const int size = 48;
    float scale = (float)size / type.UnitsPerEm;
    using var bitmap = new SKBitmap(1024, 128);
    using var canvas = new SKCanvas(bitmap);
    using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
    using var font = new SKFont(type, size);
    using var builder = new SKTextBlobBuilder();
    var points = new SKPoint[glyphs.Length];
    int pen = 0;
    for (int i = 0; i < positions.Length; i++)
    {
        var p = positions[i];
        points[i] = new SKPoint((pen + p.XOffset) * scale, -p.YOffset * scale);
        pen += p.XAdvance;
    }
    builder.AddPositionedRun(glyphs.Select(g => checked((ushort)g.Codepoint)).ToArray(), font, points);
    using var run = builder.Build();
    canvas.Clear(SKColors.Transparent);
    canvas.DrawText(run, 12, 85, paint);
    if (!bitmap.Pixels.Any(p => p.Alpha != 0)) throw new InvalidDataException("No ink");
}
