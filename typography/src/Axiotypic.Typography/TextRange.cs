// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Typography;

/// <summary>A part of a text, counted in zero-based UTF-16 units.</summary>
/// <param name="Start">The zero-based position of the first unit.</param>
/// <param name="Length">The number of units.</param>
/// <remarks>
/// <see cref="Start"/> and <see cref="End"/> form a half-open UTF-16 range, so <c>text[range.Start..range.End]</c>
/// slices the original string. Equality, hashing, deconstruction and <see cref="ToString"/> use only
/// <see cref="Start"/> and <see cref="Length"/>, so they never evaluate <see cref="End"/>.
/// </remarks>
public readonly record struct TextRange(int Start, int Length)
{
    /// <summary>The exclusive position after the last unit, equal to <see cref="Start"/> plus <see cref="Length"/>.</summary>
    /// <exception cref="OverflowException">
    /// <see cref="Start"/> plus <see cref="Length"/> does not fit in a 32-bit signed integer.
    /// </exception>
    public int End => checked(Start + Length);

    // Format only the stored fields so publicly constructed values whose End overflows do not fail in ToString.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(CultureInfo.CurrentCulture, $"Start = {Start}, Length = {Length}");
        return true;
    }
}
