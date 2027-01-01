// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic;

public readonly partial record struct BinaryValue
{
    /// <summary>
    /// Decodes a base 62 encoded string into a <see cref="BinaryValue"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">The input is invalid or exceeds <see cref="Base62Converter.MaxDecodeLength"/>.</exception>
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
    /// <exception cref="InvalidDataException">The Base62 input is invalid or exceeds <see cref="Base62Converter.MaxDecodeLength"/>.</exception>
    /// <exception cref="FormatException">The encoding is unsupported or the Base64 or hexadecimal input is invalid.</exception>
    public static BinaryValue FromEncodedString(string value, BinaryStringEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(value);

        return encoding switch
        {
            BinaryStringEncoding.Base64 => new(Convert.FromBase64String(value), StorageMode.Share),
            BinaryStringEncoding.HexLower => FromLowerHex(value),
            BinaryStringEncoding.HexUpper => FromUpperHex(value),
            BinaryStringEncoding.Base62 => new(Base62Converter.FromBase62(value), StorageMode.Share),
            _ => ThrowHelper.ThrowFormatException<BinaryValue>("Invalid encoding provided."),
        };
    }

    /// <summary>
    /// Encodes <paramref name="value"/> and stores its own copy of the bytes.
    /// </summary>
    /// <param name="value">The string to encode.</param>
    /// <param name="encoding">The encoding to use. Defaults to <see cref="Encoding.UTF8"/> if not provided.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    // RS0027 keeps a call from matching two overloads if a later release adds a parameter to one of them. These two
    // take different types of encoding, so a call that names one matches one overload, and a call that omits it
    // matches only this one.
#pragma warning disable RS0027 // API with optional parameter(s) should have the most parameters amongst its public overloads
    public static BinaryValue FromEncodedString(string value, Encoding? encoding = null)
#pragma warning restore RS0027
    {
        ArgumentNullException.ThrowIfNull(value);

        encoding ??= Encoding.UTF8;
        var bytes = encoding.GetBytes(value);

        // An override of GetBytes can keep the array. Only take ownership for the standard encodings.
        return ReferenceEquals(encoding, Encoding.UTF8) || ReferenceEquals(encoding, Encoding.Unicode)
            || ReferenceEquals(encoding, Encoding.BigEndianUnicode) || ReferenceEquals(encoding, Encoding.UTF32)
            || ReferenceEquals(encoding, Encoding.ASCII) || ReferenceEquals(encoding, Encoding.Latin1)
            ? new(bytes, StorageMode.Share)
            : new(bytes);
    }

    /// <summary>
    /// Attempts to decode a base 62 encoded string into a <see cref="BinaryValue"/>.
    /// Returns <see langword="false"/> if the input is invalid or exceeds <see cref="Base62Converter.MaxDecodeLength"/>.
    /// </summary>
    public static bool TryFromBase62EncodedString(string value, out BinaryValue binaryValue)
    {
        return TryFromEncodedString(value, BinaryStringEncoding.Base62, out binaryValue);
    }

    /// <summary>
    /// Attempts to decode a base 64 encoded string into a <see cref="BinaryValue"/>.
    /// </summary>
    public static bool TryFromBase64EncodedString(string value, out BinaryValue binaryValue)
    {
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
            BinaryStringEncoding.HexLower => TryDecodeFromHex(value, HexConverter.s_lowerCaseHexChars, out binaryValue),
            BinaryStringEncoding.HexUpper => TryDecodeFromHex(value, HexConverter.s_upperCaseHexChars, out binaryValue),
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
            BinaryStringEncoding.HexLower => TryDecodeFromHex(value, HexConverter.s_lowerCaseHexBytes, out binaryValue),
            BinaryStringEncoding.HexUpper => TryDecodeFromHex(value, HexConverter.s_upperCaseHexBytes, out binaryValue),
            BinaryStringEncoding.Base64 => TryDecodeFromBase64(value, out binaryValue),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null)
        };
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
                binaryValue = new(buffer[..bytesWritten].ToArray(), StorageMode.Share);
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
                binaryValue = new(bytes[..bytesWritten].ToArray(), StorageMode.Share);
                return true;
            }

            Debug.Assert(status == OperationStatus.InvalidData,
                "We should be sizing the buffer so that this is the only possible status.");

            binaryValue = default;
            return false;
        }
    }

    private static bool TryDecodeFromHex(ReadOnlySpan<char> hex, SearchValues<char> digits, out BinaryValue binaryValue)
    {
        if (hex.Length % 2 == 0 && !hex.ContainsAnyExcept(digits))
        {
            binaryValue = new(Convert.FromHexString(hex), StorageMode.Share);
            return true;
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromHex(ReadOnlySpan<byte> hex, SearchValues<byte> digits, out BinaryValue binaryValue)
    {
        if (hex.Length % 2 == 0 && !hex.ContainsAnyExcept(digits))
        {
            binaryValue = new(Convert.FromHexString(hex), StorageMode.Share);
            return true;
        }

        binaryValue = default;
        return false;
    }

    private static bool TryDecodeFromBase62<T>(ReadOnlySpan<T> base62, out BinaryValue binaryValue)
        where T : IBinaryInteger<T>
    {
        if (Base62Converter.TryDecode(base62, out var bytes))
        {
            binaryValue = new(bytes, StorageMode.Share);
            return true;
        }

        binaryValue = default;
        return false;
    }

    private static BinaryValue FromLowerHex(string value)
    {
        return TryDecodeFromHex(value, HexConverter.s_lowerCaseHexChars, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<BinaryValue>("Invalid lower-case hex value.");
    }

    private static BinaryValue FromUpperHex(string value)
    {
        return TryDecodeFromHex(value, HexConverter.s_upperCaseHexChars, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<BinaryValue>("Invalid upper-case hex value.");
    }
}
