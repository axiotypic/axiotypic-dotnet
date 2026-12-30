// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Engineering;

namespace Axiotypic.Plot.Tests;

public class ColorLevelsTests
{
    public static TheoryData<bool, bool> Scales => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    [Theory]
    [MemberData(nameof(Scales))]
    public void TheScriptGivesTheStopsOfTheLibrary(bool hasMiddle, bool dark)
    {
        var expected = hasMiddle ? ColorScales.AroundMiddle(dark) : ColorScales.LowToHigh(dark);

        Assert.Equal(expected.Select(Hex), Stops(hasMiddle, dark).Select(Hex));
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void EachScaleMeetsTheLimitsSetBeforeItWasMeasured(bool hasMiddle, bool dark)
    {
        var measures = ColorScaleMeasures.Measure(Stops(hasMiddle, dark), Page(dark), hasMiddle);

        Assert.InRange(measures.UnevenStep, 0, ColorScaleMeasures.MaxUnevenStep);
        Assert.Equal(4, measures.Neighbors.Length);
        Assert.All(measures.Neighbors, difference => Assert.True(difference >= ColorScaleMeasures.MinNeighbors, $"{difference}"));
        Assert.True(measures.Contrast >= ColorScaleMeasures.MinContrast, $"{measures.Contrast}");
        if (hasMiddle)
        {
            Assert.InRange(measures.Mirror, 0, ColorScaleMeasures.MaxMirror);
            Assert.True(measures.Sides >= ColorScaleMeasures.MinSides, $"{measures.Sides}");
        }
    }

    [Fact]
    public void TheTableInTheNotesHasTheMeasurements()
    {
        // A separate Python program, with the color differences of scikit-image, gave the same differences and contrasts. An error in
        // a matrix can still meet the limits, but it changes one of these numbers.
        var measures = new[] { (false, false), (false, true), (true, false), (true, true) }
            .Select(scale => ColorScaleMeasures.Measure(Stops(scale.Item1, scale.Item2), Page(scale.Item2), scale.Item1)).ToArray();
        string[] expected =
        [
            Row($"at most {100 * ColorScaleMeasures.MaxUnevenStep}%", measure => $"{100 * measure.UnevenStep:F1}%"),
            .. Enum.GetValues<Vision>().Select(vision => Row(
                $"at least {ColorScaleMeasures.MinNeighbors:F1}", measure => $"{measure.Neighbors[(int)vision]:F2}")),
            Row($"at least {ColorScaleMeasures.MinContrast}", measure => $"{measure.Contrast:F2}"),
            Row($"at most {ColorScaleMeasures.MaxMirror}", measure => $"{measure.Mirror:F2}", onlyMiddle: true),
            Row($"at least {ColorScaleMeasures.MinSides}", measure => $"{measure.Sides:F1}", onlyMiddle: true),
        ];

        var rows = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Color-scales.md"))
            .Where(line => line.StartsWith('|', StringComparison.Ordinal)).Skip(2)
            .Select(line => string.Join('|', line.Split('|')[2..7].Select(cell => cell.Trim())));

        Assert.Equal(expected, rows);

        string Row(FormattableString limit, Func<ColorScaleMeasures, FormattableString> write, bool onlyMiddle = false) =>
            string.Join('|', measures.Select((measure, i) => onlyMiddle && i < 2 ? "" : FormattableString.Invariant(write(measure)))
                .Prepend(FormattableString.Invariant(limit)));
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void LightnessMovesAwayFromThePageAtEveryLevel(bool hasMiddle, bool dark)
    {
        var levels = ColorLevels.Get(hasMiddle, Theme(dark));
        var lightness = Enumerable.Range(0, 257).Select(level => ColorMath.ToLab(ToInt(levels[level])).L).ToArray();

        // Rounding to bytes can undo a step between two levels by a small part of a unit. It cannot do so between two stops.
        for (var level = 1; level <= ColorLevels.Last; level++)
        {
            Assert.True(Sign(level) * (lightness[level] - lightness[level - 1]) > -0.1, $"level {level}");
        }

        for (var level = 16; level <= ColorLevels.Last; level += 16)
        {
            Assert.True(Sign(level) * (lightness[level] - lightness[level - 16]) > 0, $"stop {level / 16}");
        }

        int Sign(int level) => dark == (!hasMiddle || level > ColorLevels.Middle) ? 1 : -1;
    }

    [Fact]
    public void ARainbowDoesNotChangeEvenlyInLightness()
    {
        // The colormap jet of Matplotlib at 17 even positions.
        int[] rainbow =
        [
            0x000080, 0x0000c8, 0x0000ff, 0x0040ff, 0x0080ff, 0x00c0ff, 0x16ffe1, 0x49ffad, 0x7dff7a,
            0xb1ff46, 0xe4ff13, 0xffd000, 0xff9400, 0xff5900, 0xff1e00, 0xc40000, 0x800000,
        ];

        var measures = ColorScaleMeasures.Measure(rainbow, ColorScales.LightPage, hasMiddle: false);

        Assert.True(measures.UnevenStep > ColorScaleMeasures.MaxUnevenStep);
        Assert.True(measures.Contrast < ColorScaleMeasures.MinContrast);
    }

    [Fact]
    public void GreenAndRedSidesOfOneLightnessLookAlikeWithoutTheMediumCones()
    {
        int[] sides =
        [
            0x005312, 0x005d15, 0x016718, 0x157123, 0x38783c, 0x517e52, 0x678567, 0x7c8b7c, 0x919191,
            0x98827f, 0x9e736d, 0xa2635b, 0xa55248, 0xa73f35, 0x9c352c, 0x922a23, 0x871f1a,
        ];

        var measures = ColorScaleMeasures.Measure(sides, ColorScales.LightPage, hasMiddle: true);

        Assert.InRange(measures.Mirror, 0, ColorScaleMeasures.MaxMirror);
        Assert.True(measures.Sides < ColorScaleMeasures.MinSides, $"{measures.Sides}");
    }

    [Fact]
    public void ContrastUsesTheCoefficientsOfWcag()
    {
        // WCAG gives 2.999862 for this blue on white. The matrix that CIELAB needs differs in the fifth decimal and gives 3.000007.
        var contrast = ColorMath.Contrast(0x089cee, 0xffffff);

        Assert.Equal(2.999862, contrast, 1e-6);
        Assert.True(contrast < ColorScaleMeasures.MinContrast);
        Assert.Equal(21, ColorMath.Contrast(0x000000, 0xffffff), 1e-12);
    }

    [Fact]
    public void LevelsBetweenTwoStopsMixThemInWholeNumbers()
    {
        var levels = ColorLevels.Get(hasMiddle: false, PlotTheme.Light);

        // Halfway from (175, 141, 68) to (162, 135, 74) is (168.5, 138, 71), and a tie rounds up.
        Assert.Equal(new Rgba32(169, 138, 71, 255), levels[8]);

        // A quarter of the way is (171.75, 139.5, 69.5).
        Assert.Equal(new Rgba32(172, 140, 70, 255), levels[4]);
        Assert.Equal(new Rgba32(0x00, 0x29, 0x4c, 255), levels[ColorLevels.Last]);
    }

    // The 34 pairs of Sharma, Wu and Dalal, from the test data of scikit-image. THIRD-PARTY-NOTICES.txt has its license.
    [Theory]
    [InlineData(50, 2.6772, -79.7751, 50, 0, -82.7485, 2.0425)]
    [InlineData(50, 3.1571, -77.2803, 50, 0, -82.7485, 2.8615)]
    [InlineData(50, 2.8361, -74.02, 50, 0, -82.7485, 3.4412)]
    [InlineData(50, -1.3802, -84.2814, 50, 0, -82.7485, 1)]
    [InlineData(50, -1.1848, -84.8006, 50, 0, -82.7485, 1)]
    [InlineData(50, -0.9009, -85.5211, 50, 0, -82.7485, 1)]
    [InlineData(50, 0, 0, 50, -1, 2, 2.3669)]
    [InlineData(50, -1, 2, 50, 0, 0, 2.3669)]
    [InlineData(50, 2.49, -0.001, 50, -2.49, 0.0009, 7.1792)]
    [InlineData(50, 2.49, -0.001, 50, -2.49, 0.001, 7.1792)]
    [InlineData(50, 2.49, -0.001, 50, -2.49, 0.0011, 7.2195)]
    [InlineData(50, 2.49, -0.001, 50, -2.49, 0.0012, 7.2195)]
    [InlineData(50, -0.001, 2.49, 50, 0.0009, -2.49, 4.8045)]
    [InlineData(50, -0.001, 2.49, 50, 0.001, -2.49, 4.8045)]
    [InlineData(50, -0.001, 2.49, 50, 0.0011, -2.49, 4.7461)]
    [InlineData(50, 2.5, 0, 50, 0, -2.5, 4.3065)]
    [InlineData(50, 2.5, 0, 73, 25, -18, 27.1492)]
    [InlineData(50, 2.5, 0, 61, -5, 29, 22.8977)]
    [InlineData(50, 2.5, 0, 56, -27, -3, 31.903)]
    [InlineData(50, 2.5, 0, 58, 24, 15, 19.4535)]
    [InlineData(50, 2.5, 0, 50, 3.1736, 0.5854, 1)]
    [InlineData(50, 2.5, 0, 50, 3.2972, 0, 1)]
    [InlineData(50, 2.5, 0, 50, 1.8634, 0.5757, 1)]
    [InlineData(50, 2.5, 0, 50, 3.2592, 0.335, 1)]
    [InlineData(60.2574, -34.0099, 36.2677, 60.4626, -34.1751, 39.4387, 1.2644)]
    [InlineData(63.0109, -31.0961, -5.8663, 62.8187, -29.7946, -4.0864, 1.263)]
    [InlineData(61.2901, 3.7196, -5.3901, 61.4292, 2.248, -4.962, 1.8731)]
    [InlineData(35.0831, -44.1164, 3.7933, 35.0232, -40.0716, 1.5901, 1.8645)]
    [InlineData(22.7233, 20.0904, -46.694, 23.0331, 14.973, -42.5619, 2.0373)]
    [InlineData(36.4612, 47.858, 18.3852, 36.2715, 50.5065, 21.2231, 1.4146)]
    [InlineData(90.8027, -2.0831, 1.441, 91.1528, -1.6435, 0.0447, 1.4441)]
    [InlineData(90.9257, -0.5406, -0.9208, 88.6381, -0.8985, -0.7239, 1.5381)]
    [InlineData(6.7747, -0.2908, -2.4247, 5.8714, -0.0985, -2.2286, 0.6377)]
    [InlineData(2.0776, 0.0795, -1.135, 0.9033, -0.0636, -0.5514, 0.9082)]
    public void TheColorDifferenceAgreesWithThePublishedPairs(
        double l1, double a1, double b1, double l2, double a2, double b2, double expected)
    {
        var (first, second) = (new Lab(l1, a1, b1), new Lab(l2, a2, b2));

        // The published values have four decimals.
        Assert.Equal(expected, ColorMath.Difference(first, second), 0.5001e-4);
        Assert.Equal(expected, ColorMath.Difference(second, first), 0.5001e-4);
    }

    private static int[] Stops(bool hasMiddle, bool dark)
    {
        var levels = ColorLevels.Get(hasMiddle, Theme(dark));
        return [.. Enumerable.Range(0, 17).Select(stop => ToInt(levels[16 * stop]))];
    }

    private static PlotTheme Theme(bool dark) => dark ? PlotTheme.Dark : PlotTheme.Light;

    // The page that Plot paints must be the one that the script measures.
    private static int Page(bool dark)
    {
        var page = ToInt(PanelPainter.Background(Theme(dark)));
        Assert.Equal(dark ? ColorScales.DarkPage : ColorScales.LightPage, page);
        return page;
    }

    private static int ToInt(Rgba32 color) => (color.R << 16) | (color.G << 8) | color.B;

    private static string Hex(int color) => $"{color:x6}";
}
