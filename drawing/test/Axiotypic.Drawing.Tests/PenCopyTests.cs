// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class PenCopyTests
{
    // Every option differs from its default. The first test fails if a new option is missing here.
    private static readonly Pen s_custom = new(Colors.Navy, 2)
    {
        Join = LineJoin.Bevel,
        Cap = LineCap.Square,
        MiterLimit = 7,
        Dashes = [3, 1, 2],
        DashPhase = -1.5,
    };

    [Fact]
    public void ACopyKeepsEveryOption()
    {
        var plain = new Pen(default, 0);
        var copy = new Pen(s_custom);
        var fields = typeof(Pen).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.NotEmpty(fields);
        Assert.All(fields, field =>
        {
            Assert.False(
                Equals(field.GetValue(plain), field.GetValue(s_custom)),
                $"Give {field.Name} a value in s_custom that is not the default.");

            // Immutable arrays are equal only if they share their storage.
            Assert.True(Equals(field.GetValue(s_custom), field.GetValue(copy)), $"The copy lost {field.Name}.");
        });
    }

    [Fact]
    public void AnInitializerChangesOnlyItsOptionInTheCopy()
    {
        var shifted = new Pen(s_custom) { DashPhase = 4 };
        Assert.Equal(4, shifted.DashPhase);
        Assert.Equal((LineJoin.Bevel, LineCap.Square, 7, 12), (shifted.Join, shifted.Cap, shifted.MiterLimit, shifted.DashCycle));
        Assert.True(s_custom.Dashes == shifted.Dashes);

        var joined = new Pen(s_custom) { Join = LineJoin.Round, Cap = LineCap.Round, MiterLimit = 1 };
        Assert.Equal((LineJoin.Round, LineCap.Round, 1), (joined.Join, joined.Cap, joined.MiterLimit));
        Assert.Equal((Colors.Navy, 2, -1.5, 12), (joined.Color, joined.Width, joined.DashPhase, joined.DashCycle));

        Assert.Equal((LineJoin.Bevel, LineCap.Square, 7), (s_custom.Join, s_custom.Cap, s_custom.MiterLimit));
        Assert.Equal([3, 1, 2], s_custom.Dashes);
        Assert.Equal((-1.5, 12), (s_custom.DashPhase, s_custom.DashCycle));
    }

    [Fact]
    public void ReplacingTheDashesMeasuresThemAgain()
    {
        // An odd pattern takes two passes to repeat.
        Assert.Equal(12, new Pen(s_custom).DashCycle);
        Assert.Equal(6, new Pen(s_custom) { Dashes = [4, 2] }.DashCycle);
        Assert.Equal(10, new Pen(s_custom) { Dashes = [5] }.DashCycle);
        Assert.Equal(0, new Pen(s_custom) { Dashes = [] }.DashCycle);
        Assert.Equal(0, new Pen(s_custom) { Dashes = default }.DashCycle);
        Assert.Equal(12, s_custom.DashCycle);
    }

    [Fact]
    public void ACopyChecksItsSourceAndItsOptions()
    {
        _ = Assert.Throws<ArgumentNullException>("source", () => new Pen(null!));
        _ = Assert.Throws<ArgumentNullException>("source", () => new Pen(null!) { DashPhase = 1 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(s_custom) { MiterLimit = 0.5 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pen(s_custom) { DashPhase = double.NaN });
        _ = Assert.Throws<ArgumentException>(() => new Pen(s_custom) { Dashes = [0, 0] });
    }

    [Fact]
    public void EachConstructorIsChosenByItsArguments()
    {
        Pen made = new(default, 3);
        Pen copied = new(made);

        Assert.Equal((Colors.Transparent, 3), (copied.Color, copied.Width));
        Assert.Equal(3, new Pen(source: made).Width);
        Assert.Equal(Colors.Red, new Pen(width: 1, color: Colors.Red).Color);
    }

    [Fact]
    public void ACopyIsADifferentPen()
    {
        var copy = new Pen(s_custom);

        Assert.False(s_custom.Equals(copy));
        Assert.False(s_custom == copy);
        Assert.Equal(2, new HashSet<Pen> { s_custom, copy, s_custom }.Count);
    }

    [Fact]
    public void APenSurvivesARoundTripThroughJson()
    {
        Pen[] pens = [s_custom, new(s_custom), new(Colors.Black, 1.5), new(s_custom) { Dashes = [] }];
        Assert.All(pens, pen =>
        {
            var read = JsonSerializer.Deserialize<Pen>(JsonSerializer.Serialize(pen));

            Assert.NotNull(read);
            Assert.Equal((pen.Color, pen.Width, pen.Join, pen.Cap), (read.Color, read.Width, read.Join, read.Cap));
            Assert.Equal((pen.MiterLimit, pen.DashPhase), (read.MiterLimit, read.DashPhase));
            Assert.Equal(pen.Dashes, read.Dashes);
            Assert.Equal(pen.DashCycle, read.DashCycle);
        });
    }

    [Fact]
    public void JsonFromTheLastReleaseStillReads()
    {
        // Version 0.27.0 wrote this.
        var pen = JsonSerializer.Deserialize<Pen>(
            """
            {"Color":{"R":0,"G":0,"B":128,"A":255},"Width":2,"Join":2,"Cap":2,"MiterLimit":7,"Dashes":[3,1,2],"DashPhase":-1.5}
            """);

        Assert.NotNull(pen);
        Assert.Equal((Colors.Navy, 2, LineJoin.Bevel, LineCap.Square), (pen.Color, pen.Width, pen.Join, pen.Cap));
        Assert.Equal((7, -1.5, 12), (pen.MiterLimit, pen.DashPhase, pen.DashCycle));
        Assert.Equal([3, 1, 2], pen.Dashes);
    }

    [Theory]
    [InlineData(new double[] { 4, 2 }, 0, "####..####..####")]
    [InlineData(new double[] { 4, 2 }, 1, "###..####..####.")]
    [InlineData(new double[] { 4, 2 }, 7, "###..####..####.")]
    [InlineData(new double[] { 4, 2 }, -1, ".####..####..###")]
    [InlineData(new double[] { 5, 3, 2 }, 0, "#####...##.....#")]
    [InlineData(new double[] { 3 }, 0, "###...###...###.")]
    [InlineData(new double[0], 5, "################")]
    public void DashesAreInLogicalUnitsAtAnyWidth(double[] dashes, double phase, string expected)
    {
        ImmutableArray<double> pattern = [.. dashes];
        foreach (var width in new[] { 2, 4 })
        {
            var pen = new Pen(new Pen(Colors.Black, width) { Dashes = [9, 9], DashPhase = 3 }) { Dashes = pattern, DashPhase = phase };
            var page = new PictureBuilder(new(16, 4));
            page.DrawLine(new(0, 2), new(16, 2), pen);
            var picture = page.Build();

            Assert.Equal(expected, Row(picture, 1));
            var line = Svg(picture);
            Assert.Equal(!pattern.IsEmpty ? string.Join(' ', pattern) : null, line.Attribute("stroke-dasharray")?.Value);
            Assert.Equal(
                !pattern.IsEmpty && phase != 0 ? phase.ToString(CultureInfo.InvariantCulture) : null,
                line.Attribute("stroke-dashoffset")?.Value);

            // Twice the scale gives dashes and gaps of twice the length.
            var enlarged = new PictureBuilder(new(32, 8));
            enlarged.DrawPicture(picture, Affine2D.CreateScale(2));
            Assert.Equal(string.Concat(expected.Select(mark => new string(mark, 2))), Row(enlarged.Build(), 3));
        }
    }

    [Fact]
    public void ACopiedMiterLimitKeepsASharpCorner()
    {
        // The sine of half the angle is 0.22, so the corner needs a limit of 4.6. Its point then reaches 4.6 units above
        // the path. A lower limit cuts it off 0.2 units above the path.
        var sharp = new Pen(Colors.Black, 2) { MiterLimit = 7 };
        var copied = Corner(new(sharp) { DashPhase = 0 });
        var cut = Corner(new(sharp) { MiterLimit = 4 });

        Assert.Equal("7", Svg(copied).Attribute("stroke-miterlimit")?.Value);
        Assert.Null(Svg(cut).Attribute("stroke-miterlimit"));
        Assert.Equal('#', Row(copied, 7)[10]);
        Assert.Equal('.', Row(cut, 7)[10]);

        static Picture Corner(Pen pen)
        {
            var page = new PictureBuilder(new(20, 30));
            page.DrawPolyline([new(6, 30), new(10.5, 10), new(15, 30)], pen);
            return page.Build();
        }
    }

    private static string Row(Picture picture, int y)
    {
        using var bitmap = Rasterizer.Render(picture, cancellationToken: TestContext.Current.CancellationToken);
        var row = bitmap.GetRowSpan(y);
        var marks = new char[bitmap.Width];
        for (var x = 0; x < marks.Length; x++)
        {
            marks[x] = row[(4 * x) + 3] > 127 ? '#' : '.';
        }

        return new(marks);
    }

    private static XElement Svg(Picture picture)
    {
        using var stream = new MemoryStream();
        SvgWriter.Write(picture, stream);
        stream.Position = 0;
        return Assert.Single(XElement.Load(stream).Descendants(), element => element.Attribute("stroke") is not null);
    }
}
