// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics;
using System.Text;
using CommunityToolkit.HighPerformance.Buffers;
using Axiotypic.Values.Primitives.Runtime.Helpers;

namespace Axiotypic.Values.Primitives;

public readonly partial record struct BinaryValue
{
    /// <summary>
    /// Decodes a base 62 encoded string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static BinaryValue FromBase62(string value)
    {
        return FromEncodedString(value, BinaryStringEncoding.Base62);
    }

    /// <summary>
    /// Decodes a base 64 encoded string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static BinaryValue FromBase64(string value)
    {
        return FromEncodedString(value, BinaryStringEncoding.Base64);
    }

    /// <summary>
    /// Decodes a lower-case hexadecimal string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static BinaryValue FromHexLower(string value)
    {
        return FromEncodedString(value, BinaryStringEncoding.HexLower);
    }

    /// <summary>
    /// Decodes an upper-case hexadecimal string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static BinaryValue FromHexUpper(string value)
    {
        return FromEncodedString(value, BinaryStringEncoding.HexUpper);
    }

    /// <summary>
    /// Decodes a string into a <see cref="BinaryValue"/> using the specified <paramref name="encoding"/>.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="value"/> is not valid for the specified encoding.</exception>
    public static BinaryValue FromEncodedString(string value, BinaryStringEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(value);

        return encoding switch
        {
            BinaryStringEncoding.Base64 => new(Convert.FromBase64String(value), true),
            BinaryStringEncoding.HexLower => FromLowerHex(value),
            BinaryStringEncoding.HexUpper => FromUpperHex(value),
            BinaryStringEncoding.Base62 => new(Base62Converter.FromBase62(value), true),
            _ => ThrowHelper.ThrowFormatException<BinaryValue>("Invalid encoding provided."),
        };
    }

    /// <summary>
    /// Encodes the characters in <paramref name="value"/> into a <see cref="BinaryValue"/> using the provided <paramref name="encoding"/>.
    /// </summary>
    /// <param name="value">The string to encode.</param>
    /// <param name="encoding">The encoding to use. Defaults to <see cref="Encoding.UTF8"/> if not provided.</param>
    public static BinaryValue FromEncodedString(string value, Encoding? encoding = null)
    {
        encoding ??= Encoding.UTF8;
        return new(encoding.GetBytes(value), true);
    }

    /// <summary>
    /// Attempts to decode a base 62 encoded string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static bool TryFromBase62EncodedString(string value, out BinaryValue binaryValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TryFromEncodedString(value, BinaryStringEncoding.Base62, out binaryValue);
    }

    /// <summary>
    /// Attempts to decode a base 64 encoded string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static bool TryFromBase64EncodedString(string value, out BinaryValue binaryValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TryFromEncodedString(value, BinaryStringEncoding.Base64, out binaryValue);
    }

    /// <summary>
    /// Attempts to decode <paramref name="value"/> into a <see cref="BinaryValue"/> using the specified <paramref name="encoding"/>.
    /// Base 62 input longer than <see cref="Base62Converter.MaxDecodeLength"/> is refused.
    /// </summary>
    public static bool TryFromEncodedString(string value, BinaryStringEncoding encoding, out BinaryValue binaryValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TryFromEncodedChars(value.AsSpan(), encoding, out binaryValue);
    }

    /// <summary>
    /// Attempts to decode the supplied characters into a <see cref="BinaryValue"/> using the specified <paramref name="encoding"/>.
    /// Base 62 input longer than <see cref="Base62Converter.MaxDecodeLength"/> is refused.
    /// </summary>
    public static bool TryFromEncodedChars(ReadOnlySpan<char> value, BinaryStringEncoding encoding, out BinaryValue binaryValue)
    {
        return encoding switch
        {
            BinaryStringEncoding.Base62 => TryDecodeFromBase62(value, out binaryValue),
            BinaryStringEncoding.HexLower => TryDecodeFromLowerHex(value, out binaryValue),
            BinaryStringEncoding.HexUpper => TryDecodeFromUpperHex(value, out binaryValue),
            BinaryStringEncoding.Base64 => TryDecodeFromBase64(value, out binaryValue),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null)
        };
    }

    /// <summary>
    /// Attempts to decode the supplied UTF-8 bytes into a <see cref="BinaryValue"/> using the specified <paramref name="encoding"/>.
    /// Base 62 input longer than <see cref="Base62Converter.MaxDecodeLength"/> is refused.
    /// </summary>
    public static bool TryFromEncodedBytes(ReadOnlySpan<byte> value, BinaryStringEncoding encoding, out BinaryValue binaryValue)
    {
        return encoding switch
        {
            BinaryStringEncoding.Base62 => TryDecodeFromBase62(value, out binaryValue),
            BinaryStringEncoding.HexLower => TryDecodeFromLowerHex(value, out binaryValue),
            BinaryStringEncoding.HexUpper => TryDecodeFromUpperHex(value, out binaryValue),
            BinaryStringEncoding.Base64 => TryDecodeFromBase64(value, out binaryValue),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null)
        };
    }

    private static bool TryDecodeFromBase62(ReadOnlySpan<byte> base62, out BinaryValue binaryValue)
    {
        // Base 62 is ASCII, one byte per character, so input with more bytes than the decoder accepts
        // characters is refused before it is transcoded into a string the decoder would refuse anyway.
        if (base62.Length > Base62Converter.MaxDecodeLength)
        {
            binaryValue = default;
            return false;
        }

        return TryDecodeFromBase62(Encoding.UTF8.GetString(base62), out binaryValue);
    }

    private static bool TryDecodeFromBase64(ReadOnlySpan<char> base64, out BinaryValue binaryValue)
    {
        var size = Base64.GetMaxDecodedFromUtf8Length(base64.Length);

        var rented = SpanOwner<byte>.Empty;

        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(size)
            ? stackalloc byte[size]
            : (rented = SpanOwner<byte>.Allocate(size)).Span;

        using (rented)
        {
            if (Convert.TryFromBase64Chars(base64, buffer, out var bytesWritten))
            {
                binaryValue = new(buffer[..bytesWritten].ToArray(), noCopy: true);
                return true;
            }
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromBase64(ReadOnlySpan<byte> base64, out BinaryValue binaryValue)
    {
        var size = Base64.GetMaxDecodedFromUtf8Length(base64.Length);

        var rented = SpanOwner<byte>.Empty;

        Span<byte> bytes = MemoryThresholds.CanStackalloc<byte>(size)
            ? stackalloc byte[size]
            : (rented = SpanOwner<byte>.Allocate(size)).Span;

        using (rented)
        {
            var status = Base64.DecodeFromUtf8(base64, bytes, out _, out var bytesWritten, isFinalBlock: true);

            if (status == OperationStatus.Done)
            {
                binaryValue = new(bytes[..bytesWritten].ToArray(), noCopy: true);
                return true;
            }

            Debug.Assert(status == OperationStatus.InvalidData,
                "We should be sizing the buffer so that this is the only possible status.");

            binaryValue = default;
            return false;
        }
    }

    private static bool TryDecodeFromUpperHex(ReadOnlySpan<char> hex, out BinaryValue binaryValue)
    {
        if (hex.Length % 2 == 0 && HexConverter.IsValidUpperHex(hex))
        {
            binaryValue = new(Convert.FromHexString(hex), noCopy: true);
            return true;
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromUpperHex(ReadOnlySpan<byte> hex, out BinaryValue binaryValue)
    {
        if (HexConverter.IsValidUpperHex(hex))
        {
            return TryDecodeFromHex(hex, out binaryValue);
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromLowerHex(ReadOnlySpan<char> hex, out BinaryValue binaryValue)
    {
        if (hex.Length % 2 == 0 && HexConverter.IsValidLowerHex(hex))
        {
            binaryValue = new(Convert.FromHexString(hex), noCopy: true);
            return true;
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromLowerHex(ReadOnlySpan<byte> hex, out BinaryValue binaryValue)
    {
        if (HexConverter.IsValidLowerHex(hex))
        {
            return TryDecodeFromHex(hex, out binaryValue);
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromHex(ReadOnlySpan<byte> hex, out BinaryValue binaryValue)
    {
        if (hex.Length % 2 != 0)
        {
            binaryValue = default;
            return false;
        }

        var decodedLength = hex.Length / 2;
        var rented = SpanOwner<byte>.Empty;

        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(decodedLength)
            ? stackalloc byte[decodedLength]
            : (rented = SpanOwner<byte>.Allocate(decodedLength)).Span;

        using (rented)
        {
            if (HexConverter.TryConvertFromUtf8(hex, buffer, out var bytesWritten))
            {
                binaryValue = new(buffer[..bytesWritten].ToArray(), noCopy: true);
                return true;
            }

            binaryValue = default;
            return false;
        }
    }

    private static bool TryDecodeFromBase62(ReadOnlySpan<char> base62, out BinaryValue binaryValue)
    {
        if (Base62Converter.TryFromBase62Chars(base62, out var bytes))
        {
            binaryValue = new(bytes, noCopy: true);
            return true;
        }

        binaryValue = default;
        return false;
    }

    private static BinaryValue FromLowerHex(string value)
    {
        if (value.Length % 2 == 0 && HexConverter.IsValidLowerHex(value))
        {
            return new(Convert.FromHexString(value), true);
        }

        return ThrowHelper.ThrowFormatException<BinaryValue>("Invalid lower-case hex value.");
    }

    private static BinaryValue FromUpperHex(string value)
    {
        if (value.Length % 2 == 0 && HexConverter.IsValidUpperHex(value))
        {
            return new(Convert.FromHexString(value), true);
        }

        return ThrowHelper.ThrowFormatException<BinaryValue>("Invalid upper-case hex value.");
    }
}
