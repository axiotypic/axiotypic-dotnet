// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>A case-sensitive unit code. Use <see cref="UnitCatalogue"/> to check support for a quantity kind.</summary>
public readonly record struct UnitCode
{
    private readonly string? text;

    private UnitCode(string text) => this.text = text;

    /// <summary>The original code, or the empty string for an uninitialised value.</summary>
    public string Text => text ?? string.Empty;

    /// <summary>Parses a nonempty sequence of visible ASCII characters without trimming it.</summary>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    /// <exception cref="FormatException">The input is empty or contains a space, control or non-ASCII character.</exception>
    public static UnitCode Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TryParse(text, out var code) ? code : throw new FormatException("Expected a nonempty code in visible ASCII.");
    }

    /// <summary>Checks the characters of a code without interpreting it as a UCUM expression.</summary>
    public static bool TryParse(string? text, out UnitCode code)
    {
        if (string.IsNullOrEmpty(text) || text.AsSpan().ContainsAnyExceptInRange('!', '~'))
        {
            code = default;
            return false;
        }

        code = new UnitCode(text);
        return true;
    }

    /// <inheritdoc/>
    public override string ToString() => Text;
}
