// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Units;

/// <summary>A case-sensitive unit code. Use <see cref="UnitCatalog"/> to check support for a quantity kind.</summary>
public readonly record struct UnitCode : ISpanFormattable, ISpanParsable<UnitCode>
{
    private readonly string? text;

    private UnitCode(string text) => this.text = text;

    /// <summary>The original code, or the empty string for an uninitialized value.</summary>
    public string Text => text ?? string.Empty;

    /// <summary>Parses a nonempty sequence of visible ASCII characters without trimming it.</summary>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    /// <exception cref="FormatException">The input is empty or contains a space, control or non-ASCII character.</exception>
    public static UnitCode Parse(string s) => Parse(s, null);

    /// <inheritdoc cref="Parse(string)"/>
    /// <param name="s">The code.</param>
    /// <param name="provider">Ignored. A code is the same in every culture.</param>
    public static UnitCode Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s, provider, out var result) ? result : ThrowInvalid();
    }

    /// <summary>Parses a nonempty sequence of visible ASCII characters without trimming it.</summary>
    /// <exception cref="FormatException">The input is empty or contains a space, control or non-ASCII character.</exception>
    public static UnitCode Parse(ReadOnlySpan<char> s) => Parse(s, null);

    /// <inheritdoc cref="Parse(ReadOnlySpan{char})"/>
    /// <param name="s">The code.</param>
    /// <param name="provider">Ignored. A code is the same in every culture.</param>
    public static UnitCode Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
        => TryParse(s, provider, out var result) ? result : ThrowInvalid();

    /// <summary>Checks the characters of a code without interpreting it as a UCUM expression.</summary>
    public static bool TryParse([NotNullWhen(true)] string? s, out UnitCode result) => TryParse(s, null, out result);

    /// <inheritdoc cref="TryParse(string?, out UnitCode)"/>
    /// <param name="s">The code.</param>
    /// <param name="provider">Ignored. A code is the same in every culture.</param>
    /// <param name="result">The code, or the default value if parsing fails.</param>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out UnitCode result)
    {
        if (s is null || !IsValid(s))
        {
            result = default;
            return false;
        }

        result = new UnitCode(s);
        return true;
    }

    /// <summary>Checks the characters of a code without interpreting it as a UCUM expression.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, out UnitCode result) => TryParse(s, null, out result);

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, out UnitCode)"/>
    /// <param name="s">The code.</param>
    /// <param name="provider">Ignored. A code is the same in every culture.</param>
    /// <param name="result">The code, or the default value if parsing fails.</param>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out UnitCode result)
    {
        if (!IsValid(s))
        {
            result = default;
            return false;
        }

        result = new UnitCode(s.ToString());
        return true;
    }

    private static bool IsValid(ReadOnlySpan<char> s) => !s.IsEmpty && !s.ContainsAnyExceptInRange('!', '~');

    private static UnitCode ThrowInvalid() => throw new FormatException("Expected a nonempty code in visible ASCII.");

    /// <inheritdoc/>
    public override string ToString() => Text;

    /// <summary>Returns <see cref="Text"/>, whatever the format and provider.</summary>
    public string ToString(string? format, IFormatProvider? formatProvider) => Text;

    /// <summary>Tries to write <see cref="Text"/> into <paramref name="destination"/>.</summary>
    /// <returns><see langword="true"/> if the text fits; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
        => TryFormat(destination, out charsWritten, default, null);

    /// <summary>Tries to write <see cref="Text"/> into <paramref name="destination"/>, whatever the format and
    /// provider.</summary>
    /// <returns><see langword="true"/> if the text fits; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        var copied = Text.TryCopyTo(destination);
        charsWritten = copied ? Text.Length : 0;
        return copied;
    }
}
