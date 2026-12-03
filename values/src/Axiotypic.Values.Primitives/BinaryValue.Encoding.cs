// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics;
using System.Text;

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
    /// <para>
    /// The format string is a single character that indicates how to format the value.
    /// <list>
    ///     <item><c>null</c> or <c>Empty</c> - Base64</item>
    ///     <item><c>'B'</c> - Base64</item>
    ///     <item><c>'b'</c> - Base62</item>
    ///     <item><c>'x'</c> - Hexadecimal (lowercase)</item>
    ///     <item><c>'X'</c> - Hexadecimal (uppercase)</item>
    ///     <item>Any other character will throw a <see cref="FormatException"/>.</item>
    /// </list>
    /// </para>
    /// </remarks>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (_value.Length == 0)
        {
            charsWritten = 0;
            return true;
        }

        if (format.Length > 1)
        {
            ThrowHelper.ThrowFormatException($"Invalid format string: '{format}'.");
            charsWritten = 0; // unreachable
            return false;
        }

        if (format.Length == 0 || format[0] == 'B')
        {
            return Convert.TryToBase64Chars(_value.Span, destination, out charsWritten);
        }

        switch (format[0])
        {
            case 'b':
                return Base62Converter.TryEncodeToBase62(_value.Span, destination, out charsWritten);
            case 'x':
                return HexConverter.TryEncodeToHexLower(_value.Span, destination, out charsWritten);
            case 'X':
                return HexConverter.TryEncodeToHexUpper(_value.Span, destination, out charsWritten);
            default:
                charsWritten = 0;
                return ThrowHelper.ThrowFormatException<bool>($"Invalid format string: '{format}'.");
        }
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
    /// <para>
    /// The format string is a single character that indicates how to format the value.
    /// <list>
    ///     <item><c>null</c> or <c>Empty</c> - Base64</item>
    ///     <item><c>'B'</c> - Base64</item>
    ///     <item><c>'b'</c> - Base62</item>
    ///     <item><c>'x'</c> - Hexadecimal (lowercase)</item>
    ///     <item><c>'X'</c> - Hexadecimal (uppercase)</item>
    ///     <item>Any other character will throw a <see cref="FormatException"/>.</item>
    /// </list>
    /// </para>
    /// </remarks>
    public bool TryFormat(
        Span<byte> utf8Destination,
        out int bytesWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (_value.Length == 0)
        {
            bytesWritten = 0;
            return true;
        }

        if (format.Length > 1)
        {
            ThrowHelper.ThrowFormatException($"Invalid format string: '{format}'.");
            bytesWritten = 0; // unreachable
            return false;
        }

        if (format.Length == 0 || format[0] == 'B')
        {
            if (Base64.EncodeToUtf8(_value.Span, utf8Destination, out _, out bytesWritten) == OperationStatus.Done)
            {
                return true;
            }

            bytesWritten = 0;
            return false;
        }

        switch (format[0])
        {
            case 'b':
                return Base62Converter.TryEncodeToBase62Utf8(_value.Span, utf8Destination, out bytesWritten);
            case 'x':
                return HexConverter.TryEncodeToHexLower(_value.Span, utf8Destination, out bytesWritten);
            case 'X':
                return HexConverter.TryEncodeToHexUpper(_value.Span, utf8Destination, out bytesWritten);
            default:
                bytesWritten = 0;
                return ThrowHelper.ThrowFormatException<bool>($"Invalid format string: '{format}'.");
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// <para>
    /// The format string is a single character that indicates how to format the value.
    /// <list>
    ///     <item><c>null</c> or <c>Empty</c> - Base64</item>
    ///     <item><c>'B'</c> - Base64</item>
    ///     <item><c>'b'</c> - Base62</item>
    ///     <item><c>'x'</c> - Hexadecimal (lowercase)</item>
    ///     <item><c>'X'</c> - Hexadecimal (uppercase)</item>
    ///     <item>Any other character will throw a <see cref="FormatException"/>.</item>
    /// </list>
    /// </para>
    /// </remarks>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        if (string.IsNullOrEmpty(format))
        {
            format = "B";
        }

        if (format.Length > 1)
        {
            ThrowHelper.ThrowFormatException($"Invalid format string: '{format}'.");
        }

        if (_value.Length == 0)
        {
            return string.Empty;
        }

        return format[0] switch
        {
            'B' => ToString(BinaryStringEncoding.Base64),
            'b' => ToString(BinaryStringEncoding.Base62),
            'x' => ToString(BinaryStringEncoding.HexLower),
            'X' => ToString(BinaryStringEncoding.HexUpper),
            _ => ThrowHelper.ThrowFormatException<string>($"Invalid format string: '{format}'."),
        };
    }

    /// <summary>
    /// Returns a string representation of the value using the specified <paramref name="format"/>.
    /// </summary>
    public string ToString(BinaryStringEncoding format)
    {
        if (_value.Length == 0)
        {
            return string.Empty;
        }

        return format switch
        {
            BinaryStringEncoding.Base62 => Base62Converter.ToBase62String(_value.Span),
            BinaryStringEncoding.HexUpper => string.Create(_value.Length * 2, this, (span, value) =>
            {
                _ = value.TryFormat(span, out var charsWritten, format: "X", provider: null);
                Debug.Assert(charsWritten == span.Length);
            }),
            BinaryStringEncoding.HexLower => string.Create(_value.Length * 2, this, (span, value) =>
            {
                _ = value.TryFormat(span, out var charsWritten, format: "x", provider: null);
                Debug.Assert(charsWritten == span.Length);
            }),
            _ => Convert.ToBase64String(_value.Span)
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
