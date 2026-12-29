// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A variable, or the place where an arrow passes through a layer that it skips.</summary>
/// <param name="declaration">The place of the variable, or of the cause of the arrow, in declaration order.</param>
/// <param name="variable">The variable, or null for an arrow, which has no width.</param>
/// <param name="width">The width of the outline.</param>
/// <param name="pin">The center that the caller chose, if any.</param>
internal sealed class LayerItem(int declaration, DagVariable? variable, double width, PointD? pin)
{
    internal int Declaration { get; } = declaration;
    internal DagVariable? Variable { get; } = variable;
    internal double Width { get; } = width;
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
    internal double Top { get; set; }
    internal double Bottom { get; set; }

    /// <summary>Gets the items that the caller placed, from left to right.</summary>
    internal IEnumerable<LayerItem> Pinned => Items.Where(item => item.Pin is not null).OrderBy(item => item.X);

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
