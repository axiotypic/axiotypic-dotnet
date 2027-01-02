// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Plot;

/// <summary>Gives each item a horizontal position, without changing the order in its layer.</summary>
internal static class LayerPlacement
{
    private const int Sweeps = 16;

    // A long arrow should stay straight, so its steps pull harder than an arrow between two variables.
    private const double ThroughLayers = 8;
    private const double ToVariable = 2;
    // Holds each row near the middle of its space, and an arrow between pinned variables near a straight line.
    private const double ToRest = 0.25;

    /// <summary>Sets the position of each free item. The items must fit in the spaces between the pinned items.</summary>
    internal static void Place(Layer[] layers, double pageWidth, double em)
    {
        List<Run>[] runs = [.. layers.Select(_ => new List<Run>())];
        for (int i = 0; i < layers.Length; i++)
        {
            int next = 0;
            foreach (var gap in layers[i].Gaps(pageWidth, em))
            {
                var run = new Run([.. layers[i].Items.Skip(next).TakeWhile(item => item.Pin is null)], gap, em);
                next += run.Count + 1;
                runs[i].Add(run);
            }
        }

        // Each step solves one row exactly for the rows beside it, so the arrows get shorter and straighter.
        for (int sweep = 0; sweep < Sweeps; sweep++)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                foreach (var run in runs[sweep % 2 == 0 ? i : layers.Length - 1 - i])
                {
                    run.MoveTowardNeighbors();
                }
            }
        }
    }

    /// <summary>Straightens an arrow across the layers that it skips, as far as the items beside it allow.</summary>
    internal static void Straighten(IReadOnlyList<LayerItem> steps, Layer[] layers, int first, double pageWidth, double em)
    {
        int start = 0;
        while (start < steps.Count)
        {
            double low = double.NegativeInfinity, high = double.PositiveInfinity, sum = 0;
            int end = start;
            for (; end < steps.Count; end++)
            {
                var items = layers[first + end].Items;
                int place = steps[end].Place;
                double left = place == 0 ? em / 4 : items[place - 1].Right + em;
                double right = place == items.Count - 1 ? pageWidth - em / 4 : items[place + 1].Left - em;
                // Rounding can leave the item just outside its own space.
                left = Math.Min(left, steps[end].X);
                right = Math.Max(right, steps[end].X);
                if (Math.Max(low, left) > Math.Min(high, right))
                {
                    break;
                }

                (low, high) = (Math.Max(low, left), Math.Min(high, right));
                sum += steps[end].X;
            }

            double x = Math.Clamp(sum / (end - start), low, high);
            for (; start < end; start++)
            {
                steps[start].X = x;
            }
        }
    }

    /// <summary>Neighboring free items between two pinned items or page edges.</summary>
    private sealed class Run
    {
        private readonly List<LayerItem> _items;
        // The distance of each center from the first one when the items are as close as they may be.
        private readonly double[] _offsets;
        private readonly double[] _rest;
        private readonly Stack<(double Sum, double Weight, int Count)> _blocks;
        private readonly double _low;
        private readonly double _high;

        internal Run(List<LayerItem> items, Gap gap, double em)
        {
            _items = items;
            _offsets = new double[items.Count];
            _rest = new double[items.Count];
            _blocks = new(items.Count);
            if (items.Count == 0)
            {
                return;
            }

            double used = items.Sum(item => item.Width) + em * (items.Count - 1);
            double space = gap.Right - gap.Left - used;
            // Spread neighboring variables out on a wide page.
            int gaps = items.Zip(items.Skip(1)).Count(pair =>
                pair.First.Variable is not null && pair.Second.Variable is not null);
            double extra = gaps > 0 ? Math.Clamp(space / (gaps + 1), 0, 2 * em) : 0;
            for (int i = 1; i < items.Count; i++)
            {
                bool both = items[i - 1].Variable is not null && items[i].Variable is not null;
                _offsets[i] = _offsets[i - 1] + (items[i - 1].Width + items[i].Width) / 2 + em + (both ? extra : 0);
            }

            double start = gap.Left + (space - extra * gaps) / 2 + items[0].Width / 2;
            _low = Math.Min(gap.Left + items[0].Width / 2, start);
            _high = Math.Max(gap.Right - items[^1].Width / 2 - _offsets[^1], start);
            for (int i = 0; i < items.Count; i++)
            {
                items[i].X = start + _offsets[i];
                _rest[i] = items[i].Target ?? items[i].X;
            }
        }

        internal int Count => _items.Count;

        // Finds the positions in this row with the least weighted squared distance to their neighbors, in order and with
        // the gaps. Merge neighboring items into a block while they would overlap.
        internal void MoveTowardNeighbors()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                double weight = ToRest;
                double sum = weight * _rest[i];
                AddNeighbors(item.Above);
                AddNeighbors(item.Below);

                (double Sum, double Weight, int Count) block = (sum - weight * _offsets[i], weight, 1);
                while (_blocks.TryPeek(out var before) && before.Sum / before.Weight >= block.Sum / block.Weight)
                {
                    _blocks.Pop();
                    block = (before.Sum + block.Sum, before.Weight + block.Weight, before.Count + block.Count);
                }

                _blocks.Push(block);

                void AddNeighbors(List<LayerItem> neighbors)
                {
                    foreach (var other in neighbors)
                    {
                        double pull = item.Variable is null && other.Variable is null ? ThroughLayers
                            : item.Variable is null || other.Variable is null ? ToVariable : 1;
                        weight += pull;
                        sum += pull * other.X;
                    }
                }
            }

            int end = _items.Count;
            while (_blocks.TryPop(out var block))
            {
                double start = Math.Clamp(block.Sum / block.Weight, _low, _high);
                for (int i = 0; i < block.Count; i++)
                {
                    end--;
                    _items[end].X = start + _offsets[end];
                }
            }
        }
    }
}
