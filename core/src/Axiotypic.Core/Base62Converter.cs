// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic;

/// <summary>
/// Encodes byte sequences to base 62 strings (digits, uppercase letters, lowercase letters) and decodes them back.
/// </summary>
public static class Base62Converter
{
    /// <summary>
    /// The longest input, in characters, that the decoding methods accept. Longer input is refused
    /// as invalid before any work is done.
    /// </summary>
    /// <remarks>
    /// Decoding time grows with the square of the length. The limit bounds this work for
    /// input from requests and allows short values such as tokens and identifiers.
    /// </remarks>
    public const int MaxDecodeLength = 1024;

    private const string CharacterSet =
        "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private static ReadOnlySpan<byte> Utf8CharacterSet =>
        "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8;

    // Conversion works on 32 bits or five digits at a time: 62^5 is the largest power of 62 below 2^32.
    private const int DigitsPerGroup = 5;
    private const uint GroupBase = 62 * 62 * 62 * 62 * 62;

    private static int GetIndex(int c)
    {
        return c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'A' and <= 'Z' => c - 'A' + 10,
            >= 'a' and <= 'z' => c - 'a' + 36,
            _ => -1
        };
    }

    /// <summary>
    /// Returns the base 62 string representation of the specified byte sequence.
    /// </summary>
    /// <remarks>
    /// Base 62 suits short values, because encoding time grows with the square of the length.
    /// </remarks>
    public static string ToBase62String(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return string.Empty;
        }

        var maxLen = GetMaxEncodedLength(data.Length);
        var rented = SpanOwner<char>.Empty;

        Span<char> chars = MemoryThresholds.CanStackalloc<char>(maxLen)
            ? stackalloc char[maxLen]
            : (rented = SpanOwner<char>.Allocate(maxLen)).Span;

        using (rented)
        {
            _ = TryEncodeToBase62(data, chars, out var charsWritten);
            return new string(chars[..charsWritten]);
        }
    }

    /// <summary>
    /// Returns an upper bound on the number of base 62 characters needed for <paramref name="byteCount"/> bytes.
    /// </summary>
    /// <param name="byteCount">The number of bytes encoded.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="byteCount"/> is negative.</exception>
    /// <exception cref="OverflowException">The length exceeds <see cref="int.MaxValue"/>.</exception>
    public static int GetMaxEncodedLength(int byteCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteCount);

        if (byteCount == 0)
        {
            return 0;
        }

        // 11/8 is a small integer upper bound for log_62(256), so this never underestimates.
        return checked((int)(((long)byteCount * 11 + 7) / 8));
    }

    /// <summary>
    /// Converts a base 62 string to a byte array.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// Thrown if the string is not a valid base 62 string, or is longer than <see cref="MaxDecodeLength"/>.
    /// </exception>
    public static byte[] FromBase62(string base62)
    {
        ArgumentNullException.ThrowIfNull(base62);

        if (!TryFromBase62(base62, out var data))
        {
            ThrowHelper.ThrowInvalidDataException("Invalid base 62 string");
        }

        return data;
    }

    /// <summary>
    /// Decodes base 62 characters to a byte array. Returns <see langword="false"/> if the input
    /// contains an invalid character or is longer than <see cref="MaxDecodeLength"/>.
    /// </summary>
    public static bool TryFromBase62Chars(ReadOnlySpan<char> base62, out byte[] data)
    {
        return TryDecode(base62, out data);
    }

    // The alphabet is ASCII, so byte and char inputs use the same digit values.
    internal static bool TryDecode<T>(ReadOnlySpan<T> base62, out byte[] data) where T : IBinaryInteger<T>
    {
        if (base62.IsEmpty)
        {
            data = [];
            return true;
        }

        if (base62.Length > MaxDecodeLength)
        {
            data = [];
            return false;
        }

        Span<byte> digits = stackalloc byte[base62.Length];

        for (var i = 0; i < base62.Length; i++)
        {
            var value = GetIndex(int.CreateChecked(base62[i]));
            if (value < 0)
            {
                data = [];
                return false;
            }

            digits[i] = (byte)value;
        }

        data = Decode(digits);
        return true;
    }

    /// <summary>
    /// Attempts to decode a base 62 string into a byte array. Returns <see langword="false"/> if the
    /// input contains an invalid character or is longer than <see cref="MaxDecodeLength"/>.
    /// </summary>
    public static bool TryFromBase62(string base62, out byte[] data)
    {
        ArgumentNullException.ThrowIfNull(base62);
        return TryFromBase62Chars(base62.AsSpan(), out data);
    }

    private static byte[] Decode(ReadOnlySpan<byte> digits)
    {
        var leadingZeroes = CountLeadingZeroes(digits);
        digits = digits[leadingZeroes..];

        // The value in 32-bit words, least significant first. A digit holds less than six bits.
        Span<uint> words = stackalloc uint[((digits.Length * 6) + 31) / 32];
        var wordCount = 0;

        while (!digits.IsEmpty)
        {
            // Only the first group can be short, while there are no words to multiply.
            var groupLength = ((digits.Length - 1) % DigitsPerGroup) + 1;
            ulong carry = 0;

            foreach (var digit in digits[..groupLength])
            {
                carry = (carry * 62) + digit;
            }

            digits = digits[groupLength..];

            foreach (ref var word in words[..wordCount])
            {
                carry += (ulong)word * GroupBase;
                word = (uint)carry;
                carry >>= 32;
            }

            if (carry != 0)
            {
                words[wordCount++] = (uint)carry;
            }
        }

        var significantBytes = wordCount == 0
            ? 0
            : (wordCount * sizeof(uint)) - (BitOperations.LeadingZeroCount(words[wordCount - 1]) / 8);

        var data = new byte[leadingZeroes + significantBytes];

        for (var i = 0; i < significantBytes; i++)
        {
            data[^(i + 1)] = (byte)(words[i / sizeof(uint)] >> (i % sizeof(uint) * 8));
        }

        return data;
    }

    private static int CountLeadingZeroes(ReadOnlySpan<byte> value)
    {
        var firstNonZero = value.IndexOfAnyExcept((byte)0);
        return firstNonZero < 0 ? value.Length : firstNonZero;
    }

    /// <summary>
    /// Attempts to encode <paramref name="bytes"/> as base 62 characters into <paramref name="destination"/>.
    /// Returns <see langword="false"/> if <paramref name="destination"/> is too small.
    /// </summary>
    /// <remarks>
    /// Base 62 suits short values, because encoding time grows with the square of the length.
    /// </remarks>
    public static bool TryEncodeToBase62(ReadOnlySpan<byte> bytes, Span<char> destination, out int charsWritten)
    {
        return TryEncode(bytes, destination, CharacterSet, out charsWritten);
    }

    internal static bool TryEncodeToBase62Utf8(ReadOnlySpan<byte> bytes, Span<byte> utf8Destination, out int bytesWritten)
    {
        return TryEncode(bytes, utf8Destination, Utf8CharacterSet, out bytesWritten);
    }

    private static bool TryEncode<T>(ReadOnlySpan<byte> bytes, Span<T> destination, ReadOnlySpan<T> alphabet, out int written)
    {
        written = 0;
        // Each leading zero takes one digit. The remaining bytes cannot take fewer digits
        // in base 62 than in base 256, so reject short buffers before the conversion.
        if (bytes.IsEmpty || bytes.Length > destination.Length)
        {
            return bytes.IsEmpty;
        }

        var leadingZeroes = CountLeadingZeroes(bytes);
        bytes = bytes[leadingZeroes..];

        var maxGroups = (GetMaxEncodedLength(bytes.Length) / DigitsPerGroup) + 1;
        var rented = SpanOwner<uint>.Empty;

        // The value in groups of five digits, least significant first.
        Span<uint> groups = MemoryThresholds.CanStackalloc<uint>(maxGroups)
            ? stackalloc uint[maxGroups]
            : (rented = SpanOwner<uint>.Allocate(maxGroups)).Span;

        using (rented)
        {
            var groupCount = 0;

            while (!bytes.IsEmpty)
            {
                // Only the first word can be short, while there are no groups to multiply.
                var wordLength = ((bytes.Length - 1) % sizeof(uint)) + 1;
                ulong carry = 0;

                foreach (var b in bytes[..wordLength])
                {
                    carry = (carry << 8) | b;
                }

                bytes = bytes[wordLength..];

                // The carry stays below 2^32 and a group below 2^30, so the sum fits in 64 bits.
                foreach (ref var group in groups[..groupCount])
                {
                    carry += (ulong)group << 32;
                    (carry, var remainder) = Math.DivRem(carry, GroupBase);
                    group = (uint)remainder;
                }

                while (carry != 0)
                {
                    (carry, var remainder) = Math.DivRem(carry, GroupBase);
                    groups[groupCount++] = (uint)remainder;
                }
            }

            var length = leadingZeroes;

            if (groupCount > 0)
            {
                length += (groupCount - 1) * DigitsPerGroup;

                for (var top = groups[groupCount - 1]; top != 0; top /= 62)
                {
                    length++;
                }
            }

            if (length > destination.Length)
            {
                return false;
            }

            destination[..leadingZeroes].Fill(alphabet[0]);
            var position = length;

            foreach (var group in groups[..groupCount])
            {
                var rest = group;

                for (var i = 0; i < DigitsPerGroup && position > leadingZeroes; i++)
                {
                    destination[--position] = alphabet[(int)(rest % 62)];
                    rest /= 62;
                }
            }

            written = length;
            return true;
        }
    }
}
