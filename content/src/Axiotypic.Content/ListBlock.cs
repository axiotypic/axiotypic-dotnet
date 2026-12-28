// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>A list of short items.</summary>
public sealed class ListBlock : Block
{
    /// <param name="kind">What marks each item.</param>
    /// <param name="items">The items, in order. The list copies them.</param>
    /// <exception cref="ArgumentException">An item is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not one of the values of <see cref="ListKind"/>.</exception>
    public ListBlock(ListKind kind, params RichText[] items)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)kind, (uint)ListKind.Numbered, nameof(kind));
        ArgumentNullException.ThrowIfNull(items);
        if (Array.IndexOf(items, null) >= 0)
        {
            throw new ArgumentException("An item is missing.", nameof(items));
        }

        (Kind, Items) = (kind, [.. items]);
    }

    /// <summary>What marks each item.</summary>
    public ListKind Kind { get; }

    /// <summary>The items, in order.</summary>
    public ImmutableArray<RichText> Items { get; }
}
