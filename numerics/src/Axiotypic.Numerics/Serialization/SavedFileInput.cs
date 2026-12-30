// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Axiotypic.Numerics.Serialization;

/// <summary>Reads a stream in order and hashes what it reads.</summary>
internal sealed class SavedFileInput
{
    // The first allocation for an array in a stream of unknown length, and the most to read in one call.
    private const int FirstBytes = 1 << 16;
    private const int ChunkBytes = 1 << 20;

    private readonly Stream _source;
    private readonly IncrementalHash _hash;

    public SavedFileInput(Stream source, IncrementalHash hash)
    {
        _source = source;
        _hash = hash;
        Length = source.CanSeek ? Math.Max(0, source.Length - source.Position) : null;
    }

    /// <summary>Gets the number of bytes from the start of the file to the end of the stream, if the stream knows it.</summary>
    public long? Length { get; }

    /// <summary>Checks the length against the file limit and the stream before allocating storage.</summary>
    /// <param name="expected">The length of the file, or of the part that is known so far.</param>
    /// <param name="limits">The caller's limits on the file.</param>
    /// <param name="complete">Whether <paramref name="expected"/> is the whole file.</param>
    public void CheckLength(long expected, SavedFileLimits limits, bool complete)
    {
        if (expected > limits.MaxFileBytes)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, "The file is too long.");
        }

        if (Length < expected)
        {
            throw Truncated("The stream is shorter than the file says.");
        }

        if (complete && Length > expected)
        {
            throw Trailing();
        }
    }

    /// <summary>Reads exactly <paramref name="count"/> values. The caller has checked the count against the limits.</summary>
    public T[] ReadValues<T>(int count, string place) where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        var values = new T[Length is null ? Math.Min(count, FirstBytes / size) : count];
        var filled = 0;
        while (true)
        {
            while (filled < values.Length)
            {
                var part = values.AsSpan(filled, Math.Min(values.Length - filled, ChunkBytes / size));
                Fill(part, place);
                filled += part.Length;
            }

            if (filled == count)
            {
                return values;
            }

            // Enlarge only after the stream has supplied as much as before.
            Array.Resize(ref values, (int)Math.Min(count, 2L * values.Length));
        }
    }

    /// <summary>Reads text to the end of the stream, and enlarges its storage only as bytes arrive.</summary>
    /// <param name="start">The bytes that the caller has already read.</param>
    /// <param name="limit">The maximum length of the text, with its start.</param>
    public ReadOnlySpan<byte> ReadText(ReadOnlySpan<byte> start, int limit)
    {
        var text = new ArrayBufferWriter<byte>(FirstBytes);
        text.Write(start);
        while (text.WrittenCount <= limit)
        {
            // Ask for one byte more than the limit, to tell a text of exactly that length from a longer one.
            var space = text.GetSpan();
            var count = _source.Read(space[..(int)Math.Min(space.Length, limit + 1L - text.WrittenCount)]);
            if (count == 0)
            {
                return text.WrittenSpan;
            }

            text.Advance(count);
        }

        throw SavedFileError.Load(SavedFileError.LimitExceeded, "The file is too long.");
    }

    /// <summary>Reads the checksum and compares it with the hash of every earlier byte.</summary>
    public void CheckHash()
    {
        Span<byte> expected = stackalloc byte[SHA256.HashSizeInBytes];
        _hash.GetHashAndReset(expected);
        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        Fill(actual, SavedFileHeader.ChecksumName);
        if (!actual.SequenceEqual(expected))
        {
            throw SavedFileError.Load(SavedFileError.Damaged, "The checksum does not match the content.");
        }
    }

    public void CheckEnd()
    {
        if (_source.ReadByte() != -1)
        {
            throw Trailing();
        }
    }

    private void Fill<T>(Span<T> values, string place) where T : unmanaged
    {
        // SAFETY: T is one of the 12 element types. Any bytes are a valid value of each except bool,
        // and nothing reads a bool until the check below has passed.
        unsafe
        {
            var bytes = MemoryMarshal.AsBytes(values);
            if (_source.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) < bytes.Length)
            {
                throw Truncated($"The stream ends inside '{place}'.");
            }

            _hash.AppendData(bytes);
            if (typeof(T) == typeof(bool) && bytes.ContainsAnyExceptInRange((byte)0, (byte)1))
            {
                throw SavedFileError.Load(SavedFileError.InvalidValue, $"A true or false value in '{place}' is not 0 or 1.");
            }

            if (!BitConverter.IsLittleEndian)
            {
                SavedElementType.ReverseBytes(bytes, Unsafe.SizeOf<T>());
            }
        }
    }

    private static FormatException Truncated(string message) => SavedFileError.Load(SavedFileError.Truncated, message);

    private static FormatException Trailing() =>
        SavedFileError.Load(SavedFileError.TrailingData, "The stream continues after the end of the file.");
}
