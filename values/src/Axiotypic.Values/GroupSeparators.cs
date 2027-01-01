// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Values;

/// <summary>Checks the group separators, such as the comma in 1,250, that .NET accepts anywhere in a number.</summary>
/// <remarks>Axiotypic.Globalization compiles this file too, for its money amounts.</remarks>
internal static class GroupSeparators
{
    // NumberGroupSizes returns a copy. Reuse it for read-only formats without keeping the formats alive.
    private static readonly ConditionalWeakTable<NumberFormatInfo, int[]> s_groupSizes = new();

    /// <summary>
    /// Returns whether the group separators in a number are where the culture writes them, because .NET ignores
    /// where they are.
    /// </summary>
    /// <param name="number">A number that .NET can parse with <paramref name="style"/> and <paramref name="format"/>.</param>
    /// <param name="style">
    /// The style used to parse the number. It must not allow a currency symbol, because .NET then reads the separators for
    /// currency too.
    /// </param>
    /// <param name="format">The number format used to parse the number.</param>
    /// <returns>
    /// <see langword="true"/> if the number has no group separators, or if each one is where the culture writes it.
    /// </returns>
    public static bool AreUsual(ReadOnlySpan<char> number, NumberStyles style, NumberFormatInfo format)
    {
        // A custom sign can itself contain digits. As .NET does, try the positive sign first.
        if ((style & NumberStyles.AllowLeadingSign) != 0)
        {
            if (StartsWithSymbol(number, format.PositiveSign))
            {
                number = number[format.PositiveSign.Length..];
            }
            else if (StartsWithSymbol(number, format.NegativeSign))
            {
                number = number[format.NegativeSign.Length..];
            }
        }

        // .NET has already found a digit. Skip any remaining sign or space before it.
        while (!char.IsAsciiDigit(number[0]))
        {
            number = number[1..];
        }

        // The input is trimmed, but .NET also ignores spaces before trailing NULs.
        if (number[^1] == '\0')
        {
            number = number.TrimEnd('\0').TrimEnd();
        }

        var (digits, separators) = CountIntegerPart(number, style, format);

        if (separators == 0)
        {
            return true;
        }

        // The sizes of the groups from the right. The last size repeats, and zero means that the rest is one group.
        var sizes = format.IsReadOnly
            ? s_groupSizes.GetValue(format, static info => info.NumberGroupSizes)
            : format.NumberGroupSizes;
        var digitsAfter = 0L;

        for (var i = 0; i < separators; i++)
        {
            var size = GetSize(i);

            if (size == 0)
            {
                return false;
            }

            digitsAfter += size;
        }

        var digitsBefore = digits - digitsAfter;
        var mostBefore = GetSize(separators) is > 0 and var last ? last : digits;

        // A zero at the start is refused, because 0,125 is more likely to have a decimal comma.
        if (number[0] == '0' || digitsBefore < 1 || digitsBefore > mostBefore)
        {
            return false;
        }

        // There are as many separators as there should be, so check that each one has the right digits after it.
        while (separators > 0)
        {
            if (char.IsAsciiDigit(number[0]))
            {
                digits--;
                number = number[1..];
                continue;
            }

            if (digits != digitsAfter)
            {
                return false;
            }

            separators--;
            digitsAfter -= GetSize(separators);
            number = number[format.NumberGroupSeparator.Length..];
        }

        return true;

        int GetSize(int index)
        {
            return sizes.Length == 0 ? 0 : sizes[Math.Min(index, sizes.Length - 1)];
        }
    }

    /// <summary>
    /// Counts the digits and the group separators before the decimal separator, the exponent or the end.
    /// </summary>
    private static (int Digits, int Separators) CountIntegerPart(
        ReadOnlySpan<char> number,
        NumberStyles style,
        NumberFormatInfo format)
    {
        var allowsDecimalPoint = (style & NumberStyles.AllowDecimalPoint) != 0;
        var digits = 0;
        var separators = 0;
        var spacesAtEnd = 0;

        while (!number.IsEmpty)
        {
            if (char.IsAsciiDigit(number[0]))
            {
                digits++;
                spacesAtEnd = 0;
                number = number[1..];
            }

            // As in .NET, text that can be either separator is the decimal separator.
            else if (!(allowsDecimalPoint && StartsWithSymbol(number, format.NumberDecimalSeparator))
                && StartsWithSymbol(number, format.NumberGroupSeparator))
            {
                var length = format.NumberGroupSeparator.Length;
                separators++;
                spacesAtEnd = number[..length].ContainsAnyExcept(' ') ? 0 : spacesAtEnd + 1;
                number = number[length..];
            }
            else
            {
                // In 1 250 -, the last space is not a separator. .NET allows only an ordinary space there, and none before
                // a decimal separator or an exponent.
                if ((style & NumberStyles.AllowTrailingWhite) != 0
                    && number[0] is not ('e' or 'E' or '\0')
                    && !(allowsDecimalPoint && StartsWithSymbol(number, format.NumberDecimalSeparator)))
                {
                    separators -= spacesAtEnd;
                }

                break;
            }
        }

        return (digits, separators);
    }

    /// <summary>
    /// Matches signs and separators as .NET does. It treats ordinary, no-break and narrow no-break spaces as
    /// interchangeable, so the group sizes must be checked for all three.
    /// </summary>
    private static bool StartsWithSymbol(ReadOnlySpan<char> text, string symbol)
    {
        if (symbol.Length == 0 || text.Length < symbol.Length)
        {
            return false;
        }

        for (var i = 0; i < symbol.Length; i++)
        {
            if (text[i] != symbol[i] && !(IsSpace(text[i]) && IsSpace(symbol[i])))
            {
                return false;
            }
        }

        return true;

        static bool IsSpace(char c) => c is ' ' or '\u00A0' or '\u202F';
    }
}
