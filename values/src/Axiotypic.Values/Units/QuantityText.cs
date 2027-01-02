// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Units;

/// <summary>Reads text of the form "&lt;amount&gt; &lt;unit&gt;".</summary>
internal static class QuantityText
{
    /// <summary>The number style for text that a person writes, which can group digits as the culture does.</summary>
    public const NumberStyles DisplayStyle = JsonStyle | NumberStyles.AllowThousands;

    /// <summary>
    /// The number style for JSON. It has no group separators, because "1,250" can mean 1250 or 1.25.
    /// </summary>
    public const NumberStyles JsonStyle = NumberStyles.Float;

    /// <summary>
    /// Splits <paramref name="value"/> at its last space and reads the amount. The space may not be omitted, because an
    /// amount can hold spaces and letters, and a unit such as "m3" can end in a digit.
    /// </summary>
    /// <returns><see langword="true"/> if there is a finite amount before the unit.</returns>
    public static bool TryParse(
        [NotNullWhen(true)] string? value,
        NumberStyles style,
        IFormatProvider? formatProvider,
        out double amount,
        out ReadOnlySpan<char> unit)
    {
        var trimmed = value.AsSpan().Trim();
        var lastSpace = trimmed.LastIndexOf(' ');

        if (lastSpace > 0 && TryParseAmount(trimmed[..lastSpace], style, formatProvider, out amount))
        {
            unit = trimmed[(lastSpace + 1)..];
            return true;
        }

        amount = default;
        unit = default;
        return false;
    }

    /// <summary>
    /// Reads an amount. If <paramref name="style"/> allows group separators, they must be where the culture writes them,
    /// because .NET ignores where they are and would read the "2,5" of a decimal comma as 25.
    /// </summary>
    /// <returns><see langword="true"/> if the text is a finite number.</returns>
    public static bool TryParseAmount(ReadOnlySpan<char> text, NumberStyles style, IFormatProvider? provider,
        out double amount)
    {
        var number = text.TrimEnd();

        // Use the same separators for every check, even if the provider can return different formats.
        var format = NumberFormatInfo.GetInstance(provider);

        // Double.TryParse ignores trailing null characters, which would leave a gap before the unit.
        if (!double.TryParse(number, style, format, out amount) || !double.IsFinite(amount) || number.EndsWith('\0'))
        {
            return false;
        }

        if ((style & NumberStyles.AllowThousands) == 0)
        {
            return true;
        }

        if ((style & NumberStyles.AllowCurrencySymbol) != 0)
        {
            // .NET also accepted the group separators for currency. Read the number again without them, and keep that value,
            // because such a separator can also be part of an exponent.
            if (double.TryParse(number, style & ~NumberStyles.AllowThousands, format, out amount))
            {
                return double.IsFinite(amount);
            }

            style &= ~NumberStyles.AllowCurrencySymbol;

            if (!double.TryParse(number, style, format, out amount) || !double.IsFinite(amount))
            {
                return false;
            }
        }

        return GroupSeparators.AreUsual(number, style, format);
    }
}
