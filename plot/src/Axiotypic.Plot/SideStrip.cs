// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>Something that explains the marks from beside a plot area or a grid.</summary>
internal abstract class SideItem
{
    /// <summary>Gets the width that it needs, without a gap.</summary>
    public abstract double Width { get; }

    /// <summary>Gets what it is, for a message, such as "the legend with the entry 'North'".</summary>
    public abstract string Description { get; }
}

/// <summary>The room that a layout keeps at its right for all items together.</summary>
/// <param name="Items">The items from the plot area outward. A color bar goes before the legend.</param>
internal sealed record SideStrip(ImmutableArray<SideItem> Items)
{
    // Between the plot area and the first item, and between two items.
    private const double ItemGap = 8;

    public static SideStrip Empty { get; } = new([]);

    /// <summary>Gets the width of the items, each with the gap before it. Without items it is zero.</summary>
    public double Width { get; } = Items.Sum(item => ItemGap + item.Width);

    /// <summary>Returns how far an item starts from the inner edge of the strip.</summary>
    public double OffsetOf(SideItem item) => Items.TakeWhile(other => other != item).Sum(other => other.Width + ItemGap) + ItemGap;

    /// <summary>Says which items take the room that something else needs.</summary>
    public string Explain(string loser)
    {
        var items = Items.Select(item => string.Create(
            CultureInfo.InvariantCulture, $"{item.Description} takes {Math.Ceiling(item.Width):G6} units of width"));
        return $"On the right, {string.Join(" and ", items)}. That leaves too little for {loser}. "
            + "Use a larger page, smaller text or shorter entries.";
    }
}
