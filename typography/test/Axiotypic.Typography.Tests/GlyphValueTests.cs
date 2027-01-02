// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Typography.Tests;

/// <summary>Checks the values that layout and outlines give out, which callers read but do not make.</summary>
public class GlyphValueTests
{
    [Theory]
    [InlineData(typeof(PositionedGlyph))]
    [InlineData(typeof(OutlineSegment))]
    public void OnlyTheLibraryMakesAValue(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        // Every struct also has a default value, which no type can prevent.
        Assert.Empty(type.GetConstructors());
        Assert.DoesNotContain(type.GetProperties(), property => property.SetMethod is { IsPublic: true });
        Assert.Null(type.GetMethod("Deconstruct", BindingFlags.Public | BindingFlags.Instance));
    }

    [Fact]
    public void GlyphsAreEqualOnlyIfEveryPropertyIs()
    {
        PositionedGlyph Glyph(int changed) => new(
            changed == 0 ? 9 : 1,
            changed == 1 ? 9 : 2,
            changed == 2 ? 9 : 3,
            changed == 3 ? 9 : 4,
            changed == 4 ? 9 : 5,
            changed == 5 ? 9 : 6,
            isHidden: changed == 6);

        AssertDistinct(Glyph, typeof(PositionedGlyph).GetProperties().Length);
    }

    [Fact]
    public void SegmentsAreEqualOnlyIfEveryPropertyIs()
    {
        OutlineSegment Segment(int changed) => new(
            changed == 0 ? OutlineSegmentKind.Quadratic : OutlineSegmentKind.Cubic,
            changed == 1 ? 9 : 1,
            changed == 2 ? 9 : 2,
            changed == 3 ? 9 : 3,
            changed == 4 ? 9 : 4,
            changed == 5 ? 9 : 5,
            changed == 6 ? 9 : 6);

        AssertDistinct(Segment, typeof(OutlineSegment).GetProperties().Length);
    }

    [Fact]
    public void TheDefaultGlyphIsGlyphZeroAndIsVisible()
    {
        Assert.Equal(new PositionedGlyph(0, 0, 0, 0, 0, 0, isHidden: false), default);
    }

    [Fact]
    public void TheDefaultSegmentIsAMoveToZero()
    {
        Assert.Equal(new OutlineSegment(OutlineSegmentKind.Move, 0, 0, 0, 0, 0, 0), default);
    }

    [Fact]
    public void AHiddenGlyphKeepsItsNumbersAndItsText()
    {
        // The space without width has no advance. DejaVu Sans draws the letters with glyphs 36 and 57.
        var line = TextLayout.SingleLine(
            "A\u200BV", new(DejaVuSans.Regular, size: 2048), TestContext.Current.CancellationToken);

        var run = Assert.Single(line.Runs);
        Assert.Equal([false, true, false], run.Glyphs.Select(glyph => glyph.IsHidden));
        Assert.Equal((36, 57), (run.Glyphs[0].GlyphId, run.Glyphs[2].GlyphId));
        Assert.Equal((run.Glyphs[2].OriginX, 0), (run.Glyphs[1].OriginX, run.Glyphs[1].Advance));
        Assert.Equal(new(1, 1), run.TextRanges[1]);
    }

    [Fact]
    public void AnOutlineLeavesUnusedControlPointsAtZero()
    {
        var face = DejaVuSans.Regular;
        var segments = Enumerable.Range(0, 200).SelectMany(glyph => face.GetOutline(glyph).Segments).ToArray();

        // A TrueType font has no cubic curves.
        Assert.Equal(
            [OutlineSegmentKind.Move, OutlineSegmentKind.Line, OutlineSegmentKind.Quadratic, OutlineSegmentKind.Close],
            segments.Select(segment => segment.Kind).Distinct().Order());
        Assert.All(segments, segment => Assert.Equal((0, 0), (segment.Control2X, segment.Control2Y)));
        Assert.All(
            segments.Where(segment => segment.Kind != OutlineSegmentKind.Quadratic),
            segment => Assert.Equal((0, 0), (segment.Control1X, segment.Control1Y)));
    }

    [Fact]
    public void AGlyphCanBeWrittenAsJsonButNotRead()
    {
        // Version 0.28.0 wrote this text and could read it.
        const string json =
            """{"GlyphId":57,"OriginX":1270,"OriginY":0,"OffsetX":1,"OffsetY":2,"Advance":1401,"IsHidden":false}""";

        AssertOnlyWrites(json, new PositionedGlyph(57, 1270, 0, 1, 2, 1401, isHidden: false));
    }

    [Fact]
    public void ASegmentCanBeWrittenAsJsonButNotRead()
    {
        // Version 0.28.0 wrote this text and could read it.
        const string json =
            """{"Kind":2,"X":457.5,"Y":1192,"Control1X":587,"Control1Y":1356,"Control2X":0,"Control2Y":0}""";

        AssertOnlyWrites(json, new OutlineSegment(OutlineSegmentKind.Quadratic, 457.5, 1192, 587, 1356, 0, 0));
    }

    private static void AssertOnlyWrites<T>(string json, T value)
        where T : struct
    {
        Assert.Equal(json, JsonSerializer.Serialize(value));

        var error = Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<T>(json));
        Assert.Contains(typeof(T).Name, error.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<T[]>($"[{json}]"));
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<T?>(json));
    }

    // Makes the value with no property changed, and then with each one changed in turn.
    private static void AssertDistinct<T>(Func<int, T> create, int properties)
        where T : struct, IEquatable<T>
    {
        Assert.Equal(7, properties);
        Assert.Equal(create(-1), create(-1));
        Assert.Equal(create(-1).GetHashCode(), create(-1).GetHashCode());
        Assert.Equal(1 + properties, Enumerable.Range(-1, 1 + properties).Select(create).Distinct().Count());
    }
}
