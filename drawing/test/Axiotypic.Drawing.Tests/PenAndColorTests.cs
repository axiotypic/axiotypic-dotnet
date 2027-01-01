// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Reflection;

namespace Axiotypic.Drawing.Tests;

public class PenAndColorTests
{
    [Fact]
    public void NamedColorsHaveTheirCssValues()
    {
        var properties = typeof(Colors).GetProperties(BindingFlags.Public | BindingFlags.Static);
        Assert.Equal(18, properties.Length);

        // The framework has the same names and values, except that its transparent color is white.
        Assert.All(properties.Where(property => property.Name != nameof(Colors.Transparent)), property =>
        {
            var expected = System.Drawing.Color.FromName(property.Name);
            Assert.True(expected.IsKnownColor);
            Assert.Equal(new Rgba32(expected.R, expected.G, expected.B, expected.A), property.GetValue(null));
        });
        Assert.Equal(default, Colors.Transparent);
    }

    [Fact]
    public void RgbIsOpaque()
    {
        Assert.Equal(Colors.SteelBlue, Rgba32.FromRgb(70, 130, 180));
        Assert.Equal(new Rgba32(1, 2, 3, 255), Rgba32.FromRgb(blue: 3, green: 2, red: 1));
    }

    [Theory]
    [InlineData("#8B5CF6", 139, 92, 246, 255)]
    [InlineData("#8B5CF6FF", 139, 92, 246, 255)]
    [InlineData("#8B5CF680", 139, 92, 246, 128)]
    [InlineData("#8b5cf680", 139, 92, 246, 128)]
    [InlineData("#8b5Cf6", 139, 92, 246, 255)]
    [InlineData("#01020300", 1, 2, 3, 0)]
    [InlineData("#00000000", 0, 0, 0, 0)]
    public void HexadecimalColorsPutTheAlphaLast(string text, byte red, byte green, byte blue, byte alpha)
    {
        var expected = new Rgba32(red, green, blue, alpha);

        Assert.Equal(expected, Rgba32.ParseHex(text));
        Assert.True(Rgba32.TryParseHex(text, out var color));
        Assert.Equal(expected, color);

        // Read part of a longer text without copying it.
        var longer = $"[{text}]";
        var part = longer.AsSpan(1, longer.Length - 2);
        Assert.Equal(expected, Rgba32.ParseHex(part));
        Assert.True(Rgba32.TryParseHex(part, out color));
        Assert.Equal(expected, color);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("8B5CF6")]
    [InlineData("8B5CF680")]
    [InlineData("08B5CF6")]
    [InlineData("#F80")]
    [InlineData("#F808")]
    [InlineData("#8B5CF")]
    [InlineData("#8B5CF68")]
    [InlineData("#8B5CF6800")]
    [InlineData("#8B5CG6")]
    [InlineData("#8B5CF6-1")]
    [InlineData("#8B5CF6 ")]
    [InlineData("#8B5CF6\n")]
    [InlineData("#8B5CF6\0")]
    [InlineData(" #8B5CF6")]
    [InlineData("#+B5CF6")]
    [InlineData("#8B5CF\uFF16")]
    [InlineData("\uFF038B5CF6")]
    [InlineData("0x8B5CF6")]
    [InlineData("red")]
    public void OtherTextIsNotAHexadecimalColor(string text)
    {
        Assert.False(Rgba32.TryParseHex(text, out var color));
        Assert.Equal(Colors.Transparent, color);
        Assert.False(Rgba32.TryParseHex(text.AsSpan(), out color));
        Assert.Equal(Colors.Transparent, color);
        _ = Assert.Throws<FormatException>(() => Rgba32.ParseHex(text));
        _ = Assert.Throws<FormatException>(() => Rgba32.ParseHex(text.AsSpan()));
    }

    [Fact]
    public void ANullStringIsNotAColor()
    {
        _ = Assert.Throws<ArgumentNullException>("hex", () => Rgba32.ParseHex(null!));
        Assert.False(Rgba32.TryParseHex(null, out var color));
        Assert.Equal(Colors.Transparent, color);
    }

    [Fact]
    public void AListOfStringsCanBeParsedByMethodName()
    {
        string[] texts = ["#FF0000", "#00000000"];

        Assert.Equal([Colors.Red, Colors.Transparent], texts.Select(Rgba32.ParseHex));
    }

    [Theory]
    [InlineData(139, 92, 246, 255, "#8B5CF6")]
    [InlineData(139, 92, 246, 128, "#8B5CF680")]
    [InlineData(139, 92, 246, 254, "#8B5CF6FE")]
    [InlineData(10, 11, 12, 0, "#0A0B0C00")]
    [InlineData(0, 0, 0, 0, "#00000000")]
    public void OnlyAnOpaqueColorIsWrittenWithoutItsAlpha(byte red, byte green, byte blue, byte alpha, string expected)
    {
        Assert.Equal(expected, new Rgba32(red, green, blue, alpha).ToHexString());
    }

    [Fact]
    public void EveryChannelValueSurvivesARoundTrip()
    {
        for (var i = 0; i < 256; i++)
        {
            // Multiplying by an odd number visits every byte, so each channel takes all 256 values in its own order.
            var color = new Rgba32((byte)i, (byte)(3 * i), (byte)(5 * i), (byte)(7 * i));

            Assert.All([color, color with { A = 0 }, color with { A = 255 }], expected =>
            {
                Assert.Equal(expected, Rgba32.ParseHex(expected.ToHexString()));
                Assert.Equal(expected, Rgba32.ParseHex(expected.ToHexString().ToLowerInvariant()));
            });
        }
    }

    [Fact]
    public void AColorKeepsItsConstructionAndEquality()
    {
        var color = new Rgba32(1, 2, 3, 4);

        Assert.Equal(color, new Rgba32(A: 4, B: 3, G: 2, R: 1));
        Assert.Equal(new Rgba32(0, 0, 0, 0), default);
        Assert.Equal(new Rgba32(255, 0, 0, 0), new Rgba32 { R = 255 });
        Assert.Equal(new Rgba32(1, 2, 3, 9), color with { A = 9 });
        Assert.True(color == new Rgba32(1, 2, 3, 4));
        Assert.True(color != Rgba32.FromRgb(1, 2, 3));
    }

    [Fact]
    public void APenStartsWithTheDefaultsOfSvg()
    {
        var pen = new Pen(Colors.Navy, 1.5);

        Assert.Equal(Colors.Navy, pen.Color);
        Assert.Equal(1.5, pen.Width);
        Assert.Equal(LineJoin.Miter, pen.Join);
        Assert.Equal(LineCap.Butt, pen.Cap);
        Assert.Equal(4, pen.MiterLimit);
        Assert.Empty(pen.Dashes);
        Assert.Equal(0, pen.DashPhase);
    }

    [Fact]
    public void APenKeepsItsOptions()
    {
        var pen = new Pen(Colors.Navy, 0)
        {
            Join = LineJoin.Bevel,
            Cap = LineCap.Square,
            MiterLimit = 1,
            Dashes = [4, 0, 1],
            DashPhase = -2,
        };

        Assert.Equal(0, pen.Width);
        Assert.Equal(LineJoin.Bevel, pen.Join);
        Assert.Equal(LineCap.Square, pen.Cap);
        Assert.Equal(1, pen.MiterLimit);
        Assert.Equal([4, 0, 1], pen.Dashes);
        Assert.Equal(10, pen.DashCycle);
        Assert.Equal(-2, pen.DashPhase);
    }

    [Fact]
    public void APenKeepsItsImmutableDashPattern()
    {
        ImmutableArray<double> lengths = [4, 2];
        var pen = new Pen(Colors.Black, 1) { Dashes = lengths };

        Assert.True(lengths == pen.Dashes);
        Assert.Equal(6, pen.DashCycle);
    }

    [Fact]
    public void AnUnsetDashPatternIsSolid()
    {
        var pen = new Pen(Colors.Black, 1) { Dashes = default };

        Assert.False(pen.Dashes.IsDefault);
        Assert.Empty(pen.Dashes);
        Assert.Equal(0, pen.DashCycle);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void APenRejectsBadNumbers(double bad)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("width", () => new Pen(Colors.Black, bad));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(Colors.Black, 1) { MiterLimit = bad });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(Colors.Black, 1) { Dashes = [1, bad] });
    }

    [Fact]
    public void APenRejectsOptionsOutsideTheirLimits()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(Colors.Black, 1) { MiterLimit = 0.999 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(Colors.Black, 1) { DashPhase = double.NaN });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(Colors.Black, 1) { Join = (LineJoin)3 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(Colors.Black, 1) { Cap = (LineCap)3 });
    }

    [Fact]
    public void ADashPatternNeedsAFiniteTotalAboveZero()
    {
        ImmutableArray<double>[] patterns = [[0], [0, 0], [double.MaxValue, double.MaxValue]];

        Assert.All(patterns, pattern =>
            Assert.Throws<ArgumentException>(() => new Pen(Colors.Black, 1) { Dashes = pattern }));
    }
}
