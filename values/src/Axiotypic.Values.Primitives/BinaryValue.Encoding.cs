// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Text;

namespace Axiotypic.Values.Primitives;

public readonly partial record struct BinaryValue
{
    /// <summary>
    /// Formats the value into the provided buffer as Base64.
    /// </summary>
    /// <param name="destination">The buffer to write the value into.</param>
    /// <param name="charsWritten">The number of characters written to the buffer.</param>
    /// <returns><c>true</c> if the value was successfully written to the buffer; otherwise, <c>false</c>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, null, null);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Use an empty format or <c>B</c> for Base64, <c>b</c> for Base62, <c>x</c> for lowercase
    /// hexadecimal or <c>X</c> for uppercase hexadecimal.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        return ParseFormat(format) switch
        {
            BinaryStringEncoding.Base62 => Base62Converter.TryEncodeToBase62(_value.Span, destination, out charsWritten),
            BinaryStringEncoding.HexLower => Convert.TryToHexStringLower(_value.Span, destination, out charsWritten),
            BinaryStringEncoding.HexUpper => Convert.TryToHexString(_value.Span, destination, out charsWritten),
            _ => Convert.TryToBase64Chars(_value.Span, destination, out charsWritten)
        };
    }

    private static BinaryStringEncoding ParseFormat(ReadOnlySpan<char> format)
    {
        return format switch
        {
            "" or "B" => BinaryStringEncoding.Base64,
            "b" => BinaryStringEncoding.Base62,
            "x" => BinaryStringEncoding.HexLower,
            "X" => BinaryStringEncoding.HexUpper,
            _ => ThrowHelper.ThrowFormatException<BinaryStringEncoding>("Expected an empty format, B, b, x or X.")
        };
    }

    internal static int GetRequiredBufferSize(int inputLength, BinaryStringEncoding encoding)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inputLength);

        return encoding switch
        {
            BinaryStringEncoding.Base64 => GetBase64EncodedLength(inputLength),
            BinaryStringEncoding.Base62 => Base62Converter.GetMaxEncodedLength(inputLength),
            BinaryStringEncoding.HexLower or BinaryStringEncoding.HexUpper => checked(inputLength * 2),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null)
        };
    }

    private static int GetBase64EncodedLength(int inputLength)
    {
        return checked((inputLength / 3 * 4) + (inputLength % 3 == 0 ? 0 : 4));
    }

    /// <summary>
    /// Returns a Base64 string representation of the value.
    /// </summary>
    public override string ToString()
    {
        return ToString(BinaryStringEncoding.Base64);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Use an empty format or <c>B</c> for Base64, <c>b</c> for Base62, <c>x</c> for lowercase
    /// hexadecimal or <c>X</c> for uppercase hexadecimal.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(
        Span<byte> utf8Destination,
        out int bytesWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        switch (ParseFormat(format))
        {
            case BinaryStringEncoding.Base62:
                return Base62Converter.TryEncodeToBase62Utf8(_value.Span, utf8Destination, out bytesWritten);
            case BinaryStringEncoding.HexLower:
                return Convert.TryToHexStringLower(_value.Span, utf8Destination, out bytesWritten);
            case BinaryStringEncoding.HexUpper:
                return Convert.TryToHexString(_value.Span, utf8Destination, out bytesWritten);
            default:
                if (Base64.EncodeToUtf8(_value.Span, utf8Destination, out _, out bytesWritten) == OperationStatus.Done)
                {
                    return true;
                }

                bytesWritten = 0;
                return false;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Use an empty format or <c>B</c> for Base64, <c>b</c> for Base62, <c>x</c> for lowercase
    /// hexadecimal or <c>X</c> for uppercase hexadecimal.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return ToString(ParseFormat(format));
    }

    /// <summary>
    /// Returns a string representation of the value using the specified <paramref name="format"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The encoding is unsupported.</exception>
    public string ToString(BinaryStringEncoding format)
    {
        return format switch
        {
            BinaryStringEncoding.Base62 => Base62Converter.ToBase62String(_value.Span),
            BinaryStringEncoding.HexUpper => Convert.ToHexString(_value.Span),
            BinaryStringEncoding.HexLower => Convert.ToHexStringLower(_value.Span),
            BinaryStringEncoding.Base64 => Convert.ToBase64String(_value.Span),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
        };
    }

    /// <summary>
    /// Returns a base 62 encoded string representation of the value.
    /// </summary>
    public string ToBase62EncodedString()
    {
        return ToString(BinaryStringEncoding.Base62);
    }

    /// <summary>
    /// Returns a base 64 encoded string representation of the value.
    /// </summary>
    public string ToBase64EncodedString()
    {
        return ToString(BinaryStringEncoding.Base64);
    }

    /// <summary>
    /// Returns an upper-case hexadecimal string representation of the value.
    /// </summary>
    public string ToHexStringUpper()
    {
        return ToString(BinaryStringEncoding.HexUpper);
    }

    /// <summary>
    /// Returns a lower-case hexadecimal string representation of the value.
    /// </summary>
    public string ToHexStringLower()
    {
        return ToString(BinaryStringEncoding.HexLower);
    }

    /// <summary>
    /// Returns a base 64 encoded string representation of the value.
    /// </summary>
    public string ToBase64String()
    {
        return ToString(BinaryStringEncoding.Base64);
    }
}
