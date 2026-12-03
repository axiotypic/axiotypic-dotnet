// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using CommunityToolkit.HighPerformance.Buffers;
using Axiotypic.Values.Primitives.Runtime.Helpers;

namespace Axiotypic.Values.Primitives;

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
    /// Decoding uses repeated division over bounded buffers. The limit bounds this
    /// work for input from requests and allows short values such as tokens and identifiers.
    /// </remarks>
    public const int MaxDecodeLength = 1024;

    private const string CharacterSet =
        "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private static ReadOnlySpan<byte> Utf8CharacterSet =>
        "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8;

    private static int GetIndex(char c)
    {
        return c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'A' and <= 'Z' => c - 'A' + 10,
            >= 'a' and <= 'z' => c - 'a' + 36,
            _ => -1
        };
    }

    private static bool TryGetIndex(char c, out int value)
    {
        value = GetIndex(c);
        return value >= 0;
    }

    /// <summary>
    /// Returns the base 62 string representation of the specified byte sequence.
    /// </summary>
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
    /// Returns the most characters the base 62 encoding of <paramref name="byteCount"/> bytes can
    /// take. An encoding can be shorter, because a value whose leading digits are small needs fewer.
    /// </summary>
    /// <param name="byteCount">The number of bytes encoded.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="byteCount"/> is negative.</exception>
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

        Span<byte> work = stackalloc byte[base62.Length];

        for (var i = 0; i < base62.Length; i++)
        {
            if (!TryGetIndex(base62[i], out var value))
            {
                data = [];
                return false;
            }

            work[i] = (byte)value;
        }

        Span<byte> decoded = stackalloc byte[base62.Length];
        var decodedLength = ConvertBaseInPlace(work, 62, 256, decoded);
        data = decoded[..decodedLength].ToArray();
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

    private static int ConvertBaseInPlace(Span<byte> work, int sourceBase, int targetBase, Span<byte> output)
    {
        var leadingZeroes = 0;
        while (leadingZeroes < work.Length && work[leadingZeroes] == 0)
        {
            leadingZeroes++;
        }

        output[..leadingZeroes].Clear();
        var outPos = leadingZeroes;
        var workStart = leadingZeroes;

        while (workStart < work.Length)
        {
            var remainder = 0;
            var nextWorkStart = work.Length;

            for (var i = workStart; i < work.Length; i++)
            {
                var accumulator = work[i] + (remainder * sourceBase);
                var digit = (byte)(accumulator / targetBase);
                remainder = accumulator % targetBase;
                work[i] = digit;

                if (nextWorkStart == work.Length && digit != 0)
                {
                    nextWorkStart = i;
                }
            }

            output[outPos++] = (byte)remainder;
            workStart = nextWorkStart;
        }

        output[leadingZeroes..outPos].Reverse();
        return outPos;
    }

    /// <summary>
    /// Attempts to encode <paramref name="bytes"/> as base 62 characters into <paramref name="destination"/>.
    /// Returns <see langword="false"/> if <paramref name="destination"/> is too small.
    /// </summary>
    public static bool TryEncodeToBase62(ReadOnlySpan<byte> bytes, Span<char> destination, out int charsWritten)
    {
        if (bytes.IsEmpty)
        {
            charsWritten = 0;
            return true;
        }

        var maxLen = GetMaxEncodedLength(bytes.Length);
        var workOwner = SpanOwner<byte>.Empty;
        var outOwner = SpanOwner<byte>.Empty;

        Span<byte> work = MemoryThresholds.CanStackalloc<byte>(bytes.Length)
            ? stackalloc byte[bytes.Length]
            : (workOwner = SpanOwner<byte>.Allocate(bytes.Length)).Span;

        Span<byte> indices = MemoryThresholds.CanStackalloc<byte>(maxLen)
            ? stackalloc byte[maxLen]
            : (outOwner = SpanOwner<byte>.Allocate(maxLen)).Span;

        using (workOwner)
        using (outOwner)
        {
            bytes.CopyTo(work);
            var length = ConvertBaseInPlace(work, 256, 62, indices);

            if (length > destination.Length)
            {
                charsWritten = 0;
                return false;
            }

            for (var i = 0; i < length; i++)
            {
                destination[i] = CharacterSet[indices[i]];
            }

            charsWritten = length;
            return true;
        }
    }

    internal static bool TryEncodeToBase62Utf8(ReadOnlySpan<byte> bytes, Span<byte> utf8Destination, out int bytesWritten)
    {
        if (bytes.IsEmpty)
        {
            bytesWritten = 0;
            return true;
        }

        var maxLen = GetMaxEncodedLength(bytes.Length);
        var workOwner = SpanOwner<byte>.Empty;
        var outOwner = SpanOwner<byte>.Empty;

        Span<byte> work = MemoryThresholds.CanStackalloc<byte>(bytes.Length)
            ? stackalloc byte[bytes.Length]
            : (workOwner = SpanOwner<byte>.Allocate(bytes.Length)).Span;

        Span<byte> indices = MemoryThresholds.CanStackalloc<byte>(maxLen)
            ? stackalloc byte[maxLen]
            : (outOwner = SpanOwner<byte>.Allocate(maxLen)).Span;

        using (workOwner)
        using (outOwner)
        {
            bytes.CopyTo(work);
            var length = ConvertBaseInPlace(work, 256, 62, indices);

            if (length > utf8Destination.Length)
            {
                bytesWritten = 0;
                return false;
            }

            var alphabet = Utf8CharacterSet;
            for (var i = 0; i < length; i++)
            {
                utf8Destination[i] = alphabet[indices[i]];
            }

            bytesWritten = length;
            return true;
        }
    }
}
