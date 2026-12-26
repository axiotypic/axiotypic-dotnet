// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values;

internal static class UriPathHelper
{
    public static TPath Create<TPath>(AsciiString path)
        where TPath : struct, IValue<TPath, AsciiString>
    {
        return TPath.TryFromValue(path, out var result)
            ? result
            : throw new ArgumentOutOfRangeException(nameof(path), $"Invalid {typeof(TPath).Name} path.");
    }

    public static AsciiString ParseAscii(string path, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length <= maxLength)
        {
            return AsciiString.Parse(path, null);
        }

        // Preserve the format error for non-ASCII text even when the path is also too long.
        if (!System.Text.Ascii.IsValid(path))
        {
            throw new FormatException("Invalid ASCII path.");
        }

        throw new ArgumentOutOfRangeException(nameof(path));
    }

    public static ReadOnlyMemory<T> CheckLength<T>(ReadOnlyMemory<T> path, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(path.Length, maxLength, nameof(path));
        return path;
    }

    public static bool TryParseSanitized<TPath>(ReadOnlySpan<char> text, out TPath value)
        where TPath : struct, ISpanSerializable<TPath>
    {
        text = text.TrimOnce('/');
        value = default;
        if (text.IsEmpty || text.Length > TPath.MaxSerializedCharLength)
        {
            return text.IsEmpty;
        }

        var rented = SpanOwner<char>.Empty;
        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(text.Length)
            ? stackalloc char[text.Length]
            : (rented = SpanOwner<char>.Allocate(text.Length)).Span;

        using (rented)
        {
            // Invariant lower case would turn some non-ASCII text, such as the Kelvin sign, into ASCII.
            return System.Text.Ascii.ToLower(text, buffer, out var written) == OperationStatus.Done
                && TPath.TryParse(buffer[..written], null, out value);
        }
    }

    // Each part is a valid relative path of the same kind. Inserting one slash between nonempty
    // parts preserves the segment rules, so only the combined length needs checking.
    public static AsciiString Join(int maxLength, params ReadOnlySpan<AsciiString> paths)
    {
        var length = 0;
        AsciiString last = default;
        foreach (var path in paths)
        {
            if (!path.IsEmpty)
            {
                length += path.Length + (length == 0 ? 0 : 1);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(length, maxLength, nameof(paths));
                last = path;
            }
        }

        if (length == last.Length)
        {
            return last;
        }

        var rented = SpanOwner<byte>.Empty;
        Span<byte> buffer = MemoryThresholds.CanStackalloc<byte>(length)
            ? stackalloc byte[length]
            : (rented = SpanOwner<byte>.Allocate(length)).Span;

        using (rented)
        {
            var position = 0;
            foreach (var path in paths)
            {
                if (path.IsEmpty)
                {
                    continue;
                }

                if (position > 0)
                {
                    buffer[position++] = (byte)'/';
                }

                path.AsBytes().CopyTo(buffer[position..]);
                position += path.Length;
            }

            return AsciiString.Parse(buffer, CultureInfo.InvariantCulture);
        }
    }

    public static string ToAbsolutePath(AsciiString path)
    {
        return path.IsEmpty ? "/" : string.Create(path.Length + 2, path, static (buffer, value) =>
        {
            buffer[0] = '/';
            _ = value.TryFormat(buffer[1..^1], out _, default, CultureInfo.InvariantCulture);
            buffer[^1] = '/';
        });
    }
}
