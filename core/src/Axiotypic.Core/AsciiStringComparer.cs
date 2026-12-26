// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Runtime.Helpers;

namespace Axiotypic;

/// <summary>
/// Ordinal comparer for <see cref="AsciiString"/> values. Use <see cref="CaseSensitive"/> for
/// ordinal comparison and <see cref="IgnoreCase"/> for ordinal, case-insensitive comparison.
/// </summary>
public abstract class AsciiStringComparer : IComparer<AsciiString>, IEqualityComparer<AsciiString>
{
    /// <summary>
    /// A comparer that distinguishes uppercase and lowercase ASCII letters.
    /// </summary>
    public static readonly AsciiStringComparer CaseSensitive = new AsciiCharSequenceComparerCaseSensitive();

    /// <summary>
    /// A comparer that treats corresponding uppercase and lowercase ASCII letters as equal.
    /// </summary>
    /// <remarks>
    /// Letters compare as lowercase, so characters such as <c>_</c> sort before them.
    /// <see cref="StringComparer.OrdinalIgnoreCase"/> compares letters as uppercase and sorts these after them.
    /// </remarks>
    public static readonly AsciiStringComparer IgnoreCase = new AsciiCharSequenceComparerIgnoreCase();

    /// <summary>
    /// Initializes the base comparer. Intended for derived-class use only.
    /// </summary>
    protected AsciiStringComparer()
    {
    }

    /// <inheritdoc/>
    public abstract int Compare(AsciiString x, AsciiString y);

    /// <inheritdoc/>
    public abstract bool Equals(AsciiString x, AsciiString y);

    /// <inheritdoc/>
    public abstract int GetHashCode(AsciiString obj);

    private sealed class AsciiCharSequenceComparerCaseSensitive : AsciiStringComparer
    {
        public override int Compare(AsciiString x, AsciiString y)
        {
            return x.CompareTo(y);
        }

        public override bool Equals(AsciiString x, AsciiString y)
        {
            return x.Equals(y);
        }

        public override int GetHashCode(AsciiString obj)
        {
            return obj.GetHashCode();
        }
    }

    private sealed class AsciiCharSequenceComparerIgnoreCase : AsciiStringComparer
    {
        public override int Compare(AsciiString x, AsciiString y)
        {
            return x.CompareToIgnoreCase(y);
        }

        public override bool Equals(AsciiString x, AsciiString y)
        {
            return x.EqualsIgnoreCase(y);
        }

        public override int GetHashCode(AsciiString obj)
        {
            var source = obj.AsBytes();

            // Keep the temporary storage bounded even for long keys.
            Span<byte> buffer = stackalloc byte[MemoryThresholds.StackallocByteThreshold];
            var hash = new HashCode();
            while (!source.IsEmpty)
            {
                var length = Math.Min(source.Length, buffer.Length);
                _ = Ascii.ToUpper(source[..length], buffer, out var written);
                hash.AddBytes(buffer[..written]);
                source = source[length..];
            }

            return hash.ToHashCode();
        }
    }
}
