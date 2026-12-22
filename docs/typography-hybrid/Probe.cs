// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;
using HybridTrial;

using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[1], "cases.json")));
var faces = new Dictionary<string, Face>();
var checks = new List<(Face Face, JsonElement Sample, Glyph[] Expected)>();

foreach (var font in data.RootElement.GetProperty("fonts").EnumerateArray())
{
    var name = font.GetProperty("file").GetString()!;
    var bytes = File.ReadAllBytes(Path.Combine(args[0], name));
    if (Convert.ToHexString(SHA256.HashData(bytes)) != font.GetProperty("sha256").GetString())
        throw new InvalidDataException("Font mismatch for " + name);
    var face = new Face(bytes);
    faces.Add(name, face);
    Array.Clear(bytes);
    foreach (var sample in font.GetProperty("cases").EnumerateArray())
    {
        var expected = sample.GetProperty("glyphs").EnumerateArray()
            .Select(g => new Glyph(g[0].GetUInt32(), g[1].GetInt32(), g[2].GetInt32(), g[3].GetInt32(), g[4].GetInt32()))
            .ToArray();
        checks.Add((face, sample, expected));
    }
}

static Result Shape(Face f, JsonElement s) => f.Shape(
    s.GetProperty("text").GetString()!, s.GetProperty("script").GetString()!,
    s.GetProperty("language").GetString()!, s.GetProperty("direction").GetString() == "rtl",
    s.GetProperty("features").EnumerateArray().Select(x => x.GetString()!).ToArray());

int differences = 0;
foreach (var (face, sample, expected) in checks)
{
    var result = Shape(face, sample);
    if (!result.Glyphs.SequenceEqual(expected))
    {
        differences++;
        Console.WriteLine($"Expected {sample} but saw {string.Join(" ", result.Glyphs.AsEnumerable())}");
    }
}
Console.WriteLine($"Reference matches {checks.Count - differences}/{checks.Count}");
if (differences != 0 || checks.Count != 50) throw new InvalidDataException("Review vectors.");

// Retain the difficult legacy cases as diagnostics. This run uses no Unicode preprocessing.
using var previous = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[1], "..", "typography-shaping-cases.json")));
int compared = 0, matched = 0;
#if UNICODE18
// A diagnostic experiment only. Composition must also respect font coverage and context in production.
int composedMatches = 0, regressions = 0;
var remaining = new SortedDictionary<string, int>(StringComparer.Ordinal);
static Glyph[] ComposeAndShape(Face face, string text, string script, bool rtl)
{
    var composed = new System.Text.StringBuilder();
    var starts = new List<int>();
    foreach (var range in Meziantou.Framework.Unicode.EnumerateGraphemeClusters(text.AsSpan()))
    {
        var slice = Meziantou.Framework.UnicodeNormalization.Normalize(text[range], System.Text.NormalizationForm.FormC);
        composed.Append(slice);
        foreach (var _ in slice) starts.Add(range.Start.Value);
    }
    return face.Shape(composed.ToString(), script, "und", rtl).Glyphs
        .Select(g => g with { Cluster = starts[g.Cluster] }).ToArray();
}
#endif
foreach (var font in previous.RootElement.GetProperty("fonts").EnumerateArray())
{
    var name = font.GetProperty("file").GetString()!;
    if (!faces.TryGetValue(name, out var face)) continue;
    var vectors = font.GetProperty("cases").EnumerateArray().AsEnumerable();
    if (font.TryGetProperty("additionalCases", out var more))
        vectors = vectors.Concat(more.EnumerateArray().Where(c => c.GetProperty("features").GetArrayLength() == 0));
    foreach (var sample in vectors)
    {
        var text = sample.GetProperty("text").GetString()!;
        var script = sample.GetProperty("script").GetString()!;
        bool rtl = sample.GetProperty("direction").GetString() == "rtl";
        var glyphs = face.Shape(text, script, "und", rtl).Glyphs;
        var reference = sample.GetProperty("glyphs").EnumerateArray()
            .Select(g => new Glyph(g[0].GetUInt32(), g[1].GetInt32(), g[2].GetInt32(), g[3].GetInt32(), g[4].GetInt32()));
        compared++;
        bool rawMatch = glyphs.SequenceEqual(reference);
        if (rawMatch) matched++;
#if UNICODE18
        if (ComposeAndShape(face, text, script, rtl).SequenceEqual(reference)) composedMatches++;
        else
        {
            if (rawMatch) regressions++;
            string group = text switch
            {
                _ when text.Contains('\u200C') => "ZWNJ",
                _ when text.Contains('\u200D') => "ZWJ",
                _ when text.Contains('\u200B') => "zero-width space",
                _ when text.Contains('\u00AD') => "soft hyphen",
                _ when text.Contains('\uFE0F') => "VS16",
                _ when script == "arab" => "Arabic marks",
                _ => "unclassified"
            };
            remaining[group] = remaining.GetValueOrDefault(group) + 1;
        }
#endif
    }
}
Console.WriteLine($"Earlier, unnormalized runs for the three overlapping faces matched {matched}/{compared}.");

if (compared != 56) throw new InvalidDataException("Unexpected diagnostic corpus size.");
#if UNICODE18
Console.WriteLine($"Per-grapheme NFC experiment matched {composedMatches}/{compared} with {regressions} regressions.");
foreach (var (name, total) in remaining) Console.WriteLine($"  {name} {total}");
#endif

static void Reject<T>(Func<Result> run) where T : Exception
{
    try { run(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name);
}
var noto = faces["NotoSans-Regular.ttf"];
var dejavu = faces["DejaVuSans.ttf"];
var split = dejavu.Shape("AV", "latn", "es", false);
var fallback = noto.Shape("Ş", "latn", "tr", false);
if (split.SubstitutionSystem != "latn/ESP" || split.PositioningSystem != "latn/default"
    || fallback.SubstitutionSystem != "latn/default" || fallback.PositioningSystem != "latn/default")
    throw new InvalidDataException("Language system selection.");
Console.WriteLine($"DejaVu Sans Spanish {split.SubstitutionSystem}, {split.PositioningSystem}");
Reject<ArgumentException>(() => noto.Shape("1", "latn", "und", false, "tnum=1", "pnum=1"));
Reject<ArgumentException>(() => noto.Shape("AV", "latn", "und", false, "kern=1", "kern=0"));
Reject<ArgumentException>(() => noto.Shape("1", "latn", "und", false, "sups=2"));
Reject<NotSupportedException>(() => noto.Shape("a", "latn", "und", false, "salt=1"));
Reject<NotSupportedException>(() => noto.Shape("a", "latn", "und", false, "ccmp=0"));
Reject<NotSupportedException>(() => dejavu.Shape("1", "latn", "und", false, "tnum=1"));
Reject<NotSupportedException>(() => noto.Shape("a", "latn", "zz", false));
Reject<NotSupportedException>(() => noto.Shape("a", "deva", "und", false));
Reject<ArgumentException>(() => noto.Shape("\uD800", "latn", "und", false));

var count = noto.CachedPlans;
noto.Shape("AV", "latn", "und", false, "kern=0", "liga=0", "liga=0");
if (noto.CachedPlans != count) throw new InvalidDataException("Equivalent options missed the cache.");
var repeats = checks.Count * 100;
Parallel.For(0, repeats, i =>
{
    var (face, sample, expected) = checks[i % checks.Count];
    if (!Shape(face, sample).Glyphs.SequenceEqual(expected)) throw new InvalidDataException("Plan or buffer leak.");
});
Console.WriteLine($"Passed nine rejection cases and {repeats} parallel warm-cache comparisons.");
