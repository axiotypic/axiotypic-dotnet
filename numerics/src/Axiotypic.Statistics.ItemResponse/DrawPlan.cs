// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Decides how many answers to draw for each set of people, and which of the draws to hold in memory at once.</summary>
/// <remarks>
/// <para>
/// A total that is shared out by the number of people gives a small group next to no draws. What they say about the items that
/// only this group answered, or about its curve of ability, is then mostly chance. So each item and each curve gets enough draws
/// of its own, from the people who answered the item or who belong to the curve.
/// </para>
/// <para>
/// The draws also have to outnumber the values of the fit, or those values explain a part of any derivative by chance. What
/// counts for an item or a curve is the values that its own draws settle. If some of the draws that settle a value come from
/// other people, this counts only the rest of it.
/// </para>
/// </remarks>
internal static class DrawPlan
{
    internal const int DrawsPerPart = 512;

    // Hold up to this many numbers at a time, or about 270 MB. This does not depend on the number of threads, and nor do the sums.
    internal const long BatchNumbers = 1 << 25;

    // Keep the rounding of the sums from adding a draw.
    private const int Digits = 6;

    /// <summary>Finds the number of draws for each set of people.</summary>
    /// <param name="sets">The people.</param>
    /// <param name="layout">The rows of the values of the fit.</param>
    /// <param name="curves">The curves of ability.</param>
    /// <param name="fewestPerItem">The fewest draws for each item.</param>
    /// <param name="fewestPerCurve">The fewest draws for each curve.</param>
    /// <param name="drawsPerValue">The fewest draws for each value of the fit that those of an item or a curve settle.</param>
    internal static Share[] Create(List<AnsweredSet> sets, ValueLayout layout, AbilityCurves curves, int fewestPerItem,
        int fewestPerCurve, int drawsPerValue)
    {
        // The curves come after the items.
        var people = new long[layout.ItemCount + curves.Count];
        foreach (var set in sets)
        {
            ForEach(set, place => people[place] += set.People);
        }

        var everyone = sets.Sum(set => (long)set.People);
        var shares = new Share[sets.Count];
        var values = new double[people.Length];
        for (var i = 0; i < shares.Length; i++)
        {
            // Split each value of the fit evenly over the people whose answers depend on it.
            var set = sets[i];
            var own = layout.IsShared ? 1.0 / everyone : 0;
            ForEach(set, place => own += CountValues(place) / people[place]);
            ForEach(set, place => values[place] += set.People * own);
            shares[i] = new Share(0, own);
        }

        for (var i = 0; i < shares.Length; i++)
        {
            var set = sets[i];
            var most = 0.0;
            ForEach(set, place =>
            {
                var fewest = Math.Max(place < layout.ItemCount ? fewestPerItem : fewestPerCurve, drawsPerValue * values[place]);
                most = Math.Max(most, fewest * set.People / people[place]);
            });
            shares[i] = shares[i] with { Draws = (int)Math.Ceiling(Math.Round(most, Digits)) };
        }

        return shares;

        void ForEach(AnsweredSet set, Action<int> act)
        {
            foreach (var item in set.Items)
            {
                act(item);
            }

            act(layout.ItemCount + set.Curve);
        }

        // The fit keeps one curve to set the scale of ability. It could have kept any other, so split the values of the free ones over
        // all the curves.
        double CountValues(int place) =>
            place >= layout.ItemCount ? 2.0 * curves.FreeCount / curves.Count : layout.IsShared ? 1 : 2;
    }

    /// <summary>Splits the draws for a set of people into parts.</summary>
    internal static IEnumerable<Part> Split(AnsweredSet set, int draws) =>
        Enumerable.Range(0, (draws + DrawsPerPart - 1) / DrawsPerPart).Select(place => new Part(set, draws, place));

    /// <summary>Finds which parts to work on together.</summary>
    /// <param name="parts">The parts, in order.</param>
    /// <param name="nodeCount">The number of abilities.</param>
    /// <param name="matrices">
    /// The number of matrices to keep for each part until the batch ends, with a row and a column for each value of the fit that its
    /// answers depend on.
    /// </param>
    /// <returns>The start and the end of each batch.</returns>
    internal static IEnumerable<Range> GetBatches(List<Part> parts, int nodeCount, int matrices)
    {
        for (var start = 0; start < parts.Count;)
        {
            var (end, numbers) = (start + 1, Count(parts[start]));
            while (end < parts.Count && (numbers += Count(parts[end])) <= BatchNumbers)
            {
                end++;
            }

            yield return start..end;
            start = end;
        }

        // A draw has its weights, its derivatives for the values of the fit, and those for three functions of each item.
        long Count(Part part)
        {
            var items = part.Set.Items.Length;
            var rows = 2L * items + 2;
            return part.Count * (nodeCount + rows + ItemCurveSearch.Functions * items) + matrices * rows * rows;
        }
    }

    /// <summary>The draws for a set of people.</summary>
    /// <param name="Draws">The number of draws.</param>
    /// <param name="ValuesPerPerson">The number of values of the fit that the answers of each person settle.</param>
    internal readonly record struct Share(int Draws, double ValuesPerPerson);

    /// <summary>Some of the draws for a set of people.</summary>
    /// <param name="Set">The people.</param>
    /// <param name="Draws">The number of draws in all the parts for these people.</param>
    /// <param name="Place">The place of this part among them.</param>
    internal readonly record struct Part(AnsweredSet Set, int Draws, int Place)
    {
        internal int Count => Math.Min(DrawsPerPart, Draws - Place * DrawsPerPart);
    }
}
