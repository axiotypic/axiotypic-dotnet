// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Plot;

/// <summary>Orders the items in each layer so that few arrows cross.</summary>
/// <remarks>
/// Like dot, this sorts each layer by the average place of its neighbors and then moves single items, and it keeps the best
/// order that it finds. See Gansner et al. (1993), https://doi.org/10.1109/32.221135. The order of the pinned items never
/// changes. A free item can move past a pinned one if there is room for it.
/// </remarks>
internal sealed class LayerOrder
{
    // The limits bound the time. Later passes rarely help.
    private const int MaximumPasses = 24;
    private const int MaximumWastedPasses = 4;
    private const int MaximumRounds = 12;
    private const int MaximumMirrorsPerLayer = 3;

    // One pass over a dense graph can take seconds, so also limit the number of steps. Counting steps and not time gives
    // the same order on every machine.
    private const long MaximumWork = 100_000_000;

    // A crossing costs one. The initial work check bounds the number of crossing pairs below this penalty.
    private const double OverflowCost = MaximumWork;
    // Among equal numbers of crossings, prefer the arrows that stay near a straight line. This is the cost of a page width.
    private const double DetourCost = 1e-3;
    // Costs that differ by less than this differ only by rounding.
    private const double Tie = 1e-9;

    private readonly Layer[] _layers;
    private readonly LongArrow[] _arrows;
    private readonly Gap[][] _gaps;
    private readonly double _pageWidth;
    private readonly double _em;
    private long _work;

    private LayerOrder(Layer[] layers, LongArrow[] arrows, double pageWidth, double em)
    {
        _layers = layers;
        _arrows = arrows;
        _em = em;
        _pageWidth = pageWidth;
        _gaps = [.. layers.Select(layer => layer.Gaps(pageWidth, em).ToArray())];
    }

    private bool HasWorkLeft => _work < MaximumWork;

    /// <summary>Reorders the items of each layer, which must start in declaration order.</summary>
    internal static void Reduce(Layer[] layers, LongArrow[] arrows, double pageWidth, double em) =>
        new LayerOrder(layers, arrows, pageWidth, em).Reduce();

    private void Reduce()
    {
        for (int i = 0; i < _layers.Length; i++)
        {
            FillGaps(_layers[i], _gaps[i]);
        }

        // The initial order already fits the page. A single layer has no arrows to improve.
        if (_layers.Length < 2 || !CanStartSearch())
        {
            return;
        }

        Improve();
        LayerItem[][] best = [.. _layers.Select(layer => layer.Items.ToArray())];
        double lowest = Cost();
        for (int pass = 0, wasted = 0; pass < MaximumPasses && wasted < MaximumWastedPasses && lowest >= 1 && HasWorkLeft; pass++)
        {
            Sort(down: pass % 2 == 0, reverseTies: pass % 4 >= 2);
            Improve();
            wasted = Keep() ? 0 : wasted + 1;
        }

        // A variable can need to change sides together with the arrows beside it, so also try the mirror image of each layer.
        int mirrors = MaximumMirrorsPerLayer * _layers.Length;
        for (int i = 0, wasted = 0; i < mirrors && wasted < _layers.Length && lowest >= 1 && HasWorkLeft; i++)
        {
            Restore();
            var layer = _layers[i % _layers.Length];
            layer.Items.Reverse();
            ReorderPins(layer);
            Improve();
            wasted = Keep() ? 0 : wasted + 1;
        }

        Restore();
        PreferDeclarationOrder();

        bool Keep()
        {
            double cost = Cost();
            if (cost > lowest - Tie)
            {
                return false;
            }

            (best, lowest) = ([.. _layers.Select(layer => layer.Items.ToArray())], cost);
            return true;
        }

        void Restore()
        {
            for (int i = 0; i < _layers.Length; i++)
            {
                _layers[i].Items.Clear();
                _layers[i].Items.AddRange(best[i]);
                _layers[i].Number();
            }
        }
    }

    // Check a whole pass before allocating a table. This bounds the square tables in MoveItems and the products of
    // neighboring layer sizes in Reroute. Also count pairs of arrows, since even a narrow layer can have many arrows.
    private bool CanStartSearch()
    {
        long left = MaximumWork;
        foreach (var layer in _layers)
        {
            long count = layer.Items.Count;
            if (count * count > left / 4)
            {
                return false;
            }

            left -= 4 * count * count;
            long arrows = layer.Items.Sum(item => (long)item.Below.Count);
            if (arrows > 0 && arrows > left / arrows)
            {
                return false;
            }

            left -= arrows * arrows;
        }

        return true;
    }

    // Starts with the free variables in declaration order. Each one takes the first gap between pinned items that has room.
    // Then each arrow takes the gap with room that is nearest to its straight line.
    private void FillGaps(Layer layer, Gap[] gaps)
    {
        var groups = gaps.Select(_ => new List<LayerItem>()).ToArray();
        double[] overflow = [.. gaps.Select(gap => gap.Left - gap.Right - _em)];
        foreach (var item in layer.Items.Where(item => item.Pin is null))
        {
            int[] open = [.. Enumerable.Range(0, gaps.Length).Where(gap => CostOf(overflow[gap] + item.Width + _em) == 0)];
            int gap = open.DefaultIfEmpty(0).MinBy(gap => Detour(item, gaps[gap]));
            groups[gap].Add(item);
            overflow[gap] += item.Width + _em;
        }

        if (overflow.Any(width => CostOf(width) > 0))
        {
            // A wide variable can come too late to find room. The page always has room for this other way to fill the gaps.
            groups = GapPacking.Pack(layer.Free, gaps, _em);
        }

        LayerItem[] pinned = [.. layer.Pinned];
        layer.Items.Clear();
        for (int i = 0; i < gaps.Length; i++)
        {
            layer.Items.AddRange(_layers.Length == 1
                ? groups[i].OrderBy(item => item.Declaration)
                : groups[i].OrderBy(item => item.Target ?? double.NegativeInfinity));
            layer.Items.AddRange(pinned.Skip(i).Take(1));
        }

        layer.Number();
    }

    // Sorts each layer by the average place of its neighbors in the layer before it.
    private void Sort(bool down, bool reverseTies)
    {
        for (int i = 0; i < _layers.Length; i++)
        {
            var layer = _layers[down ? i : _layers.Length - 1 - i];
            // An item with no neighbor on this side keeps its place.
            LayerItem[] joined = [.. layer.Items.Where(item => (down ? item.Above : item.Below).Count > 0)];
            int[] places = [.. joined.Select(item => item.Place)];
            LayerItem[] sorted = [.. joined
                .OrderBy(item => (down ? item.Above : item.Below).Average(other => other.Place))
                .ThenBy(item => reverseTies ? -item.Place : item.Place)];
            for (int j = 0; j < places.Length; j++)
            {
                layer.Items[places[j]] = sorted[j];
            }

            ReorderPins(layer);
        }
    }

    // Puts the pinned items back from left to right, in the places that pinned items hold now.
    private static void ReorderPins(Layer layer)
    {
        LayerItem[] pinned = [.. layer.Pinned];
        for (int i = 0, next = 0; next < pinned.Length; i++)
        {
            if (layer.Items[i].Pin is not null)
            {
                layer.Items[i] = pinned[next++];
            }
        }

        layer.Number();
    }

    // Moves items until nothing helps. It then tries some swaps that cost nothing, because they can make room for a better move.
    private void Improve()
    {
        bool swapped = false;
        for (int round = 0; round < MaximumRounds && HasWorkLeft; round++)
        {
            bool moved = false;
            for (int i = 0; i < _layers.Length; i++)
            {
                moved |= HasWorkLeft && MoveItems(_layers[i], _gaps[i]);
            }

            if (!moved)
            {
                foreach (var arrow in _arrows)
                {
                    moved |= HasWorkLeft && Reroute(arrow);
                }
            }

            if (!moved)
            {
                if (swapped)
                {
                    return;
                }

                swapped = true;
                foreach (var layer in _layers)
                {
                    SwapTies(layer);
                }
            }
        }
    }

    // Moves each free item to the place in its layer that gives the fewest crossings.
    private bool MoveItems(Layer layer, Gap[] gaps)
    {
        int count = layer.Items.Count;
        if (count < 2)
        {
            return false;
        }

        // Counting the crossings of two items takes a few times longer than looking up one place for an arrow.
        _work += 4L * count * count;
        LayerItem[] items = [.. layer.Items];
        // Entry (i, j) is the number of crossings between the arrows of the two items if the first is on the left.
        var crossings = new int[count * count];
        for (int i = 0; i < count; i++)
        {
            for (int j = i + 1; j < count; j++)
            {
                (crossings[i * count + j], crossings[j * count + i]) = Crossings(items[i], items[j]);
            }
        }

        bool moved = false;
        var costs = new double[count];
        // Move the items in place. Until Number runs, Place still indexes the original crossing table.
        for (int item = 0; item < count; item++)
        {
            if (items[item].Pin is not null)
            {
                continue;
            }

            int current = layer.Items.IndexOf(items[item]);
            layer.Items.RemoveAt(current);
            PlaceCosts(layer.Items, gaps, items[item], costs);
            // Start at the left, then count how the crossings change as the item passes each of the others.
            int found = 0;
            foreach (var other in layer.Items)
            {
                found += crossings[item * count + other.Place];
            }

            costs[0] += found;
            for (int i = 1; i < count; i++)
            {
                int passed = layer.Items[i - 1].Place;
                found += crossings[passed * count + item] - crossings[item * count + passed];
                costs[i] += found;
            }

            int best = current;
            for (int i = 0; i < count; i++)
            {
                if (costs[i] < costs[best] - Tie)
                {
                    best = i;
                }
            }

            layer.Items.Insert(best, items[item]);
            moved |= best != current;
        }

        layer.Number();
        return moved;
    }

    // Takes an arrow out and puts it back on the path with the fewest crossings. Moving one step at a time cannot do this,
    // because the steps above and below it would then hold it in place.
    private bool Reroute(LongArrow arrow)
    {
        var steps = arrow.Steps;
        int[] current = [.. steps.Select(step => step.Place)];
        for (int i = 0; i < steps.Length; i++)
        {
            _layers[arrow.FirstLayer + i].Items.RemoveAt(current[i]);
            _layers[arrow.FirstLayer + i].Number();
        }

        // For each place in a layer, find the lowest cost of a path to it from the cause, and the place above on that path.
        int[] starts = [arrow.From.Place];
        double[] costs = [0];
        double currentCost = 0;
        var origins = new int[steps.Length + 1][];
        for (int i = 0; i <= steps.Length; i++)
        {
            int layer = arrow.FirstLayer + i;
            bool last = i == steps.Length;
            int[] ends = last ? [arrow.To.Place] : [.. Enumerable.Range(0, _layers[layer].Items.Count + 1)];
            var placeCosts = new double[ends.Length];
            if (!last)
            {
                PlaceCosts(_layers[layer].Items, _gaps[layer], steps[i], placeCosts);
            }

            var table = new CrossingTable(_layers[layer - 1], _layers[layer], arrow);
            _work += (long)starts.Length * ends.Length;
            var next = new double[ends.Length];
            origins[i] = new int[ends.Length];
            for (int end = 0; end < ends.Length; end++)
            {
                next[end] = double.PositiveInfinity;
                for (int start = 0; start < starts.Length; start++)
                {
                    double cost = costs[start] + table.Count(starts[start], ends[end]);
                    if (cost < next[end] - Tie)
                    {
                        (next[end], origins[i][end]) = (cost, start);
                    }
                }

                next[end] += placeCosts[end];
            }

            int from = i == 0 ? 0 : current[i - 1];
            int to = last ? 0 : current[i];
            currentCost += table.Count(starts[from], ends[to]) + placeCosts[to];
            (starts, costs) = (ends, next);
        }

        bool better = costs[0] < currentCost - Tie;
        for (int i = steps.Length - 1, place = 0; i >= 0; i--)
        {
            place = origins[i + 1][place];
            _layers[arrow.FirstLayer + i].Items.Insert(better ? place : current[i], steps[i]);
            _layers[arrow.FirstLayer + i].Number();
        }

        return better;
    }

    // Swaps neighbors whose arrows cross equally often either way.
    private static void SwapTies(Layer layer)
    {
        for (int i = 1; i < layer.Items.Count; i++)
        {
            var (left, right) = (layer.Items[i - 1], layer.Items[i]);
            if (left.Pin is null && right.Pin is null && Crossings(left, right) is var (kept, swapped) && kept == swapped && kept > 0)
            {
                layer.Swap(i - 1);
            }
        }
    }

    // Puts neighbors in declaration order if this adds no crossing.
    private void PreferDeclarationOrder()
    {
        foreach (var layer in _layers)
        {
            for (int i = 1; i < layer.Items.Count; i++)
            {
                var (left, right) = (layer.Items[i - 1], layer.Items[i]);
                if (left.Pin is null && right.Pin is null && left.Declaration > right.Declaration
                    && Crossings(left, right) is var (kept, swapped) && swapped <= kept)
                {
                    // Every swap puts one more pair in order, so going back a step still ends.
                    layer.Swap(i - 1);
                    i = Math.Max(0, i - 2);
                }
            }
        }
    }

    // Counts the crossings between the arrows of two items, with the first on the left and then on the right.
    private static (int Left, int Right) Crossings(LayerItem first, LayerItem second)
    {
        int left = 0, right = 0;
        Count(first.Above, second.Above);
        Count(first.Below, second.Below);
        return (left, right);

        void Count(List<LayerItem> firsts, List<LayerItem> seconds)
        {
            foreach (var a in firsts)
            {
                foreach (var b in seconds)
                {
                    left += a.Place > b.Place ? 1 : 0;
                    right += a.Place < b.Place ? 1 : 0;
                }
            }
        }
    }

    private double Cost()
    {
        double cost = 0;
        for (int i = 0; i < _layers.Length; i++)
        {
            var items = _layers[i].Items;
            cost += Overflow(items, _gaps[i]).Sum(CostOf);
            int gap = 0;
            foreach (var item in items)
            {
                cost += Detour(item, _gaps[i][gap]);
                gap += item.Pin is null ? 0 : 1;
            }

            // Take the arrows from left to right. Each one crosses the earlier arrows that end further to the right.
            int[] ends = [.. items.SelectMany(item => item.Below.Select(below => below.Place).Order())];
            for (int j = 1; j < ends.Length; j++)
            {
                for (int k = 0; k < j; k++)
                {
                    cost += ends[k] > ends[j] ? 1 : 0;
                }
            }
        }

        return cost;
    }

    // Gives the width that the free items need beyond the space in each gap between pinned items.
    private double[] Overflow(List<LayerItem> items, Gap[] gaps)
    {
        double[] overflow = [.. gaps.Select(gap => gap.Left - gap.Right - _em)];
        int gap = 0;
        foreach (var item in items)
        {
            if (item.Pin is null)
            {
                overflow[gap] += item.Width + _em;
            }
            else
            {
                gap++;
            }
        }

        return overflow;
    }

    // Gives the cost, before any crossings, of adding an item at each place.
    private void PlaceCosts(List<LayerItem> items, Gap[] gaps, LayerItem added, double[] costs)
    {
        // Without a pinned item, every order needs the same width.
        if (gaps.Length == 1)
        {
            Array.Clear(costs);
            return;
        }

        double[] overflow = Overflow(items, gaps);
        for (int i = 0, gap = 0; i <= items.Count; i++)
        {
            costs[i] = CostOf(overflow[gap] + added.Width + _em) - CostOf(overflow[gap]) + Detour(added, gaps[gap]);
            gap += i < items.Count && items[i].Pin is not null ? 1 : 0;
        }
    }

    private double CostOf(double overflow) =>
        overflow > LayeredLayout.FitTolerance(_em) ? OverflowCost * (1 + overflow / _em) : 0;

    private double Detour(LayerItem item, Gap gap) => item.Target is not { } target ? 0
        : DetourCost * Math.Max(0, Math.Max(gap.Left - target, target - gap.Right)) / _pageWidth;

    /// <summary>Counts how many of the arrows between two layers another arrow would cross.</summary>
    private readonly struct CrossingTable
    {
        // Entry (start, end) is the number of arrows that begin before the first and end before the second.
        private readonly int[] _totals;
        private readonly int _rows;
        private readonly int _columns;

        internal CrossingTable(Layer above, Layer below, LongArrow arrow)
        {
            _rows = above.Items.Count + 1;
            _columns = below.Items.Count + 1;
            _totals = new int[_rows * _columns];
            foreach (var from in above.Items)
            {
                foreach (var to in from.Below)
                {
                    // Two arrows that share an end never cross beside it. This also leaves out the arrow itself.
                    if (from != arrow.From && to != arrow.To)
                    {
                        _totals[(from.Place + 1) * _columns + to.Place + 1]++;
                    }
                }
            }

            for (int row = 1; row < _rows; row++)
            {
                for (int column = 1, sum = 0; column < _columns; column++)
                {
                    sum += _totals[row * _columns + column];
                    _totals[row * _columns + column] = sum + _totals[(row - 1) * _columns + column];
                }
            }
        }

        internal int Count(int start, int end) =>
            _totals[(start + 1) * _columns - 1] + _totals[(_rows - 1) * _columns + end] - 2 * _totals[start * _columns + end];
    }
}
