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
        if (gaps.Length == 1)
        {
            return [[.. items]];
        }

        var packing = new GapPacking(items, gaps, em);
        int[] best = packing.Search();
        List<LayerItem>[] groups = [.. gaps.Select(_ => new List<LayerItem>())];
        for (int i = 0; i < packing._items.Length; i++)
        {
            groups[best[i]].Add(packing._items[i]);
        }

        return groups;
    }

    // Tries each gap for the next item. The first answer puts every item in the first gap that has room for it.
    private int[] Search()
    {
        int[] best = [];
        double least = double.PositiveInfinity;
        int steps = 0;
        // A layer can have many more items than the call stack can hold. Save a choice only if another gap is possible.
        var choices = new Stack<(int Next, int Gap, double Left, double Remaining)>();
        choices.Push((0, -1, 0, _items.Sum(item => item.Width + _em)));
        while (choices.TryPop(out var state))
        {
            var (next, gap, left, remaining) = state;
            if (gap < 0)
            {
                // Always finish the first packing, even when the layer has more items than the search limit.
                if (best.Length > 0)
                {
                    if (steps >= MaximumSteps)
                    {
                        break;
                    }

                    // Even if the other items filled the gaps completely, this much would be left for the last gap.
                    double bound = left + Math.Max(0, remaining - _room.Sum(room => Math.Max(0, room)));
                    if (bound >= least - LayeredLayout.FitTolerance(_em))
                    {
                        continue;
                    }
                }

                steps++;
                if (next == _items.Length)
                {
                    least = left;
                    best = [.. _gaps];
                    continue;
                }

                // Equal items can change places, so give them gaps in order.
                gap = next > 0 && _items[next - 1].Width == _items[next].Width ? _gaps[next - 1] : 0;
            }
            else
            {
                // Undo the previous choice before trying the next gap.
                _room[gap++] += _items[next].Width + _em;
            }

            double size = _items[next].Width + _em;
            while (gap < _room.Length && _room[gap] < size)
            {
                gap++;
            }

            _gaps[next] = gap;
            if (gap < _room.Length)
            {
                choices.Push((next, gap, left, remaining));
                _room[gap] -= size;
            }
            else
            {
                left += size;
            }

            choices.Push((next + 1, -1, left, remaining - size));
        }

        return best;
    }
}
