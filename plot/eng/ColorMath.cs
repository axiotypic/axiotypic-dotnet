// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>Whom a color is simulated for.</summary>
internal enum Vision
{
    /// <summary>Full color vision.</summary>
    Normal,

    /// <summary>No response from the cones for long wavelengths.</summary>
    Protan,

    /// <summary>No response from the cones for medium wavelengths.</summary>
    Deutan,

    /// <summary>A strong shift of the cones for short wavelengths.</summary>
    Tritan,
}

/// <summary>A color in CIELAB, relative to the white of sRGB.</summary>
/// <param name="L">The lightness, from 0 for black to 100 for white.</param>
/// <param name="A">From green to red.</param>
/// <param name="B">From blue to yellow.</param>
internal readonly record struct Lab(double L, double A, double B);

/// <summary>Converts, simulates and compares sRGB colors, written as 0xRRGGBB.</summary>
internal static class ColorMath
{
    // The matrix, the transfer function and the CIELAB constants are those of the sample code of CSS Color 4,
    // https://github.com/w3c/csswg-drafts/blob/main/css-color-4/conversions.js.
    private static readonly double[][] _toXyz =
    [
        [506752.0 / 1228815, 87881.0 / 245763, 12673.0 / 70218],
        [87098.0 / 409605, 175762.0 / 245763, 12673.0 / 175545],
        [7918.0 / 409605, 87881.0 / 737289, 1001167.0 / 1053270],
    ];

    // THIRD-PARTY-NOTICES.txt has the licenses of the matrices for color blindness and OKLab.
    //
    // Machado, Oliveira and Fernandes at severity 1.0, as published in colour-science 0.4.7,
    // https://github.com/colour-science/colour/blob/v0.4.7/colour/blindness/datasets/machado2010.py. The matrices apply to linear light
    // here. That library warns that the one for tritan vision is an approximation.
    private static readonly double[][] _protan =
        [[0.152286, 1.052583, -0.204868], [0.114503, 0.786281, 0.099216], [-0.003882, -0.048116, 1.051998]];

    private static readonly double[][] _deutan =
        [[0.367322, 0.860646, -0.227968], [0.280085, 0.672501, 0.047413], [-0.011820, 0.042940, 0.968881]];

    private static readonly double[][] _tritan =
        [[1.255528, -0.076749, -0.178779], [-0.078411, 0.930809, 0.147602], [0.004733, 0.691367, 0.303900]];

    // The inverse of OKLab by Björn Ottosson, whose code has the MIT license,
    // https://github.com/bottosson/bottosson.github.io/blob/7561fbab5/misc/ok_color.h.
    private static readonly double[][] _fromOklab =
        [[1, 0.3963377774, 0.2158037573], [1, -0.1055613458, -0.0638541728], [1, -0.0894841775, -1.2914855480]];

    private static readonly double[][] _fromCones =
        [[4.0767416621, -3.3077115913, 0.2309699292], [-1.2684380046, 2.6097574011, -0.3413193965], [-0.0041960863, -0.7034186147, 1.7076147010]];

    /// <summary>Converts a color as a reader with the given vision sees it.</summary>
    public static Lab ToLab(int color, Vision vision = Vision.Normal)
    {
        var light = ToLight(color);
        if (vision != Vision.Normal)
        {
            var matrix = vision switch { Vision.Protan => _protan, Vision.Deutan => _deutan, _ => _tritan };
            light = [.. Multiply(matrix, light).Select(value => Math.Clamp(value, 0, 1))];
        }

        var xyz = Multiply(_toXyz, light);
        var (x, y, z) = (Curve(xyz[0] / _toXyz[0].Sum()), Curve(xyz[1]), Curve(xyz[2] / _toXyz[2].Sum()));
        return new((116 * y) - 16, 500 * (x - y), 200 * (y - z));

        static double Curve(double value) => value > 216.0 / 24389 ? Math.Cbrt(value) : ((24389.0 / 27 * value) + 16) / 116;
    }

    /// <summary>Finds the contrast ratio that WCAG 2 defines, from 1 to 21.</summary>
    /// <remarks>
    /// Success criterion 1.4.11 asks for at least 3 for the parts of a graphic that a reader needs. See
    /// https://github.com/w3c/wcag/blob/main/guidelines/sc/21/non-text-contrast.html.
    /// </remarks>
    public static double Contrast(int first, int second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

        // WCAG rounds the coefficients to four decimals, which can decide a ratio close to 3. The formula is in
        // https://github.com/w3c/wcag/blob/main/guidelines/terms/20/relative-luminance.html.
        static double Luminance(int color)
        {
            var light = ToLight(color);
            return (0.2126 * light[0]) + (0.7152 * light[1]) + (0.0722 * light[2]);
        }
    }

    /// <summary>Finds the CIEDE2000 difference between two colors.</summary>
    /// <remarks>
    /// The tests compare it with the 34 pairs of Sharma, Wu and Dalal, as scikit-image publishes them in
    /// https://github.com/scikit-image/scikit-image/blob/v0.26.0/tests/skimage/color/ciede2000_test_data.txt.
    /// </remarks>
    public static double Difference(Lab first, Lab second)
    {
        const double Pow25To7 = 6103515625;
        var chroma = Math.Pow((Length(first.A, first.B) + Length(second.A, second.B)) / 2, 7);
        var stretch = 1 + (0.5 * (1 - Math.Sqrt(chroma / (chroma + Pow25To7))));
        var (a1, a2) = (first.A * stretch, second.A * stretch);
        var (c1, c2) = (Length(a1, first.B), Length(a2, second.B));
        var (h1, h2) = (Hue(a1, first.B), Hue(a2, second.B));
        var gray = c1 * c2 == 0;

        // The two hues can lie on either side of zero.
        var turn = gray ? 0 : h2 - h1;
        turn += turn > 180 ? -360 : turn < -180 ? 360 : 0;
        var mean = gray ? h1 + h2
            : Math.Abs(h1 - h2) <= 180 ? (h1 + h2) / 2
            : h1 + h2 < 360 ? (h1 + h2 + 360) / 2
            : (h1 + h2 - 360) / 2;

        var lightness = second.L - first.L;
        var strength = c2 - c1;
        var hue = 2 * Math.Sqrt(c1 * c2) * Sin(turn / 2);
        var middle = Math.Pow(((first.L + second.L) / 2) - 50, 2);
        var c = (c1 + c2) / 2;
        var t = 1 - (0.17 * Cos(mean - 30)) + (0.24 * Cos(2 * mean)) + (0.32 * Cos((3 * mean) + 6)) - (0.20 * Cos((4 * mean) - 63));
        lightness /= 1 + (0.015 * middle / Math.Sqrt(20 + middle));
        strength /= 1 + (0.045 * c);
        hue /= 1 + (0.015 * c * t);
        var seventh = Math.Pow(c, 7);
        var rotation = -2 * Math.Sqrt(seventh / (seventh + Pow25To7)) * Sin(60 * Math.Exp(-Math.Pow((mean - 275) / 25, 2)));
        return Math.Sqrt((lightness * lightness) + (strength * strength) + (hue * hue) + (rotation * strength * hue));

        static double Length(double a, double b) => Math.Sqrt((a * a) + (b * b));

        static double Hue(double a, double b)
        {
            var degrees = a == 0 && b == 0 ? 0 : Math.Atan2(b, a) * 180 / Math.PI;
            return degrees < 0 ? degrees + 360 : degrees;
        }

        static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);

        static double Cos(double degrees) => Math.Cos(degrees * Math.PI / 180);
    }

    /// <summary>Finds the color with a given CIELAB lightness and OKLab hue, as strong as asked or as strong as sRGB allows.</summary>
    /// <param name="lightness">The CIELAB lightness.</param>
    /// <param name="a">The green to red coordinate of OKLab.</param>
    /// <param name="b">The blue to yellow coordinate of OKLab.</param>
    public static int FindColor(double lightness, double a, double b)
    {
        const int Attempts = 400;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var share = 1 - ((double)attempt / (Attempts - 1));
            var (low, high) = (0.0, 1.0);
            for (var i = 0; i < 50; i++)
            {
                var middle = (low + high) / 2;
                (low, high) = Lightness(FromOklab(middle, a * share, b * share)) < lightness ? (middle, high) : (low, middle);
            }

            var light = FromOklab((low + high) / 2, a * share, b * share);
            if (light.Min() >= -1e-6 && light.Max() <= 1 + 1e-6)
            {
                return (Encode(light[0]) << 16) | (Encode(light[1]) << 8) | Encode(light[2]);
            }
        }

        throw new ArgumentOutOfRangeException(nameof(lightness), lightness, "Use a lightness from 0 to 100.");

        static double Lightness(double[] light)
        {
            var y = Multiply(_toXyz, light)[1];
            return y > 216.0 / 24389 ? (116 * Math.Cbrt(y)) - 16 : 24389.0 / 27 * y;
        }

        static double[] FromOklab(double l, double a, double b) =>
            Multiply(_fromCones, [.. Multiply(_fromOklab, [l, a, b]).Select(value => value * value * value)]);

        static int Encode(double light)
        {
            var value = Math.Clamp(light, 0, 1);
            return (int)Math.Round(255 * (value <= 0.0031308 ? 12.92 * value : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055));
        }
    }

    private static double[] ToLight(int color)
    {
        return [Decode(color >> 16), Decode(color >> 8), Decode(color)];

        static double Decode(int bits)
        {
            var value = (bits & 255) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }

    private static double[] Multiply(double[][] matrix, double[] vector) =>
        [.. matrix.Select(row => (row[0] * vector[0]) + (row[1] * vector[1]) + (row[2] * vector[2]))];
}
