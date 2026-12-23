// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Unicode;

/// <summary>
/// A range of the original text, counted in UTF-16 units.
/// </summary>
internal readonly record struct SourceRange(int Start, int Length)
{
    /// <summary>
    /// Gets the position after the last unit.
    /// </summary>
    public int End => Start + Length;

    /// <summary>
    /// Gets the smallest range that holds both ranges, and so also anything between them.
    /// </summary>
    public SourceRange Union(SourceRange other)
    {
        var start = Math.Min(Start, other.Start);
        return new(start, Math.Max(End, other.End) - start);
    }
}
