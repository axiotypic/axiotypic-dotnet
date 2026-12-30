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
