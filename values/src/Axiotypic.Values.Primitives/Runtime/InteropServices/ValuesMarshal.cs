// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Values.Primitives.Runtime.InteropServices;

// Views between AsciiChar and byte spans. AsciiChar is a sequential struct with one byte field, so the
// two have the same size, no padding and the same alignment, and every byte is a valid AsciiChar bit
// pattern. That a byte is ASCII is AsciiChar's own invariant, not a memory-safety one: callers may view
// unchecked bytes as AsciiChar to compare or validate them, but store one only after checking it.
internal static class ValuesMarshal
{
    public static ReadOnlySpan<AsciiChar> AsAsciiChars(ReadOnlySpan<byte> span)
    {
        // SAFETY: AsciiChar and byte have the same size and alignment, and every byte is a valid
        // AsciiChar representation. The view keeps the span's bounds and lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<byte, AsciiChar>(span);
        }
    }

    public static Span<AsciiChar> AsAsciiChars(Span<byte> span)
    {
        // SAFETY: as above, and writes through either view store one valid byte.
        unsafe
        {
            return MemoryMarshal.Cast<byte, AsciiChar>(span);
        }
    }

    public static ReadOnlySpan<byte> AsBytes(ReadOnlySpan<AsciiChar> span)
    {
        // SAFETY: AsciiChar is one byte with no padding. The view keeps the span's bounds and lifetime.
        unsafe
        {
            return MemoryMarshal.AsBytes(span);
        }
    }

    public static Span<byte> AsBytes(Span<AsciiChar> span)
    {
        // SAFETY: as above, and every byte written through the view is a valid AsciiChar representation.
        unsafe
        {
            return MemoryMarshal.AsBytes(span);
        }
    }
}
