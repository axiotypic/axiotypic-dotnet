// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Units;

/// <summary>Reads text of the form "&lt;amount&gt; &lt;unit&gt;".</summary>
internal static class QuantityText
{
    /// <summary>
    /// Splits <paramref name="value"/> at its last space and reads the amount. The space may not be omitted, because an
    /// amount can hold spaces and letters, and a unit such as "m3" can end in a digit.
    /// </summary>
    /// <returns><see langword="true"/> if there is a finite amount before the unit.</returns>
    public static bool TryParse(
        [NotNullWhen(true)] string? value,
        IFormatProvider? formatProvider,
        out double amount,
        out ReadOnlySpan<char> unit)
    {
        var trimmed = value.AsSpan().Trim();
        var lastSpace = trimmed.LastIndexOf(' ');

        if (lastSpace > 0
            && double.TryParse(trimmed[..lastSpace].TrimEnd(), formatProvider, out amount)
            && double.IsFinite(amount))
        {
            unit = trimmed[(lastSpace + 1)..];
            return true;
        }

        amount = default;
        unit = default;
        return false;
    }
}
