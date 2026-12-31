// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>The recipes for the default color scales of Plot. Each has 17 stops from the lowest value to the highest.</summary>
internal static class ColorScales
{
    public const int LightPage = 0xffffff;
    public const int DarkPage = 0x1a1f28;

    // Hues in degrees of OKLab.
    private const double Blue = 250;
    private const double Yellow = 85;
    private const double Orange = 50;

    /// <summary>Gets a scale with even steps of lightness between two colors. Higher values are further from the page.</summary>
    public static int[] LowToHigh(bool dark)
    {
        var (from, to) = dark
            ? ((L: 47.0, Chroma: 0.12, Hue: Blue), (L: 91.0, Chroma: 0.15, Hue: Yellow))
            : ((L: 60.5, Chroma: 0.10, Hue: Yellow), (L: 16.0, Chroma: 0.12, Hue: Blue));
        var (start, end) = (Split(from.Chroma, from.Hue), Split(to.Chroma, to.Hue));
        return [.. Enumerable.Range(0, 17).Select(stop =>
        {
            var share = stop / 16.0;
            return ColorMath.FindColor(
                from.L + ((to.L - from.L) * share),
                (start.A * (1 - share)) + (end.A * share),
                (start.B * (1 - share)) + (end.B * share));
        })];
    }

    /// <summary>Gets a scale from blue through gray to orange. Values further from the middle are further from the page.</summary>
    public static int[] AroundMiddle(bool dark)
    {
        var (middle, end, chroma) = dark ? (47.0, 87.0, 0.13) : (60.0, 24.0, 0.16);
        return [.. Enumerable.Range(-8, 17).Select(stop =>
        {
            // The color reaches its full strength before the end, so that weak values already show their side.
            var distance = Math.Abs(stop) / 8.0;
            var (a, b) = Split(chroma * Math.Min(1, 1.6 * distance), stop < 0 ? Blue : Orange);
            return ColorMath.FindColor(middle + ((end - middle) * distance), a, b);
        })];
    }

    private static (double A, double B) Split(double chroma, double hue) =>
        (chroma * Math.Cos(hue * Math.PI / 180), chroma * Math.Sin(hue * Math.PI / 180));
}

/// <summary>What a reader needs from a color scale, measured on nine of its stops.</summary>
/// <param name="UnevenStep">The furthest that a step of lightness is from the average step, as a share of that average.</param>
/// <param name="Neighbors">The smallest CIEDE2000 difference between neighbors, for each <see cref="Vision"/>.</param>
/// <param name="Contrast">The smallest contrast ratio of a stop with the page.</param>
/// <param name="Mirror">The largest difference in lightness between two stops equally far from the middle.</param>
/// <param name="Sides">The smallest CIEDE2000 difference between two such stops, over every <see cref="Vision"/>.</param>
internal sealed record ColorScaleMeasures(double UnevenStep, double[] Neighbors, double Contrast, double Mirror, double Sides)
{
    // Color-scales.md explains these. The contrast is a WCAG level. The other four are our judgment, set before measuring.
    public const double MaxUnevenStep = 0.25;
    public const double MinNeighbors = 3;
    public const double MinContrast = 3;
    public const double MaxMirror = 2;
    public const double MinSides = 10;

    /// <summary>Measures 17 stops on a page.</summary>
    /// <param name="stops">The stops, as 0xRRGGBB.</param>
    /// <param name="page">The color of the page.</param>
    /// <param name="hasMiddle">Whether the lightness turns at the middle stop.</param>
    public static ColorScaleMeasures Measure(IReadOnlyList<int> stops, int page, bool hasMiddle)
    {
        var visions = Enum.GetValues<Vision>();
        int[] nine = [.. stops.Where((_, stop) => stop % 2 == 0)];
        double[] light = [.. nine.Select(color => ColorMath.ToLab(color).L)];
        double[] steps = [.. light.Zip(light.Skip(1), (from, to) => to - from)];
        var uneven = hasMiddle ? Math.Max(Uneven(steps[..4]), Uneven(steps[4..])) : Uneven(steps);
        double[] neighbors = [.. visions.Select(vision =>
            nine.Zip(nine.Skip(1), (from, to) => Difference(from, to, vision)).Min())];
        var mirror = Enumerable.Range(1, 4).Max(i => Math.Abs(light[4 - i] - light[4 + i]));
        var sides = visions.Min(vision => Enumerable.Range(1, 4).Min(i => Difference(nine[4 - i], nine[4 + i], vision)));
        return new(uneven, neighbors, stops.Min(color => ColorMath.Contrast(color, page)), mirror, sides);

        static double Uneven(double[] steps)
        {
            var average = steps.Average();
            return steps.Max(step => Math.Abs((step / average) - 1));
        }

        static double Difference(int from, int to, Vision vision) =>
            ColorMath.Difference(ColorMath.ToLab(from, vision), ColorMath.ToLab(to, vision));
    }
}
