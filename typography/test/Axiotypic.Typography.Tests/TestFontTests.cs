// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks the committed fonts and the values recorded from them. Needs no network and no other program.</summary>
public class TestFontTests
{
    private static readonly string s_fonts = Path.Combine(AppContext.BaseDirectory, "Fonts");

    [Fact]
    public void EveryFontHasItsRecordedHash()
    {
        var fonts = Fonts();

        Assert.Equal(6, fonts.Count);
        Assert.All(fonts, font =>
        {
            var bytes = File.ReadAllBytes(Path.Combine(s_fonts, font.Key));
            Assert.Equal(Text(font.Value, "sha256"), Convert.ToHexString(SHA256.HashData(bytes)));
        });
    }

    [Fact]
    public void EveryFontIsListedWithItsSourceAndLicense()
    {
        var fonts = Fonts();
        var files = Directory.GetFiles(s_fonts, "*.ttf").Select(path => Path.GetFileName(path));

        Assert.Equal(fonts.Keys.Order(StringComparer.Ordinal), files.Order(StringComparer.Ordinal));
        Assert.All(fonts.Values, font =>
        {
            Assert.NotEmpty(Text(font, "version"));
            Assert.StartsWith("https://", Text(font, "source"), StringComparison.Ordinal);
            Assert.Contains("Copyright", File.ReadAllText(Path.Combine(s_fonts, Text(font, "license"))), StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("shaping-cases.json", 64)]
    [InlineData("feature-cases.json", 50)]
    public void EveryRunComesFromACommittedFont(string file, int count)
    {
        var fonts = Fonts();
        var runs = 0;
        foreach (var entry in Read(file).GetProperty("fonts").EnumerateArray())
        {
            var font = fonts[Text(entry, "file")];
            Assert.Equal(Text(font, "sha256"), Text(entry, "sha256"));
            foreach (var group in new[] { "cases", "additionalCases" })
            {
                foreach (var run in entry.TryGetProperty(group, out var cases) ? cases.EnumerateArray() : default)
                {
                    var text = Text(run, "text");
                    Assert.All(run.GetProperty("glyphs").EnumerateArray(), glyph =>
                    {
                        Assert.Equal(5, glyph.GetArrayLength());
                        Assert.InRange(glyph[0].GetInt32(), 0, font.GetProperty("glyphs").GetInt32() - 1);
                        Assert.InRange(glyph[1].GetInt32(), 0, text.Length - 1);
                    });
                    runs++;
                }
            }
        }

        Assert.Equal(count, runs);
    }

    [Fact]
    public void EveryGlyphHasAnAdvanceAndADigest()
    {
        var fonts = Fonts();
        var tables = Read("glyphs.json").GetProperty("fonts").EnumerateArray().ToDictionary(entry => Text(entry, "file"));

        Assert.Equal(fonts.Keys.Order(StringComparer.Ordinal), tables.Keys.Order(StringComparer.Ordinal));
        Assert.All(tables, table =>
        {
            var font = fonts[table.Key];
            var count = font.GetProperty("glyphs").GetInt32();
            Assert.Equal(Text(font, "sha256"), Text(table.Value, "sha256"));
            Assert.Equal(count, table.Value.GetProperty("advances").GetArrayLength());
            Assert.Equal(count, table.Value.GetProperty("outlines").GetArrayLength());
            Assert.All(
                table.Value.GetProperty("outlines").EnumerateArray(),
                digest => Assert.Matches("^[0-9a-f]{16}\\z", digest.GetString()));
            Assert.All(table.Value.GetProperty("advances").EnumerateArray(), advance => Assert.True(advance.GetInt32() >= 0));
        });
        Assert.Equal(15_690, tables.Values.Sum(table => table.GetProperty("outlines").GetArrayLength()));
    }

    [Fact]
    public void EveryFullOutlineHasItsRecordedDigest()
    {
        var tables = Read("glyphs.json").GetProperty("fonts").EnumerateArray().ToDictionary(entry => Text(entry, "file"));
        var outlines = Read("outlines.json").GetProperty("outlines").EnumerateArray().ToArray();

        Assert.Equal(10, outlines.Length);
        Assert.All(outlines, outline =>
        {
            var contours = outline.GetProperty("contours").EnumerateArray().Select(contour => contour.GetString());
            var hash = SHA256.HashData(Encoding.ASCII.GetBytes(string.Join('\n', contours)));
            var digest = tables[Text(outline, "file")].GetProperty("outlines")[outline.GetProperty("glyph").GetInt32()];
            Assert.Equal(digest.GetString(), Convert.ToHexStringLower(hash)[..16]);
        });
    }

    private static Dictionary<string, JsonElement> Fonts()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(s_fonts, "fonts.json")));
        return document.RootElement.Clone().GetProperty("fonts").EnumerateArray().ToDictionary(font => Text(font, "file"));
    }

    private static JsonElement Read(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", file);
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.Clone();
    }

    private static string Text(JsonElement element, string name)
    {
        return element.GetProperty(name).GetString()!;
    }
}
