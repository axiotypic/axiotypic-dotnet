// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A variable, or the place where an arrow passes through a layer that it skips.</summary>
/// <param name="declaration">The place of the variable, or of the cause of the arrow, in declaration order.</param>
/// <param name="variable">The variable, or null for an arrow.</param>
/// <param name="size">The size of the outline. An arrow has none.</param>
/// <param name="pin">The center that the caller chose, if any.</param>
internal sealed class LayerItem(int declaration, DagVariable? variable, SizeD size, PointD? pin)
{
    internal int Declaration { get; } = declaration;
    internal DagVariable? Variable { get; } = variable;
    internal double Width { get; } = size.Width;
    internal double Height { get; } = size.Height;
    internal PointD? Pin { get; } = pin;

    /// <summary>Gets or sets where a straight arrow would pass, if the caller chose the position of an end.</summary>
    internal double? Target { get; set; }

    /// <summary>Gets the items in the layers directly above and below that an arrow joins to this one.</summary>
    internal List<LayerItem> Above { get; } = [];
    internal List<LayerItem> Below { get; } = [];

    /// <summary>Gets or sets the position from the left, counting from zero.</summary>
    internal int Place { get; set; }
    internal double X { get; set; } = pin?.X ?? 0;
    internal double Left => X - Width / 2;
    internal double Right => X + Width / 2;
}

/// <summary>An arrow that skips several layers.</summary>
internal sealed record LongArrow(LayerItem From, LayerItem To, LayerItem[] Steps, int FirstLayer);

/// <summary>A space between pinned items or page edges. The right edge comes before the left one if there is no space.</summary>
internal readonly record struct Gap(double Left, double Right);

/// <summary>One row of the diagram. The items stay in order from left to right.</summary>
internal sealed class Layer
{
    internal List<LayerItem> Items { get; } = [];
    internal double Top { get; private set; }
    internal double Bottom { get; private set; }

    /// <summary>Gets the height at which free variables have their centers.</summary>
    internal double Middle { get; private set; }

    /// <summary>Gets the items that the caller placed, from left to right.</summary>
    internal IEnumerable<LayerItem> Pinned => Items.Where(item => item.Pin is not null).OrderBy(item => item.X);
    internal IEnumerable<LayerItem> Free => Items.Where(item => item.Pin is null);
    internal bool HasPins => Items.Exists(item => item.Pin is not null);

    /// <summary>Gets the height of the tallest item that the caller did not place.</summary>
    internal double FreeHeight => Free.Select(item => item.Height).DefaultIfEmpty().Max();

    /// <summary>Fits the free items beside the pins and returns the height of the free items.</summary>
    internal double Place(double earliestTop)
    {
        double height = FreeHeight;
        double half = height / 2;
        double first = double.PositiveInfinity;
        Top = double.PositiveInfinity;
        Bottom = double.NegativeInfinity;
        foreach (var item in Items)
        {
            if (item.Pin is { } pin)
            {
                first = Math.Min(first, pin.Y);
                Top = Math.Min(Top, pin.Y - item.Height / 2);
                Bottom = Math.Max(Bottom, pin.Y + item.Height / 2);
            }
        }

        // Align with the first pin where possible. The center of a taller label can move up to keep the gap below
        // or down to clear the preceding layer. The pins themselves must still fit.
        Middle = earliestTop + half;
        if (double.IsFinite(first))
        {
            Middle = Math.Max(Middle, Math.Min(first, Bottom - half));
        }

        Top = Math.Min(Top, Middle - half);
        Bottom = Math.Max(Bottom, Middle + half);
        return height;
    }

    /// <summary>Gives the spaces for free items between the pinned items and the page edges.</summary>
    /// <remarks>Each space starts and ends one em from a pinned item.</remarks>
    internal IEnumerable<Gap> Gaps(double pageWidth, double em)
    {
        double left = em / 4;
        foreach (var item in Pinned)
        {
            yield return new(left, item.Left - em);
            left = item.Right + em;
        }

        yield return new(left, pageWidth - em / 4);
    }

    /// <summary>Gives the least width found by the packing search. The pinned items must not overlap.</summary>
    internal double LeastWidth(double em)
    {
        // Only the last space grows with the page.
        Gap[] gaps = [.. Gaps(0, em)];
        var last = GapPacking.Pack(Free, gaps, em)[^1];
        double left = gaps[^1].Left;
        // An empty space after a pinned item does not need the gap of one em.
        double right = last.Count > 0 ? left + last.Sum(item => item.Width + em) - em : HasPins ? left - em : left;
        return right + em / 4;
    }

    /// <summary>Swaps the items at a place and the one to its right.</summary>
    internal void Swap(int place)
    {
        (Items[place], Items[place + 1]) = (Items[place + 1], Items[place]);
        (Items[place].Place, Items[place + 1].Place) = (place, place + 1);
    }

    /// <summary>Tells each item its place after a change of order.</summary>
    internal void Number()
    {
        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].Place = i;
        }
    }
}
