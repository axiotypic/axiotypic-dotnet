// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Axiotypic.Typography.Internal.Fonts;
using static Axiotypic.Typography.Tests.TrueTypeFile;

namespace Axiotypic.Typography.Tests;

public class FontFaceTests
{
    // A triangle whose points are all different distances from the origin, so a wrong transform shows.
    private static readonly byte[] s_triangle = Simple([(0, 0, true), (100, 0, true), (0, 200, true)]);

    public static TheoryData<string> Fonts =>
    [
        "DejaVuSans.ttf",
        "Inter-Regular.ttf",
        "NotoSans-Regular.ttf",
        "NotoSansArabic-Regular.ttf",
        "NotoSansDevanagari-Regular.ttf",
        "NotoSansHebrew-Regular.ttf",
        "NotoSansMath-Regular.ttf",
    ];

    [Theory]
    [MemberData(nameof(Fonts))]
    public void EveryGlyphMatchesHarfBuzz(string file)
    {
        var face = LoadFile(file);
        var expected = Reference(file);
        var advances = expected.GetProperty("advances").EnumerateArray().Select(value => value.GetInt32());
        var outlines = expected.GetProperty("outlines").EnumerateArray().Select(value => value.GetString()!);
        var glyphs = Enumerable.Range(0, face.GlyphCount).ToArray();

        Assert.Equal(advances, glyphs.Select(face.GetAdvance));
        Assert.Equal(outlines, glyphs.Select(glyph => OutlineDigest.Of(face.GetOutline(glyph))));
    }

    [Fact]
    public void RecordedOutlinesMatchInFull()
    {
        var recorded = ReadJson("outlines.json").GetProperty("outlines").EnumerateArray().ToArray();

        Assert.Equal(11, recorded.Length);
        Assert.All(recorded, outline =>
        {
            var face = LoadFile(outline.GetProperty("file").GetString()!);
            var contours = outline.GetProperty("contours").EnumerateArray().Select(contour => contour.GetString()!);

            Assert.Equal(contours, OutlineDigest.Contours(face.GetOutline(outline.GetProperty("glyph").GetInt32())));
        });
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void EveryCharacterHasTheSameGlyphAsInHarfBuzz(string file)
    {
        var face = LoadFile(file);
        var expected = Reference(file);
        var characters = Enumerable.Range(0, 0x110000)
            .Where(scalar => scalar is < 0xD800 or > 0xDFFF)
            .Select(scalar => (Scalar: scalar, Glyph: face.GetGlyphId(scalar)))
            .Where(pair => pair.Glyph != 0)
            .Select(pair => $"{pair.Scalar:X} {pair.Glyph}")
            .ToArray();

        Assert.Equal(expected.GetProperty("characters").GetInt32(), characters.Length);
        Assert.Equal(expected.GetProperty("characterMap").GetString(), OutlineDigest.Of(string.Join('\n', characters)));
    }

    // The fontTools library read these numbers from the files.
    [Theory]
    [InlineData("DejaVuSans.ttf", 2048, 1901, -483)]
    [InlineData("Inter-Regular.ttf", 2048, 1984, -494)]
    [InlineData("NotoSans-Regular.ttf", 1000, 1069, -293)]
    [InlineData("NotoSansArabic-Regular.ttf", 1000, 1374, -738)]
    [InlineData("NotoSansDevanagari-Regular.ttf", 1000, 896, -408)]
    [InlineData("NotoSansHebrew-Regular.ttf", 1000, 1068, -292)]
    [InlineData("NotoSansMath-Regular.ttf", 1000, 1069, -423)]
    public void TheMetricsAreInFontUnits(string file, int unitsPerEm, int ascender, int descender)
    {
        var face = LoadFile(file);

        Assert.Equal((unitsPerEm, ascender, descender), (face.UnitsPerEm, face.Ascender, face.Descender));

        // None of these fonts has a line gap, but the made-up one does.
        Assert.Equal((0, 90), (face.LineGap, new TrueTypeFile(s_triangle).Load().LineGap));
    }

    [Fact]
    public void TheLayoutTablesAreSlicesOfTheFont()
    {
        var bytes = File.ReadAllBytes(PathOf("DejaVuSans.ttf"));
        var face = LoadFile("DejaVuSans.ttf");

        foreach (var tag in new[] { "GSUB", "GPOS", "GDEF" })
        {
            // Find the row of the table in the list at the start of the file.
            var row = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(tag));
            var start = (int)new FontSpan(bytes, null).UInt32(row + 8);
            var length = (int)new FontSpan(bytes, null).UInt32(row + 12);

            Assert.True(bytes.AsSpan(start, length).SequenceEqual(face.GetTable(tag)!.Value.Span));
        }

        Assert.Null(new TrueTypeFile(s_triangle).Load().GetTable("GSUB"));
    }

    [Fact]
    public void PointsBecomeLinesAndCurves()
    {
        // Two control points in a row have a point on the curve halfway between them.
        AssertSegments(
            "M0,0 L10,0 Q20,0,20,10 Q20,20,10,20 Z0,0",
            Simple([(0, 0, true), (10, 0, true), (20, 0, false), (20, 20, false), (10, 20, true)]));

        // The contour starts at its first point on the curve, and the last curve comes back to it.
        AssertSegments(
            "M10,0 L10,10 Q0,10,10,0 Z10,0",
            Simple([(0, 10, false), (10, 0, true), (10, 10, true)]));

        // With no point on the curve, it starts between the last control point and the first.
        AssertSegments(
            "M0,10 Q0,0,10,0 Q20,0,20,10 Q20,20,10,20 Q0,20,0,10 Z0,10",
            Simple([(0, 0, false), (20, 0, false), (20, 20, false), (0, 20, false)]));

        AssertSegments("M5,5 Q5,5,5,5 Z5,5", Simple([(5, 5, false)]));
        AssertSegments(
            "M0,0 L4,0 L0,4 Z0,0 M1,1 L1,2 L2,1 Z1,1",
            Simple([(0, 0, true), (4, 0, true), (0, 4, true)], [(1, 1, true), (1, 2, true), (2, 1, true)]));
        AssertSegments("", []);
        AssertSegments("", Words(0, 0, 0, 0, 0));

        static void AssertSegments(string expected, byte[] glyph)
        {
            Assert.Equal(expected, Text(new TrueTypeFile(glyph).Load().GetOutline(0)));
        }
    }

    [Theory]
    [InlineData(256)]
    [InlineData(257)]
    public void RepeatedFlagsWorkWithShortAndLongContours(int count)
    {
        // Each repeated point moves one unit right and two down. The last returns to the origin with two signed words.
        var repeated = count - 1;
        byte[] glyph =
        [
            .. Words(1, 0, -2 * repeated, repeated, 0, count - 1, 0),
            0x1F, (byte)(repeated - 1), 1,
            .. Enumerable.Repeat((byte)1, repeated), .. Words(-repeated),
            .. Enumerable.Repeat((byte)2, repeated), .. Words(2 * repeated),
        ];
        var segments = new TrueTypeFile(glyph).Load().GetOutline(0).Segments;

        Assert.Equal(count + 1, segments.Length);
        for (var i = 0; i < repeated; i++)
        {
            Assert.Equal((i + 1d, -2 * (i + 1d)), (segments[i].X, segments[i].Y));
        }

        Assert.Equal((0d, 0d), (segments[repeated].X, segments[repeated].Y));
    }

    // The flags are 1 for arguments of 16 bits, 2 for an offset, 8 for one scale, 0x40 for two and 0x80 for four. A scale
    // of 1 is 0x4000, and 0x800 scales the offset too. HarfBuzz 15.0.0 gives the same points for every case.
    [Theory]
    [InlineData("M10,20 L110,20 L10,220", new[] { 0x03, 0, 10, 20 })]
    [InlineData("M-1,2 L99,2 L-1,202", new[] { 0x02, 0, 0xFF02 })]
    [InlineData("M10,20 L60,20 L10,120", new[] { 0x0B, 0, 10, 20, 0x2000 })]
    [InlineData("M10,20 L60,20 L10,-180", new[] { 0x43, 0, 10, 20, 0x2000, 0xC000 })]
    [InlineData("M10,20 L10,120 L-190,20", new[] { 0x83, 0, 10, 20, 0, 0x4000, 0xC000, 0 })]
    [InlineData("M5,10 L55,10 L5,110", new[] { 0x080B, 0, 10, 20, 0x2000 })]
    [InlineData("M-20,10 L-20,110 L-220,10", new[] { 0x0883, 0, 10, 20, 0, 0x4000, 0xC000, 0 })]
    [InlineData("M10,20 L60,20 L10,120", new[] { 0x180B, 0, 10, 20, 0x2000 })]
    [InlineData("M10,20 L60,20 L10,120", new[] { 0x100B, 0, 10, 20, 0x2000 })]
    public void AComponentIsPlaced(string expected, int[] component)
    {
        // The left side bearing is the xMin of the glyph, so nothing else moves it.
        var file = new TrueTypeFile(s_triangle, Composite(0, component));

        Assert.Equal(expected + " Z" + expected[1..].Split(' ')[0], Text(file.Load().GetOutline(1)));
    }

    [Theory]
    [InlineData(0x48)]
    [InlineData(0x88)]
    [InlineData(0xC0)]
    [InlineData(0xC8)]
    public void AComponentCannotSpecifyMoreThanOneTransform(int flags)
    {
        // Each flag implies a different length. Even a full matrix cannot resolve the conflict.
        var file = new TrueTypeFile(s_triangle, Composite(0, [flags | 3, 0, 0, 0, 0x4000, 0, 0, 0x4000]));
        var face = file.Load();

        AssertFails(TextDiagnosticCode.UnsupportedFont, "Glyph 1 has conflicting transform flags", () => face.GetOutline(1));
    }

    [Fact]
    public void AComponentCanMeetAPointOfTheOnesBeforeIt()
    {
        // Point 1 of the second triangle, at half size, goes to point 2 of the first. The third meets the second.
        var file = new TrueTypeFile(
            s_triangle, Composite(0, [0x03, 0, 0, 0], [0x09, 0, 2, 1, 0x2000], [0x00, 0, 0x0500]));

        Assert.Equal(
            "M0,0 L100,0 L0,200 Z0,0 M-50,200 L0,200 L-50,300 Z-50,200 M-50,300 L50,300 L-50,500 Z-50,300",
            Text(file.Load().GetOutline(1)));
    }

    [Fact]
    public void APointIsCountedFromTheStartOfTheCompositeThatNamesIt()
    {
        // Glyph 1 puts point 1 of its second triangle on point 2 of its first. Glyph 2 has a triangle before glyph 1,
        // which must not change what point 2 means. FontTools reads it the same way. HarfBuzz 15.0.0 would count the
        // triangle too.
        var file = new TrueTypeFile(
            s_triangle, Composite(0, [0x03, 0, 10, 20], [0x01, 0, 2, 1]), Composite(0, [0x03, 0, 300, 0], [0x03, 1, 0, 0]));
        var face = file.Load();

        Assert.Equal("M300,0 L400,0 L300,200 Z300,0 " + Text(face.GetOutline(1)), Text(face.GetOutline(2)));
        Assert.EndsWith(" M-90,220 L10,220 L-90,420 Z-90,220", Text(face.GetOutline(1)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3, 0)] // Point 3 of the composite is in the second triangle itself.
    [InlineData(0, 7)] // The four phantom points of the second triangle are 3 to 6.
    [InlineData(0xFFFF, 0xFFFF)]
    public void AComponentCannotMeetAPointThatDoesNotExist(int first, int second)
    {
        var file = new TrueTypeFile(s_triangle, Composite(0, [0x03, 0, 0, 0], [0x01, 0, first, second]));

        AssertFails(TextDiagnosticCode.UnsupportedFont, "Glyph 1 matches a point", () => file.Load().GetOutline(1));
    }

    // Points 3 to 6 are the phantom points of a triangle that is 500 wide: its left, right, top and bottom edges. One of
    // them meets point 1 of the first triangle, at (100, 0). HarfBuzz 15.0.0 gives the same positions.
    [Theory]
    [InlineData(3, "M100,0 L200,0 L100,200", "M100,0 L150,0 L100,100")]
    [InlineData(4, "M-400,0 L-300,0 L-400,200", "M-150,0 L-100,0 L-150,100")]
    [InlineData(5, "M100,-200 L200,-200 L100,0", "M100,-100 L150,-100 L100,0")]
    [InlineData(6, "M100,800 L200,800 L100,1000", "M100,400 L150,400 L100,500")]
    public void AComponentCanBeAlignedByAPhantomPoint(int point, string expected, string expectedAtHalfSize)
    {
        var file = new TrueTypeFile(
            s_triangle,
            Composite(0, [0x03, 0, 0, 0], [0x01, 0, 1, point]),
            Composite(0, [0x03, 0, 0, 0], [0x09, 0, 1, point, 0x2000]));
        var face = file.Load();

        // The phantom points are not part of the outline.
        const string First = "M0,0 L100,0 L0,200 Z0,0 ";
        Assert.Equal(First + expected + " Z" + expected[1..].Split(' ')[0], Text(face.GetOutline(1)));
        Assert.Equal(First + expectedAtHalfSize + " Z" + expectedAtHalfSize[1..].Split(' ')[0], Text(face.GetOutline(2)));
    }

    [Theory]
    [InlineData(0x0003, "M411,0 ", "M-229,0 ")] // Its own metrics: a bearing of 11 and an advance of 640
    [InlineData(0x0203, "M400,0 ", "M-100,0 ")] // Those of its component
    public void ThePhantomPointsOfACompositeFollowItsMetrics(int flags, string left, string right)
    {
        var file = new TrueTypeFile(
            s_triangle,
            Composite(0, [flags, 0, 300, 0]),
            Composite(0, [0x03, 0, 0, 0], [0x01, 1, 1, 3]),
            Composite(0, [0x03, 0, 0, 0], [0x01, 1, 1, 4]));
        file.Tables["hmtx"] = Words(500, 0, 640, 11, 500, 0, 500, 0);
        var face = file.Load();

        Assert.Contains(" Z0,0 " + left, Text(face.GetOutline(2)), StringComparison.Ordinal);
        Assert.Contains(" Z0,0 " + right, Text(face.GetOutline(3)), StringComparison.Ordinal);
    }

    [Fact]
    public void VerticalMetricsMoveTwoPhantomPoints()
    {
        var file = new TrueTypeFile(
            s_triangle, Composite(0, [0x03, 0, 0, 0], [0x01, 0, 1, 5]), Composite(0, [0x03, 0, 0, 0], [0x01, 0, 1, 6]));

        // Each glyph is 700 high and has a bearing of 40.
        file.Tables["vhea"] = Words([.. new int[17], 1]);
        file.Tables["vmtx"] = Words(700, 40, 40, 40);
        AssertStarts("M100,-240 ", "M100,460 ");

        // Without usable vertical metrics, the bearing is zero and the height is the em size.
        file.Tables["vmtx"] = Words(700, 40, 40);
        AssertStarts("M100,-200 ", "M100,800 ");
        file.Tables["vhea"] = [];
        AssertStarts("M100,-200 ", "M100,800 ");

        void AssertStarts(string top, string bottom)
        {
            var face = file.Load();
            Assert.Contains(" Z0,0 " + top, Text(face.GetOutline(1)), StringComparison.Ordinal);
            Assert.Contains(" Z0,0 " + bottom, Text(face.GetOutline(2)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnOutlineStartsAtItsLeftSideBearing()
    {
        // Glyph 0 has its left edge at 0 and a bearing of 30. Glyphs 2 and 3 take their metrics from it, and glyph 1 does
        // not.
        var file = new TrueTypeFile(
            s_triangle,
            Composite(0, [0x03, 0, 10, 0]),
            Composite(0, [0x0203, 0, 10, 0]),
            Composite(0, [0x03, 1, 10, 0], [0x0203, 0, 50, 0]));
        file.Tables["hmtx"] = Words(500, 30, 600, 0, 600, 0, 600, 0);
        var face = file.Load();

        Assert.StartsWith("M30,0 ", Text(face.GetOutline(0)), StringComparison.Ordinal);
        Assert.StartsWith("M10,0 ", Text(face.GetOutline(1)), StringComparison.Ordinal);
        Assert.StartsWith("M40,0 ", Text(face.GetOutline(2)), StringComparison.Ordinal);
        Assert.StartsWith("M50,0 ", Text(face.GetOutline(3)), StringComparison.Ordinal);

        // As in HarfBuzz, glyph 2 keeps its own advance. Glyph 0 has 500.
        Assert.Equal(600, face.GetAdvance(2));
    }

    [Fact]
    public void GlyphsAtTheEndCanShareAnAdvance()
    {
        var file = new TrueTypeFile(s_triangle, s_triangle, s_triangle);
        file.Tables["hhea"] = Words([.. new int[17], 2]);
        file.Tables["hmtx"] = Words(500, 0, 600, 0, 70);
        var face = file.Load();

        Assert.Equal([500, 600, 600], Enumerable.Range(0, 3).Select(face.GetAdvance));
        Assert.StartsWith("M70,0 ", Text(face.GetOutline(2)), StringComparison.Ordinal);
    }

    [Fact]
    public void ACharacterMapInEitherFormatIsRead()
    {
        var file = new TrueTypeFile([.. Enumerable.Repeat(s_triangle, 5)]);

        file.Tables["cmap"] = CharacterMap((0, 3, Segments((0x41, 0x43, 1), (0x61, 0x61, 4))));
        Assert.Equal([0, 1, 3, 0, 4, 0, 0], Glyphs(0x40, 0x41, 0x43, 0x44, 0x61, 0xFFFF, 0x10041));

        file.Tables["cmap"] = CharacterMap((3, 10, Groups((0x41, 0x42, 1), (0x1F600, 0x1F601, 3))));
        Assert.Equal([1, 2, 0, 0, 3, 4, 0], Glyphs(0x41, 0x42, 0x43, 0x1F5FF, 0x1F600, 0x1F601, 0x10FFFF));

        // The map with every character is better than the one with the first 65,536, wherever it is in the table.
        file.Tables["cmap"] = CharacterMap((3, 10, Groups((0x41, 0x41, 2))), (3, 1, Segments((0x41, 0x41, 1))));
        Assert.Equal([2], Glyphs(0x41));

        // A glyph that the font does not have counts as missing.
        file.Tables["cmap"] = CharacterMap((3, 1, Segments((0x41, 0x4F, 1))));
        Assert.Equal([4, 0], Glyphs(0x44, 0x45));
        file.Tables["cmap"] = CharacterMap((3, 10, Groups((0x41, 0x43, -1))));
        Assert.Equal([0, 0, 0], Glyphs(0x41, 0x42, 0x43));

        // Every kind of Unicode map is read, in either format.
        foreach (var (platform, encoding) in new[] { (0, 0), (0, 3), (0, 4), (0, 6), (0, 10), (3, 1), (3, 10) })
        {
            file.Tables["cmap"] = CharacterMap((platform, encoding, Groups((0x41, 0x41, 1))));
            Assert.Equal([1], Glyphs(0x41));
            file.Tables["cmap"] = CharacterMap((platform, encoding, Segments((0x41, 0x41, 1))));
            Assert.Equal([1], Glyphs(0x41));
        }

        // If both formats are equal, the Windows map is used.
        file.Tables["cmap"] = CharacterMap((0, 3, Segments((0x41, 0x41, 1))), (3, 1, Segments((0x41, 0x41, 2))));
        Assert.Equal([2], Glyphs(0x41));

        // Damage to a map for another purpose does not matter.
        file.Tables["cmap"] = CharacterMap((3, 1, Segments((0x41, 0x41, 1))), (1, 0, []));
        file.Tables["cmap"].AsSpan(16, 4).Fill(0x7F);
        Assert.Equal([1], Glyphs(0x41));

        IEnumerable<int> Glyphs(params int[] scalars)
        {
            return scalars.Select(file.Load().GetGlyphId);
        }
    }

    [Fact]
    public void ASegmentCanUseAListOfGlyphs()
    {
        // The segment for A to C has a list, and a number of 1 to add. The last segment, for U+FFFF, has the given distance.
        // A distance of 8 is just past the end of this map, where the next one starts with 4, the number of its format.
        Assert.Equal([3, 0, 4, 0], Glyphs(4));
        Assert.Equal([3, 0, 4, 3], Glyphs(6));
        Assert.Equal([3, 0, 4, 0], Glyphs(8));
        Assert.Equal([3, 0, 4, 0], Glyphs(0x7000));
        Assert.Equal([3, 0, 4, 0], Glyphs(0xFFFF));

        static IEnumerable<int> Glyphs(int lastDistance)
        {
            var file = new TrueTypeFile([.. Enumerable.Repeat(s_triangle, 5)]);

            // Zero in the list stays zero. The table goes on for longer than the distance 0xFFFF, so only the length of this
            // map can show that there is no glyph.
            file.Tables["cmap"] = CharacterMap(
                (3, 1, Words([4, 38, 0, 4, 0, 0, 0, 0x43, 0xFFFF, 0, 0x41, 0xFFFF, 1, 0, 4, lastDistance, 2, 0, 3])),
                (1, 0, Words([.. Enumerable.Repeat(4, lastDistance == 0xFFFF ? 40_000 : 1)])));
            var face = file.Load();
            return [face.GetGlyphId(0x41), face.GetGlyphId(0x42), face.GetGlyphId(0x43), face.GetGlyphId(0xFFFF)];
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AFormatFourMapNeedsAWholeNumberOfSegments(int size)
    {
        var file = new TrueTypeFile(s_triangle);
        var map = Segments((0x41, 0x41, 0));
        map[7] = (byte)size;
        file.Tables["cmap"] = CharacterMap((3, 1, map));

        AssertFails(TextDiagnosticCode.UnsupportedFont, "Table 'cmap' has an invalid segment count", () => file.Load());
    }

    [Theory]
    [InlineData(2)] // Reads the offset of the next segment.
    [InlineData(5)] // Reads across two glyph IDs.
    public void ARangeOffsetMustPointToAWholeWordInTheGlyphList(int distance)
    {
        // Both invalid offsets would read 2, a glyph that the font has.
        var file = new TrueTypeFile(s_triangle, s_triangle, s_triangle);
        file.Tables["cmap"] = CharacterMap(
            (3, 1, Words(4, 36, 0, 4, 0, 0, 0, 0x41, 0xFFFF, 0, 0x41, 0xFFFF, 0, 0, distance, 2, 0x0100, 0x0200)));

        Assert.Equal(0, file.Load().GetGlyphId('A'));
    }

    [Theory]
    [InlineData("ttcf", "a collection of fonts (TTC)")]
    [InlineData("OTTO", "a font with CFF outlines")]
    [InlineData("wOFF", "a compressed web font (WOFF)")]
    [InlineData("wOF2", "a compressed web font (WOFF2)")]
    [InlineData("%PDF", "not a TrueType font")]
    public void AFileOfAnotherFormatIsNamed(string start, string format)
    {
        AssertFails(TextDiagnosticCode.UnsupportedFont, format, () => LoadBytes([.. Encoding.ASCII.GetBytes(start), .. new byte[60]]));
    }

    [Theory]
    [InlineData("CFF ", "has CFF outlines")]
    [InlineData("CFF2", "has CFF outlines")]
    [InlineData("fvar", "is variable")]
    [InlineData("COLR", "has color glyphs")]
    [InlineData("SVG ", "has color glyphs")]
    [InlineData("CBDT", "has color glyphs")]
    [InlineData("sbix", "has color glyphs")]
    public void AFontOfAnotherKindIsNamed(string table, string kind)
    {
        var file = new TrueTypeFile(s_triangle);
        file.Tables.Add(table, []);

        AssertFails(TextDiagnosticCode.UnsupportedFont, $"{kind} (table '{table}')", () => file.Load());
    }

    [Fact]
    public void AFontWithoutAUnicodeMapIsNamed()
    {
        var file = new TrueTypeFile(s_triangle);
        file.Tables["cmap"] = CharacterMap((3, 0, Segments((0xF041, 0xF041, 1))), (1, 0, Words(0, 262, 0)));

        AssertFails(TextDiagnosticCode.UnsupportedFont, "no Unicode character map", () => file.Load());
    }

    [Fact]
    public void ADamagedTableIsNamed()
    {
        foreach (var table in new[] { "head", "maxp", "hhea", "hmtx", "cmap", "loca", "glyf" })
        {
            var missing = new TrueTypeFile(s_triangle);
            Assert.True(missing.Tables.Remove(table));
            AssertDamaged($"Table '{table}' is missing", missing);

            if (table != "glyf")
            {
                var empty = new TrueTypeFile(s_triangle);
                empty.Tables[table] = [];
                AssertDamaged($"Table '{table}' has 0 bytes", empty);
            }
        }

        AssertDamagedBy("Table 'head' gives 15 units", "head", Words([.. new int[9], 15, .. new int[17]]));
        AssertDamagedBy("Table 'head' gives 16385 units", "head", Words([.. new int[9], 16_385, .. new int[17]]));
        AssertDamagedBy("Table 'head' gives 2 as", "head", Words([.. new int[9], 1000, .. new int[15], 2, 0]));
        AssertDamagedBy("Table 'maxp' gives no glyphs", "maxp", Words(1, 0, 0));
        AssertDamagedBy("Table 'hhea' gives 0 advance", "hhea", Words(new int[18]));
        AssertDamagedBy("Table 'hhea' gives 2 advance", "hhea", Words([.. new int[17], 2]));
        AssertDamagedBy("Table 'hmtx' has 2 bytes and needs 4", "hmtx", Words(500));
        AssertDamagedBy("Table 'loca' has 6 bytes and needs 8", "loca", Words(0, 0, 0));
        AssertDamagedBy("Table 'cmap' has 4 bytes", "cmap", Words(0, 1));
        AssertDamagedBy("Table 'cmap'", "cmap", CharacterMap((3, 1, Segments((0x41, 0x41, 1))[..^2])));
        AssertDamagedBy("Table 'cmap'", "cmap", CharacterMap((3, 10, Groups((0x41, 0x41, 1))[..^2])));
        AssertDamagedBy("Table 'cmap'", "cmap", CharacterMap((3, 10, Words(12, 0, 0, 0, 0, 0, 0xFFFF, 0xFFFF))));

        // The length that a map gives counts, and not what follows the map. Each map has one byte or one group too many.
        AssertDamagedBy("Table 'cmap' has 32 bytes and needs 33", "cmap", CharacterMap((3, 1, WithLength(Segments((0x41, 0x41, 1)), 3, 33))));
        AssertDamagedBy("Table 'cmap' has 16 bytes and needs 28", "cmap", CharacterMap((3, 10, WithLength(Groups((0x41, 0x41, 1)), 7, 16))));

        var file = new TrueTypeFile(s_triangle);
        file.Tables["head"] = Words([.. new int[9], 1000, .. new int[15], 1, 1]);
        AssertFails(TextDiagnosticCode.UnsupportedFont, "glyphs in format 1", () => file.Load());

        // Changes the low byte of the length.
        static byte[] WithLength(byte[] map, int at, byte length)
        {
            map[at] = length;
            return map;
        }

        static void AssertDamagedBy(string message, string table, byte[] bytes)
        {
            var file = new TrueTypeFile(s_triangle);
            file.Tables[table] = bytes;
            AssertDamaged(message, file);
        }

        static void AssertDamaged(string message, TrueTypeFile file)
        {
            AssertFails(TextDiagnosticCode.UnsupportedFont, "The font is damaged. " + message, () => file.Load());
        }
    }

    [Fact]
    public void ADamagedListOfTablesIsRejected()
    {
        var bytes = new TrueTypeFile(s_triangle).ToBytes();
        AssertFails(TextDiagnosticCode.UnsupportedFont, "not a TrueType font", () => LoadBytes([]));
        AssertFails(TextDiagnosticCode.UnsupportedFont, "not a TrueType font", () => LoadBytes(bytes[..3]));
        AssertFails(TextDiagnosticCode.UnsupportedFont, "The list of tables has 20 bytes", () => LoadBytes(bytes[..20]));
        AssertFails(TextDiagnosticCode.UnsupportedFont, "after the end of the file", () => LoadBytes(bytes[..^1]));

        // The position and the length are each valid, but their sum is more than 32 bits can hold.
        byte[] wrapped = [.. bytes];
        wrapped.AsSpan(12 + 12, 4).Fill(0xFF);
        AssertFails(TextDiagnosticCode.UnsupportedFont, "after the end of the file", () => LoadBytes(wrapped));

        byte[] twice = [.. bytes];
        bytes.AsSpan(12, 4).CopyTo(twice.AsSpan(28));
        AssertFails(TextDiagnosticCode.UnsupportedFont, "'head' is listed twice", () => LoadBytes(twice));
    }

    [Fact]
    public void ATableDiagnosticDoesNotRepeatControlCharacters()
    {
        var bytes = new TrueTypeFile(s_triangle).ToBytes();
        byte[] tag = [0x0D, 0x0A, 0x1B, 0x85];
        tag.CopyTo(bytes, 12);
        tag.CopyTo(bytes, 28);
        AssertFails(TextDiagnosticCode.UnsupportedFont, "Table 0x0D0A1B85 is listed twice", () => LoadBytes(bytes));

        bytes.AsSpan(12 + 8, 4).Fill(0xFF);
        AssertFails(TextDiagnosticCode.UnsupportedFont, "Table 0x0D0A1B85 continues after", () => LoadBytes(bytes));
    }

    [Fact]
    public void OneDamagedGlyphDoesNotAffectTheOthers()
    {
        AssertDamaged("Glyph 1 has contours out of order", Words(2, 0, 0, 0, 0, 3, 3, 0));
        AssertDamaged("Glyph 1 has 4 bytes and needs 10", Words(0, 0));
        AssertDamaged("Glyph 1 has 24 bytes", s_triangle[..24]);
        AssertDamaged("Glyph 1 has more flags than points", [.. Words(1, 0, 0, 0, 0, 0, 0), 0x08, 1]);
        AssertDamaged("Glyph 1 uses glyph 3", Composite(0, [0x03, 3, 0, 0]));
        AssertDamaged("Glyph 1 has 14 bytes", Composite(0, [0x03, 0]));

        // The end of glyph 1 is after the end of the table, and so is the start of glyph 2.
        var outside = new TrueTypeFile(s_triangle, s_triangle, s_triangle);
        outside.Tables["loca"] = Words(0, 0, 0, s_triangle.Length, 0, 9999, 0, s_triangle.Length);
        var face = outside.Load();
        Assert.StartsWith("M0,0 ", Text(face.GetOutline(0)), StringComparison.Ordinal);
        AssertFails(TextDiagnosticCode.UnsupportedFont, "Glyph 1 is outside", () => face.GetOutline(1));
        AssertFails(TextDiagnosticCode.UnsupportedFont, "Glyph 2 is outside", () => face.GetOutline(2));

        static void AssertDamaged(string message, byte[] glyph)
        {
            var face = new TrueTypeFile(s_triangle, glyph, s_triangle).Load();

            Assert.Equal(Text(face.GetOutline(0)), Text(face.GetOutline(2)));
            Assert.Equal(500, face.GetAdvance(1));
            AssertFails(TextDiagnosticCode.UnsupportedFont, message, () => face.GetOutline(1));
        }
    }

    [Fact]
    public void EachLimitAllowsItsOwnValueAndNoMore()
    {
        var file = new TrueTypeFile(
            s_triangle, Composite(0, [0x03, 0, 0, 0], [0x03, 0, 0, 0]), Composite(0, [0x03, 1, 0, 0]), Composite(0, [0x03, 3, 0, 0]));
        var bytes = file.ToBytes();

        // Glyph 2 holds glyph 1, which holds two triangles: 6 points, 3 components and 2 levels.
        var exact = new FontLimits(bytes.Length, file.Tables.Count, 6, 3, 2);
        _ = Load(exact).GetOutline(2);

        AssertLimit($"larger than {bytes.Length - 1} bytes", () => Load(exact with { Bytes = bytes.Length - 1 }));
        AssertLimit("has 7 tables, and the limit is 6", () => Load(exact with { Tables = file.Tables.Count - 1 }));
        AssertLimit("Glyph 2 has more than 5 points", () => Load(exact with { Points = 5 }).GetOutline(2));
        AssertLimit("Glyph 2 has more than 2 components", () => Load(exact with { Components = 2 }).GetOutline(2));
        AssertLimit("Glyph 2 has more than 1 levels", () => Load(exact with { Depth = 1 }).GetOutline(2));

        // A glyph that contains itself has no end.
        AssertLimit("Glyph 3 has more than 8 levels", () => Load(FontLimits.Default).GetOutline(3));

        FontFace Load(FontLimits limits)
        {
            return FontFace.Load(new MemoryStream(bytes), limits);
        }

        static void AssertLimit(string message, Action action)
        {
            AssertFails(TextDiagnosticCode.LimitExceeded, message, action);
        }
    }

    [Fact]
    public void TheReaderChecksThePointLimitBeforeCollectingContourEnds()
    {
        // Each contour has at least one point. The header alone exceeds the remaining budget of two points.
        var file = new TrueTypeFile(s_triangle, Words(3, 0, 0, 0, 0), Composite(0, [0x03, 0, 0, 0], [0x03, 1, 0, 0]));
        using var stream = new MemoryStream(file.ToBytes());
        var face = FontFace.Load(stream, FontLimits.Default with { Points = 5 });

        AssertFails(TextDiagnosticCode.LimitExceeded, "Glyph 2 has more than 5 points", () => face.GetOutline(2));
    }

    [Theory]
    [MemberData(nameof(Fonts))]
    public void ADamagedFileLoadsOrFailsWithADiagnostic(string file)
    {
        // The same numbers every time, so a failure can be repeated.
        var random = new Generator(20261223);
        var good = File.ReadAllBytes(PathOf(file));
        var (loaded, refused) = (0, 0);
        for (var round = 0; round < 60; round++)
        {
            var bytes = round % 4 == 0 ? good[..random.Next(good.Length)] : Damage(good, random);
            try
            {
                var face = LoadBytes(bytes);
                loaded++;
                for (var scalar = 0; scalar < 0x3000; scalar += 7)
                {
                    Assert.InRange(face.GetGlyphId(scalar), 0, face.GlyphCount - 1);
                }

                for (var glyph = random.Next(20); glyph < face.GlyphCount; glyph += 20)
                {
                    Assert.InRange(face.GetAdvance(glyph), 0, ushort.MaxValue);
                    try
                    {
                        _ = face.GetOutline(glyph);
                    }
                    catch (TypographyException error)
                    {
                        Assert.NotEmpty(error.Diagnostics);
                    }
                }
            }
            catch (TypographyException error)
            {
                Assert.NotEmpty(error.Diagnostics);
                refused++;
            }
        }

        Assert.True(loaded > 5 && refused > 5, $"{loaded} loaded and {refused} did not.");
    }

    [Fact]
    public void TheFontIsCopiedFromTheRestOfTheStream()
    {
        var file = new TrueTypeFile(s_triangle).ToBytes();
        byte[] bytes = [1, 2, 3, .. file];
        FontFace face;
        using (var stream = new MemoryStream(bytes))
        {
            stream.Position = 3;
            face = FontFace.Load(stream);

            // The caller still owns the stream.
            Assert.Equal(bytes.Length, stream.Position);
        }

        Array.Clear(bytes);
        Assert.Equal("M0,0 L100,0 L0,200 Z0,0", Text(face.GetOutline(0)));
        Assert.Throws<ArgumentNullException>("stream", () => FontFace.Load(null!));
    }

    [Fact]
    public void AStreamCanHideItsLengthAndGiveAFewBytesAtATime()
    {
        var bytes = File.ReadAllBytes(PathOf("NotoSansHebrew-Regular.ttf"));
        var expected = LoadBytes(bytes);

        using var slow = new SlowStream(bytes, 1000);
        var face = FontFace.Load(slow);

        Assert.Equal(OutlineDigest.Of(expected.GetOutline(20)), OutlineDigest.Of(face.GetOutline(20)));

        // The limit holds here too, and only one byte after it is read.
        var limits = FontLimits.Default with { Bytes = bytes.Length };
        using var exact = new SlowStream(bytes, 1000);
        Assert.Equal(149, FontFace.Load(exact, limits).GlyphCount);
        using var tooLong = new SlowStream([.. bytes, .. new byte[5000]], 1000);
        AssertFails(TextDiagnosticCode.LimitExceeded, "larger than", () => FontFace.Load(tooLong, limits));
        Assert.Equal(bytes.Length + 1, tooLong.BytesRead);

        // A stream that knows its length is not read at all.
        using var huge = new MemoryStream([.. bytes, .. new byte[5000]]);
        AssertFails(TextDiagnosticCode.LimitExceeded, "larger than", () => FontFace.Load(huge, limits));
        Assert.Equal(0, huge.Position);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(32 * 1024 * 1024)]
    [InlineData((32 * 1024 * 1024) + 1)]
    public void AStreamThatCannotBeReadIsRefusedWhateverItsLength(long length)
    {
        using var stream = new FailingStream(length, new NotSupportedException()) { Readable = false };

        AssertUnreadable(stream);

        Assert.Equal(0, stream.Reads);
        Assert.False(stream.Closed);
    }

    [Fact]
    public void AClosedStreamIsRefusedAsUnreadable()
    {
        var memory = new MemoryStream(new TrueTypeFile(s_triangle).ToBytes());
        memory.Dispose();
        AssertUnreadable(memory);

        var file = File.OpenRead(PathOf("NotoSansHebrew-Regular.ttf"));
        file.Dispose();
        AssertUnreadable(file);
    }

    [Fact]
    public void AnOpenWriteOnlyStreamIsRefusedAsUnreadable()
    {
        using var stream = new GZipStream(Stream.Null, CompressionMode.Compress);

        AssertUnreadable(stream);

        Assert.True(stream.CanWrite);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void AnErrorFromAReadableStreamReachesTheCallerUnchanged(int bytesFirst)
    {
        Exception[] errors = [new IOException(), new NotSupportedException(), new ObjectDisposedException("source")];
        foreach (var error in errors)
        {
            using var stream = new FailingStream(100, error) { BytesFirst = bytesFirst };

            Assert.Same(error, Record.Exception(() => FontFace.Load(stream)));
            Assert.False(stream.Closed);
        }
    }

    [Fact]
    public void AReadableStreamOverTheSizeLimitIsRefusedBeforeItIsRead()
    {
        using var stream = new FailingStream((32 * 1024 * 1024) + 1, new IOException());

        AssertFails(TextDiagnosticCode.LimitExceeded, "larger than", () => FontFace.Load(stream));

        Assert.Equal(0, stream.Reads);
        Assert.False(stream.Closed);
    }

    [Fact]
    public async Task ThreadsCanShareANewFace()
    {
        var expected = LoadFile("NotoSans-Regular.ttf");
        var glyphs = Enumerable.Range(0, 1000).ToArray();
        var digests = glyphs.Select(glyph => OutlineDigest.Of(expected.GetOutline(glyph))).ToArray();
        var face = LoadFile("NotoSans-Regular.ttf");
        using var start = new Barrier(4);

        // Nothing has used the face before the four threads start together.
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait(TestContext.Current.CancellationToken);
                return glyphs.Select(glyph => (face.GetGlyphId(glyph), OutlineDigest.Of(face.GetOutline(glyph)))).ToArray();
            },
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)));

        Assert.All(results, result => Assert.Equal(glyphs.Select(glyph => (expected.GetGlyphId(glyph), digests[glyph])), result));
    }

    [Fact]
    public void AGlyphThatTheFontDoesNotHaveIsRejected()
    {
        var face = new TrueTypeFile(s_triangle).Load();

        foreach (var glyph in new[] { -1, 1, int.MaxValue, int.MinValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("glyphId", () => face.GetOutline(glyph));
            Assert.Throws<ArgumentOutOfRangeException>("glyphId", () => face.GetAdvance(glyph));
        }
    }

    [Theory]
    [InlineData("DejaVuSans.ttf", 6241)]
    [InlineData("NotoSansMath-Regular.ttf", 5014)]
    public void GlyphIdsRunFromZeroToOneLessThanTheCount(string file, int count)
    {
        var face = LoadFile(file);

        Assert.Equal(count, face.GlyphCount);
        Assert.NotNull(face.GetOutline(0));
        Assert.NotNull(face.GetOutline(count - 1));
        Assert.Throws<ArgumentOutOfRangeException>("glyphId", () => face.GetOutline(-1));
        Assert.Throws<ArgumentOutOfRangeException>("glyphId", () => face.GetOutline(count));
    }

    // The fontTools library read these numbers from the files. U+1D4A9 is a script capital N.
    [Theory]
    [InlineData("DejaVuSans.ttf", 'A', 36)]
    [InlineData("NotoSansMath-Regular.ttf", 'A', 4)]
    [InlineData("NotoSansMath-Regular.ttf", 0x1D4A9, 1347)]
    public void ACharacterInTheMapHasAGlyph(string file, int scalar, int expected)
    {
        Assert.True(LoadFile(file).TryGetGlyphId(new Rune(scalar), out var glyphId));
        Assert.Equal(expected, glyphId);
    }

    [Theory]
    [InlineData("DejaVuSans.ttf", 0x1D4A9)]
    [InlineData("DejaVuSans.ttf", 0)]
    [InlineData("NotoSansMath-Regular.ttf", 0x10FFFF)]
    public void ACharacterThatTheMapLacksGivesFalseAndZero(string file, int scalar)
    {
        var glyphId = -1;

        Assert.False(LoadFile(file).TryGetGlyphId(new Rune(scalar), out glyphId));
        Assert.Equal(0, glyphId);
    }

    [Fact]
    public void AMapToGlyphZeroOrToAGlyphThatTheFontLacksGivesFalseAndZero()
    {
        // The font has glyphs 0 and 1. The map gives A, B and C the glyphs 0, 1 and 2.
        var file = new TrueTypeFile(s_triangle, s_triangle);
        file.Tables["cmap"] = CharacterMap((3, 10, Groups(('A', 'C', 0))));
        var face = file.Load();

        Assert.Equal([(false, 0), (true, 1), (false, 0)], "ABC".EnumerateRunes().Select(Find));

        (bool Found, int GlyphId) Find(Rune scalar)
        {
            var found = face.TryGetGlyphId(scalar, out var glyphId);
            return (found, glyphId);
        }
    }

    private static byte[] Damage(byte[] good, Generator random)
    {
        byte[] bytes = [.. good];
        for (var i = 1 + random.Next(8); i > 0; i--)
        {
            // Aim most changes at the list of tables and at the start of a table. Spread over the whole file, they would
            // hardly ever reach the small tables that the others depend on.
            int tables = good[5];
            var start = new FontSpan(good, null).UInt32(12 + (16 * random.Next(tables)) + 8);
            var at = random.Next(3) switch
            {
                0 => 4 + random.Next(8 + (16 * tables)),
                1 => (int)start + random.Next(60),
                _ => random.Next(good.Length),
            };
            bytes[Math.Min(at, good.Length - 1)] = random.Next(3) switch
            {
                0 => 0xFF,
                1 => 0,
                _ => (byte)random.Next(256),
            };
        }

        return bytes;
    }

    private static void AssertFails(TextDiagnosticCode code, string message, Action action)
    {
        var error = Assert.Throws<TypographyException>(action);
        var diagnostic = Assert.Single(error.Diagnostics);
        Assert.Equal(code, diagnostic.Code);
        Assert.Equal(TextDiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Same(diagnostic, error.PrimaryDiagnostic);
        Assert.Contains(message, diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal(diagnostic.Message, error.Message);
        Assert.Equal((0, 0, null), (diagnostic.Start, diagnostic.Length, diagnostic.Script));
    }

    /// <summary>Writes an outline with a letter for each step, followed by its control point and its end.</summary>
    private static string Text(GlyphOutline outline)
    {
        return string.Join(' ', outline.Segments.Select(segment => segment.Kind == OutlineSegmentKind.Quadratic
            ? FormattableString.Invariant($"Q{segment.Control1X},{segment.Control1Y},{segment.X},{segment.Y}")
            : FormattableString.Invariant($"{(segment.Kind == OutlineSegmentKind.Close ? 'Z' : segment.Kind.ToString()[0])}{segment.X},{segment.Y}")));
    }

    private static void AssertUnreadable(Stream source)
    {
        // The exact type, so that an unreadable stream is not reported as a null one.
        var error = Assert.Throws<ArgumentException>("stream", () => FontFace.Load(source));

        Assert.Contains("cannot be read", error.Message, StringComparison.Ordinal);
    }

    private static FontFace LoadBytes(byte[] bytes)
    {
        return FontFace.Load(new MemoryStream(bytes));
    }

    private static FontFace LoadFile(string file)
    {
        using var stream = File.OpenRead(PathOf(file));
        return FontFace.Load(stream);
    }

    private static string PathOf(string file)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fonts", file);
    }

    private static JsonElement Reference(string file)
    {
        return ReadJson("glyphs.json").GetProperty("fonts").EnumerateArray()
            .Single(font => font.GetProperty("file").GetString() == file);
    }

    private static JsonElement ReadJson(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", file);
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.Clone();
    }

    /// <summary>Numbers that look random and are the same on every run and platform.</summary>
    private sealed class Generator(ulong seed)
    {
        private ulong _state = seed;

        /// <summary>Gets a number from 0 to one less than the limit.</summary>
        public int Next(int limit)
        {
            // SplitMix64, by Sebastiano Vigna, which is in the public domain.
            _state += 0x9E3779B97F4A7C15;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return (int)((z ^ (z >> 31)) % (ulong)limit);
        }
    }

    /// <summary>A stream such as a download: it cannot seek, and each read returns only a few bytes.</summary>
    private sealed class SlowStream(byte[] bytes, int most) : Stream
    {
        public int BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            count = Math.Min(Math.Min(count, most), bytes.Length - BytesRead);
            Array.Copy(bytes, BytesRead, buffer, offset, count);
            BytesRead += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>A stream that knows its length, and whose reads fail at the start or after a few bytes.</summary>
    private sealed class FailingStream(long length, Exception error) : Stream
    {
        public bool Readable { get; init; } = true;

        public int BytesFirst { get; init; }

        public int Reads { get; private set; }

        public bool Closed { get; private set; }

        public override bool CanRead => Readable;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Reads++;
            if (Position >= BytesFirst)
            {
                throw error;
            }

            count = Math.Min(count, BytesFirst - (int)Position);
            Array.Clear(buffer, offset, count);
            Position += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);
        }
    }
}
