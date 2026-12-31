// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using static Axiotypic.Typography.Tests.LayoutFont;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks that a caller can tell why a run cannot be shaped, and that no match is not an error.</summary>
public class LayoutErrorTests
{
    [Fact]
    public void ALookupThatDoesNotMatchChangesNothing()
    {
        Assert.Equal([1], Shape(WithLookup(Replace(2, 1))));
    }

    [Fact]
    public void AnAbsentExtensionSubtableIsNotAnError()
    {
        // The lookup has type 7, which gives the place of a subtable of type 4. The place is zero.
        Assert.Equal([1], Shape(WithLookup(new Lookup(7, 1, 4, 0, 0))));
    }

    [Theory]
    [InlineData(1, new[] { 9, 6, 0 }, "uses format 9")] // A format of single substitution
    [InlineData(1, new[] { 9, 6, 0, 1, 1, 2 }, "uses format 9")] // Read as format 1, it would not match glyph 1
    [InlineData(4, new[] { 2, 6, 0, 1, 1, 2 }, "uses format 2")]
    [InlineData(1, new[] { 1, 6, 0, 9, 0 }, "has a list of glyphs in format 9")]
    [InlineData(9, new[] { 1 }, "has type 9")]
    [InlineData(2, new[] { 1, 8, 1, 14, 1, 1, 1, 33 }, "replaces one glyph with 33")]
    public void AnOperationThatTheLibraryLacksIsUnsupported(int type, int[] subtable, string reason)
    {
        AssertRejected(TextDiagnosticCode.UnsupportedLookup, $"Lookup 0 in table 'GSUB' {reason}.", WithLookup(new Lookup(type, subtable)));
    }

    [Theory]
    [InlineData(1, new[] { 1, 500, 0 }, "refers to data outside the table")]
    [InlineData(1, new[] { 2, 6, 0, 1, 1, 1 }, "has no data for one of its glyphs")]
    [InlineData(4, new[] { 1, 8, 1, 14, 1, 1, 1, 1, 4, 1, 0 }, "has a ligature of no glyphs")]
    [InlineData(5, new[] { 3, 1, 1, 12, 0, 7, 1, 1, 1 }, "runs lookup 7, which the table does not have")]
    [InlineData(5, new[] { 3, 1, 1, 12, 3, 0, 1, 1, 1 }, "changes glyph 3 of a sequence of 1")]
    [InlineData(5, new[] { 3, 0, 0, 8, 1, 1, 2 }, "has a rule for a sequence of no glyphs")]
    [InlineData(6, new[] { 3, 0, 0, 8, 1, 1, 2 }, "has a rule for a sequence of no glyphs")]
    public void DataThatBreaksTheFormatIsDamaged(int type, int[] subtable, string reason)
    {
        AssertRejected(
            TextDiagnosticCode.UnsupportedFont,
            $"The font is damaged. Lookup 0 in table 'GSUB' {reason}.",
            WithLookup(new Lookup(type, subtable)));
    }

    [Fact]
    public void AFontThatMakesTooManyGlyphsExceedsALimit()
    {
        // Each lookup turns glyph 1 into 32 of itself, so the third would make 32,768 from one letter.
        var multiply = new Lookup(2, [1, 8, 1, 14, 1, 1, 1, 32, .. Enumerable.Repeat(1, 32)]);

        AssertRejected(
            TextDiagnosticCode.LimitExceeded,
            "The font makes too many glyphs from this text.",
            WithLookup(multiply, multiply, multiply));
    }

    [Fact]
    public void AProblemInALookupThatDoesNotRunIsNotAnError()
    {
        var style = new TextStyle(WithLookup(new Lookup(9, 1)).Load(), 1) { Features = [new("liga", 0)] };

        Assert.Equal([1], Shape(style));
    }

    [Theory]
    [InlineData("GSUB", TextDiagnosticCode.UnsupportedFont, "The font is damaged. Table 'GSUB' refers to data outside the table.", 1, 0, 10)]
    [InlineData("GPOS", TextDiagnosticCode.UnsupportedLookup, "Table 'GPOS' has version 2.", 2, 0, 0, 0, 0)]
    [InlineData("GDEF", TextDiagnosticCode.UnsupportedFont, "The font is damaged. Table 'GDEF' refers to data outside the table.", 1, 2, 0, 0, 0, 0, 500)]
    public void AFontWithADamagedLayoutTableStillHasOutlines(
        string table, TextDiagnosticCode code, string message, params int[] words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var file = Create(500, 500);
        file.Tables.Add(table, TrueTypeFile.Words(words));

        Assert.Equal(500, file.Load().GetAdvance(1));
        AssertRejected(code, message, file);
    }

    [Theory]
    [InlineData("GDEF")]
    [InlineData("GPOS")]
    [InlineData("GSUB")]
    public void SharedOffsetsCannotExpandALayoutTableWithoutLimit(string table)
    {
        // Each of 256 offsets leads to the same 4,096 entries. Reading them all would exceed a million records.
        var file = Create(500, 500);
        file.Tables[table] = table switch
        {
            // Mark sets share a coverage. Each offset occupies two words.
            "GDEF" => TrueTypeFile.Words([
                1, 2, 0, 0, 0, 0, 14, 1, 256, .. Enumerable.Repeat<int[]>([0, 1028], 256).SelectMany(pair => pair),
                1, 4096, .. Enumerable.Range(0, 4096)]),
            // Features share a list of lookup indices.
            "GPOS" => TrueTypeFile.Words([
                1, 0, 0, 10, 0, 256, .. Enumerable.Repeat<int[]>([0x6B65, 0x726E, 1538], 256).SelectMany(row => row),
                0, 4096, .. Enumerable.Range(0, 4096)]),
            // Single substitutions share a coverage that the reader visits to build the lookup digest.
            _ => TrueTypeFile.Words([
                1, 0, 0, 0, 10, 1, 4, 1, 0, 256, .. Enumerable.Repeat(518, 256),
                1, 6, 0, 1, 4096, .. Enumerable.Range(0, 4096)]),
        };

        AssertRejected(TextDiagnosticCode.LimitExceeded, $"Table '{table}' has too many layout records.", file);
    }

    [Fact]
    public void RepeatedFeaturesCannotExpandAPlanWithoutLimit()
    {
        var file = Create(500, 500);
        file.Tables["GSUB"] = TableOf(
            [new("latn", null, null, new int[257])], [new("liga", new int[4096])], Replace(1, 1));

        AssertRejected(TextDiagnosticCode.LimitExceeded, "Table 'GSUB' has too many layout records.", file);
    }

    [Theory]
    [InlineData(0x0100, "sets reserved position flags")]
    [InlineData(0x00F0, "refers to data outside the table")]
    public void APositionRecordMustFitEvenWhenItsFieldsAreIgnored(int format, string reason)
    {
        // The coverage starts immediately after the header. The six remaining bytes cannot hold four device offsets.
        var file = Create(500, 500);
        file.Tables["GPOS"] = TableOf(
            [new("latn", null, null, 0)], [new("kern", 0)], new Lookup(1, 1, 6, format, 1, 1, 1));

        AssertRejected(TextDiagnosticCode.UnsupportedFont, $"The font is damaged. Lookup 0 in table 'GPOS' {reason}.", file);
    }

    [Theory]
    [InlineData(2, 10, 20)]
    [InlineData(3, 10, 20, 0)]
    public void AnAnchorMustFitEvenWhenItsExtraFieldsAreIgnored(params int[] anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        // The exit anchor lacks its contour point (format 2) or second device offset (format 3).
        var file = Create(500, 500);
        var lookup = new Lookup(3, [1, 10, 1, 0, 16, 1, 1, 1, .. anchor]);
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("curs", 0)], lookup);

        AssertRejected(TextDiagnosticCode.UnsupportedFont,
            "The font is damaged. Lookup 0 in table 'GPOS' refers to data outside the table.", file);

        var complete = lookup with { Subtable = [.. lookup.Subtable, 0] };
        file.Tables["GPOS"] = TableOf([new("latn", null, null, 0)], [new("curs", 0)], complete);
        Assert.Equal([1], Shape(file));
    }

    [Fact]
    public void AFeatureThatSelectsAMissingLookupIsDamaged()
    {
        var file = Create(500, 500);
        file.Tables["GSUB"] = TableOf([new("latn", null, null, 0)], [new("liga", 4)], Replace(1, 1));

        AssertRejected(
            TextDiagnosticCode.UnsupportedFont,
            "The font is damaged. Table 'GSUB' selects lookup 4, which it does not have.",
            file);
    }

    [Fact]
    public void AMissingLookupMattersOnlyIfItsFeatureIsOn()
    {
        var file = Create(500, 500, 500);
        file.Tables["GSUB"] = TableOf(
            [new("latn", null, null, 0, 1, 2)], [new("ccmp", 0), new("liga", 4), new("smcp", 5)], Replace(1, 2));

        // Small capitals are off unless a style asks for them.
        Assert.Equal([2], Shape(new TextStyle(file.Load(), 1) { Features = [new("liga", 0)] }));

        // No choice turns off a required feature.
        file.Tables["GSUB"] = TableOf([new("latn", null, 0)], [new("liga", 4)], Replace(1, 2));
        var exception = Assert.Throws<TypographyException>(
            () => Shape(new TextStyle(file.Load(), 1) { Features = [new("liga", 0)] }));
        Assert.Equal(TextDiagnosticCode.UnsupportedFont, Assert.Single(exception.Diagnostics).Code);
    }

    [Fact]
    public void ALookupThatSelectsAMissingSetOfMarksIsDamaged()
    {
        // GDEF says that glyph 1 is a mark, and has no sets.
        var file = WithLookup(Replace(1, 1) with { MarkSet = 2 });
        file.Tables["GDEF"] = TrueTypeFile.Words(1, 0, 12, 0, 0, 0, 1, 1, 1, 3);

        AssertRejected(
            TextDiagnosticCode.UnsupportedFont,
            "The font is damaged. Lookup 0 in table 'GSUB' selects set 2 of 0 sets of marks.",
            file);
    }

    public static TheoryData<int, int[]> LookupsThatMakeGlyph40 => new()
    {
        { 1, [1, 6, 39, 1, 1, 1] },
        { 1, [2, 8, 1, 40, 1, 1, 1] },
        { 2, [1, 8, 1, 14, 1, 1, 1, 2, 1, 40] },
        { 3, [1, 8, 1, 14, 1, 1, 1, 1, 40] },
        { 4, [1, 8, 1, 14, 1, 1, 1, 1, 4, 40, 1] },
        { 8, [1, 12, 0, 0, 1, 40, 1, 1, 1] },
    };

    [Theory]
    [MemberData(nameof(LookupsThatMakeGlyph40))]
    public void AGlyphThatTheFontLacksIsDamagedEvenIfALaterLookupReplacesIt(int type, int[] subtable)
    {
        AssertRejected(
            TextDiagnosticCode.UnsupportedFont,
            "The font is damaged. Lookup 0 in table 'GSUB' makes glyph 40, and the font has 2 glyphs.",
            WithLookup(new Lookup(type, subtable), Replace(40, 1)));
    }

    [Fact]
    public void ChangedBytesNeverCauseAnotherException()
    {
        var random = new GeneratedNumbers(110);
        foreach (var (name, script, text) in new[]
        {
            ("NotoSans-Regular.ttf", "Latn", "AV office fi\u0301"),
            ("NotoSansArabic-Regular.ttf", "Arab", "\u0627\u0644\u0639\u064E\u0631\u064E\u0628\u0650\u064A\u064E\u0651\u0629"),
        })
        {
            var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name));
            var results = new HashSet<TextDiagnosticCode?>();
            foreach (var tag in new[] { "GSUB", "GPOS", "GDEF" })
            {
                var (offset, length) = FindTable(original, tag);
                for (var round = 0; round < 60; round++)
                {
                    var bytes = original.ToArray();

                    // The start of a table has the lists and offsets, so most changes go there.
                    var range = round % 4 == 0 ? length : Math.Min(length, 600);
                    for (var change = 0; change < 8; change++)
                    {
                        bytes[offset + random.Next(range)] = (byte)random.Next(256);
                    }

                    results.Add(TryShape(bytes, script, text));
                }
            }

            Assert.Contains(null, results);
            Assert.Contains(TextDiagnosticCode.UnsupportedFont, results);
        }

        static TextDiagnosticCode? TryShape(byte[] bytes, string script, string text)
        {
            using var stream = new MemoryStream(bytes);
            var style = new TextStyle(FontFace.Load(stream), 1);
            var buffer = new ShapeBuffer { Direction = script == "Arab" ? ShapeDirection.RightToLeft : ShapeDirection.LeftToRight };
            buffer.AddText(text);
            try
            {
                RunShaper.Shape(style, new(new(0, text.Length), script), buffer);
                return null;
            }
            catch (TypographyException exception)
            {
                return exception.Diagnostics[0].Code;
            }
        }
    }

    private static (int Offset, int Length) FindTable(byte[] font, string tag)
    {
        var record = font.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(tag));
        return (
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(record + 8)),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(record + 12)));
    }

    private static TrueTypeFile WithLookup(params Lookup[] lookups)
    {
        var file = Create(500, 500);
        file.Tables["GSUB"] = TableOf(
            [new("latn", null, null, 0)], [new("liga", [.. Enumerable.Range(0, lookups.Length)])], lookups);
        return file;
    }

    private static void AssertRejected(TextDiagnosticCode code, string message, TrueTypeFile file)
    {
        var exception = Assert.Throws<TypographyException>(() => Shape(file));
        var diagnostic = Assert.Single(exception.Diagnostics);
        Assert.Equal((code, message), (diagnostic.Code, diagnostic.Message));
    }

    private static int[] Shape(TrueTypeFile file)
    {
        return Shape(new TextStyle(file.Load(), 1));
    }

    private static int[] Shape(TextStyle style)
    {
        var buffer = new ShapeBuffer();
        buffer.AddText("A");
        return [.. RunShaper.Shape(style, new(new(0, 1), "Latn"), buffer).Select(glyph => glyph.GlyphId)];
    }
}
