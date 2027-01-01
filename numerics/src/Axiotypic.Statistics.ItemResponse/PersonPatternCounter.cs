// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Counts every pattern of answers that a person could give, to get the exact chance of a weighted sum.</summary>
/// <remarks>
/// Items with the same values form a group, and only the number of yes answers in a group matters. The counter splits the groups
/// into two halves and lists every sum of each half in order. One pass over both lists then adds up the chance of each pair. So 16
/// different items need two lists of 256 sums, and not one of 65,536.
/// </remarks>
internal sealed class PersonPatternCounter
{
    /// <summary>The most sums in one half, which is enough for 16 different items.</summary>
    /// <remarks>
    /// The time grows with the number of sums, and the formula gets better. With more sums than this, the formula gave a p-value
    /// below 0.1 that was from 0.85 to 1.09 times the exact one.
    /// </remarks>
    private const int Capacity = 256;

    private readonly Half _first = new();
    private readonly Half _second = new();

    /// <summary>Gets the number of sums in the longer half.</summary>
    public int LongestList => Math.Max(_first.Size, _second.Size);

    /// <summary>Shares the groups between the halves.</summary>
    /// <param name="sizes">The number of items in each group.</param>
    /// <returns>Whether both halves are small enough to count.</returns>
    public bool TryPrepare(ReadOnlySpan<int> sizes)
    {
        _first.Clear();
        _second.Clear();
        if (sizes.Length > 2 * Math.Log2(Capacity))
        {
            return false;
        }

        // Share out the largest groups first, each to the half with fewer sums.
        var counts = sizes.ToArray();
        foreach (var group in Enumerable.Range(0, counts.Length).OrderByDescending(group => counts[group]))
        {
            if (!(_first.Size <= _second.Size ? _first : _second).TryAdd(group, counts[group]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the chance that the weighted sum of the answers is no larger than the sum that was found.</summary>
    /// <param name="weights">The weight of a yes in each group.</param>
    /// <param name="logOdds">The log odds of a yes in each group.</param>
    /// <param name="found">The number of yes answers that were found in each group.</param>
    /// <param name="tolerance">Two sums this close are equal.</param>
    public double GetChance(ReadOnlySpan<double> weights, ReadOnlySpan<double> logOdds, ReadOnlySpan<int> found, double tolerance)
    {
        // Each half lists its sums less the sum that was found, in rising order.
        _first.List(weights, logOdds, found);
        _second.List(weights, logOdds, found);
        var (chance, below, next) = (0.0, 0.0, 0);
        for (var i = _first.Size - 1; i >= 0; i--)
        {
            while (next < _second.Size && _first.Sums[i] + _second.Sums[next] <= tolerance)
            {
                below += _second.Chances[next++];
            }

            chance += _first.Chances[i] * below;
        }

        return Math.Min(chance, 1);
    }

    private sealed class Half
    {
        private readonly List<(int Group, int Size)> _groups = [];
        private double[] _spareSums = new double[Capacity];
        private double[] _spareChances = new double[Capacity];

        public int Size { get; private set; } = 1;

        public double[] Sums { get; private set; } = new double[Capacity];

        public double[] Chances { get; private set; } = new double[Capacity];

        public void Clear()
        {
            _groups.Clear();
            Size = 1;
        }

        public bool TryAdd(int group, int size)
        {
            if (size >= Capacity || Size * (size + 1) > Capacity)
            {
                return false;
            }

            _groups.Add((group, size));
            Size *= size + 1;
            return true;
        }

        public void List(ReadOnlySpan<double> weights, ReadOnlySpan<double> logOdds, ReadOnlySpan<int> found)
        {
            (Sums[0], Chances[0]) = (0, 1);
            var length = 1;
            foreach (var (group, size) in _groups)
            {
                // Each number of yes answers moves the whole list by the same step, so each copy is in order already.
                var (logYes, logNo) = (PersonPatternTest.GetLogChance(logOdds[group], isYes: true),
                    PersonPatternTest.GetLogChance(logOdds[group], isYes: false));
                for (var yes = 0; yes <= size; yes++)
                {
                    // The order of the copies follows the sign of the weight, so that they start almost in order.
                    var count = weights[group] < 0 ? size - yes : yes;
                    var step = weights[group] * (count - found[group]);
                    var chance = Math.Exp(PersonPatternTest.GetLogChoices(size, count) + count * logYes + (size - count) * logNo);
                    for (var i = 0; i < length; i++)
                    {
                        _spareSums[yes * length + i] = Sums[i] + step;
                        _spareChances[yes * length + i] = Chances[i] * chance;
                    }
                }

                Swap();
                var total = length * (size + 1);
                for (var run = length; run < total; run *= 2)
                {
                    Merge(run, total);
                }

                length = total;
            }
        }

        /// <summary>Merges each pair of runs of this length.</summary>
        private void Merge(int run, int total)
        {
            for (var start = 0; start < total; start += 2 * run)
            {
                var (first, second) = (start, Math.Min(start + run, total));
                var (firstEnd, secondEnd) = (second, Math.Min(start + 2 * run, total));
                for (var i = start; i < secondEnd; i++)
                {
                    var from = second == secondEnd || (first < firstEnd && Sums[first] <= Sums[second]) ? first++ : second++;
                    (_spareSums[i], _spareChances[i]) = (Sums[from], Chances[from]);
                }
            }

            Swap();
        }

        private void Swap()
        {
            (Sums, _spareSums) = (_spareSums, Sums);
            (Chances, _spareChances) = (_spareChances, Chances);
        }
    }
}
