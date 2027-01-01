// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Drawing;

/// <summary>An sRGB color with straight alpha: the color channels are not multiplied by the alpha.</summary>
/// <remarks>
/// The four bytes are in this order in memory. In C#, <c>default(Rgba32)</c> is <see cref="Colors.Transparent"/>.
/// </remarks>
/// <param name="R">The amount of red.</param>
/// <param name="G">The amount of green.</param>
/// <param name="B">The amount of blue.</param>
/// <param name="A">The opacity. Zero is invisible and 255 hides whatever is behind.</param>
public readonly record struct Rgba32(byte R, byte G, byte B, byte A)
{
    /// <summary>Creates an opaque color.</summary>
    /// <param name="red">The amount of red.</param>
    /// <param name="green">The amount of green.</param>
    /// <param name="blue">The amount of blue.</param>
    public static Rgba32 FromRgb(byte red, byte green, byte blue) => new(red, green, blue, 255);

    /// <summary>Reads a color written as <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, in upper or lower case.</summary>
    /// <remarks>
    /// Six digits give an opaque color. The last two of eight digits are the alpha, as in CSS, Matplotlib and R. The text
    /// needs the number sign and can hold nothing else, not even spaces. Short CSS forms such as <c>#F80</c> are not
    /// supported. Some .NET libraries put the alpha first. This method cannot detect that order.
    /// </remarks>
    /// <param name="hex">The text to read.</param>
    /// <exception cref="FormatException">The text is not in one of the two forms.</exception>
    public static Rgba32 ParseHex(ReadOnlySpan<char> hex)
    {
        return TryParseHex(hex, out var color)
            ? color
            : throw new FormatException("Write the color as #RRGGBB or #RRGGBBAA, using hexadecimal digits.");
    }

    /// <inheritdoc cref="ParseHex(ReadOnlySpan{char})"/>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    public static Rgba32 ParseHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);

        return ParseHex(hex.AsSpan());
    }

    /// <summary>Reads a color as <see cref="ParseHex(ReadOnlySpan{char})"/> does, but returns false if the text is not in a supported form.</summary>
    /// <param name="hex">The text to read.</param>
    /// <param name="color">The color, or <see cref="Colors.Transparent"/> if the method returns false.</param>
    public static bool TryParseHex(ReadOnlySpan<char> hex, out Rgba32 color)
    {
        // Six digits leave the last byte opaque.
        Span<byte> channels = [0, 0, 0, 255];
        if (hex.Length is 7 or 9
            && hex[0] == '#'
            && Convert.FromHexString(hex[1..], channels, out _, out _) == OperationStatus.Done)
        {
            color = new(channels[0], channels[1], channels[2], channels[3]);
            return true;
        }

        color = default;
        return false;
    }

    /// <summary>
    /// Reads a color as <see cref="ParseHex(string)"/> does, but returns false if the text is null or not in a supported form.
    /// </summary>
    /// <param name="hex">The text to read.</param>
    /// <param name="color">The color, or <see cref="Colors.Transparent"/> if the method returns false.</param>
    public static bool TryParseHex([NotNullWhen(true)] string? hex, out Rgba32 color) => TryParseHex(hex.AsSpan(), out color);

    /// <summary>Writes the color in upper case, as <c>#RRGGBB</c> if it is opaque and as <c>#RRGGBBAA</c> if not.</summary>
    /// <remarks><see cref="ParseHex(string)"/> reads the same color back, even the hidden red, green and blue of a transparent one.</remarks>
    public string ToHexString() => A == 255 ? $"#{R:X2}{G:X2}{B:X2}" : $"#{R:X2}{G:X2}{B:X2}{A:X2}";
}
