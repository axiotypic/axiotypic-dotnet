// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Reads and writes the text that stands for NA in an NA-aware number.</summary>
internal static class NaText
{
    /// <summary>Returns whether text is <see cref="NaValue.NaValueLabel"/>, ignoring case and surrounding space.</summary>
    public static bool IsNa(ReadOnlySpan<char> text) =>
        text.Trim().Equals(NaValue.NaValueLabel, StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes <see cref="NaValue.NaValueLabel"/>, or returns <see langword="false"/> if it does not fit.</summary>
    public static bool TryFormat(Span<char> destination, out int charsWritten)
    {
        var written = NaValue.NaValueLabel.TryCopyTo(destination);
        charsWritten = written ? NaValue.NaValueLabel.Length : 0;
        return written;
    }
}
