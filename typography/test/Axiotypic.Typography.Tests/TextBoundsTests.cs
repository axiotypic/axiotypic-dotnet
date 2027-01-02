// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Typography.Tests;

public class TextBoundsTests
{
    [Fact]
    public void TheSizeIsTheDistanceBetweenTheEdges()
    {
        var bounds = new TextBounds(-55, -1069, 1260, 293);

        Assert.Equal((1315, 1362), (bounds.Width, bounds.Height));
        Assert.Equal((0, 0), (default(TextBounds).Width, default(TextBounds).Height));
    }

    [Fact]
    public void EdgesInTheWrongOrderGiveANegativeSize()
    {
        var bounds = new TextBounds(1260, 293, -55, -1069);

        Assert.Equal((-1315, -1362), (bounds.Width, bounds.Height));
    }

    [Fact]
    public void ADistanceThatDoubleCannotHoldIsInfinite()
    {
        const double Most = double.MaxValue;

        Assert.Equal((Most, Most), SizeOf(new(0, -Most, Most, 0)));
        Assert.Equal((double.PositiveInfinity, double.PositiveInfinity), SizeOf(new(-Most, -Most, Most, Most)));
        Assert.Equal((double.NegativeInfinity, double.NegativeInfinity), SizeOf(new(Most, Most, -Most, -Most)));

        static (double Width, double Height) SizeOf(TextBounds bounds) => (bounds.Width, bounds.Height);
    }

    [Fact]
    public void JsonHoldsOnlyTheEdges()
    {
        Assert.Equal("""{"Left":1,"Top":2,"Right":4,"Bottom":7}""", JsonSerializer.Serialize(new TextBounds(1, 2, 4, 7)));

        // JSON has no infinity, so a size that a double cannot hold must not stop bounds whose edges are finite.
        var style = new TextStyle(TestFont.Load("NotoSans-Regular.ttf"), 1.4e308);
        var bounds = TextLayout.SingleLine("jgf", style, TestContext.Current.CancellationToken).LayoutBounds;

        Assert.Equal(double.PositiveInfinity, bounds.Width);
        Assert.Equal(bounds, JsonSerializer.Deserialize<TextBounds>(JsonSerializer.Serialize(bounds)));
    }

    [Fact]
    public void TheTextShowsTheSizeAfterTheEdges()
    {
        Assert.Equal(
            "TextBounds { Left = 1, Top = 2, Right = 4, Bottom = 7, Width = 3, Height = 5 }", new TextBounds(1, 2, 4, 7).ToString());
    }
}
