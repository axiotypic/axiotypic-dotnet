// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Plot;

/// <summary>Divides the free items of a layer between its gaps, so that as little as possible goes in the last one.</summary>
/// <remarks>Only the last gap grows with the page. A bounded search keeps the narrowest page it finds.</remarks>
internal sealed class GapPacking
{
    // Few layers have several pinned items and enough free items to reach this. The search then keeps its best answer.
    private const int MaximumSteps = 20_000;

    private readonly LayerItem[] _items;
    private readonly double[] _room;
    private readonly int[] _gaps;
    private readonly double _em;
    private int[] _best = [];
    private double _least = double.PositiveInfinity;
    private int _steps;

    private GapPacking(IEnumerable<LayerItem> items, Gap[] gaps, double em)
    {
        // The widest items have the fewest choices, so place them first.
        _items = [.. items.OrderByDescending(item => item.Width)];
        // An item also takes the space of one em before the next one.
        _room = [.. gaps[..^1].Select(gap => gap.Right - gap.Left + em + LayeredLayout.FitTolerance(em))];
        _gaps = new int[_items.Length];
        _em = em;
    }

    /// <summary>Gives the items for each gap. The last gap takes what fits in no other, whatever its own width.</summary>
    internal static List<LayerItem>[] Pack(IEnumerable<LayerItem> items, Gap[] gaps, double em)
    {
        var packing = new GapPacking(items, gaps, em);
        packing.Search(0, 0, packing._items.Sum(item => item.Width + em));
        List<LayerItem>[] groups = [.. gaps.Select(_ => new List<LayerItem>())];
        for (int i = 0; i < packing._items.Length; i++)
        {
            groups[packing._best[i]].Add(packing._items[i]);
        }

        return groups;
    }

    // Tries each gap for the next item. The first answer puts every item in the first gap that has room for it.
    private void Search(int next, double left, double remaining)
    {
        // Even if the other items filled the gaps completely, this much would be left for the last gap.
        double bound = left + Math.Max(0, remaining - _room.Sum(room => Math.Max(0, room)));
        if (bound >= _least - LayeredLayout.FitTolerance(_em) || (_steps++ >= MaximumSteps && _best.Length > 0))
        {
            return;
        }

        if (next == _items.Length)
        {
            _least = left;
            _best = [.. _gaps];
            return;
        }

        double size = _items[next].Width + _em;
        // Equal items can change places, so give them gaps in order.
        int first = next > 0 && _items[next - 1].Width == _items[next].Width ? _gaps[next - 1] : 0;
        for (int gap = first; gap <= _room.Length; gap++)
        {
            _gaps[next] = gap;
            if (gap == _room.Length)
            {
                Search(next + 1, left + size, remaining - size);
            }
            else if (_room[gap] >= size)
            {
                _room[gap] -= size;
                Search(next + 1, left, remaining - size);
                _room[gap] += size;
            }
        }
    }
}
