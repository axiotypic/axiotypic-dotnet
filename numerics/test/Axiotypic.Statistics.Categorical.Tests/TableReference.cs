// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>Finds tables by trying every way to share out the observations. It knows nothing of limits or equations.</summary>
internal static class TableReference
{
    internal static BigInteger Factorial(long n) => n < 2 ? 1 : n * Factorial(n - 1);

    /// <summary>Gets N!/∏ nᵢ!, the number of ways to put N labeled observations in the cells.</summary>
    internal static BigInteger Arrangements(ReadOnlySpan<long> counts)
    {
        long total = 0;
        BigInteger product = 1;
        foreach (var count in counts)
        {
            total += count;
            product *= Factorial(count);
        }

        return Factorial(total) / product;
    }

    /// <summary>Lists the tables of one total that keep some sums of the observed table, in lexicographic order.</summary>
    /// <param name="observed">The observed counts.</param>
    /// <param name="isPossible">Whether a cell can hold a count.</param>
    /// <param name="sums">The sums to keep. Each takes a table.</param>
    internal static List<long[]> Tables(long[] observed, Func<int, bool> isPossible, params Func<long[], long>[] sums)
    {
        var found = new List<long[]>();
        var fixedSums = Array.ConvertAll(sums, sum => sum(observed));
        var table = new long[observed.Length];
        Fill(0, observed.Sum());
        return found;

        void Fill(int cell, long left)
        {
            if (cell == table.Length)
            {
                if (left == 0 && sums.Index().All(pair => pair.Item(table) == fixedSums[pair.Index]))
                    found.Add([.. table]);
                return;
            }

            for (var count = 0; count <= (isPossible(cell) ? left : 0); count++)
            {
                table[cell] = count;
                Fill(cell + 1, left - count);
            }

            table[cell] = 0;
        }
    }

    /// <summary>Gets one sum for each total of each margin, such as "AC BC".</summary>
    internal static Func<long[], long>[] Margins(CountTable shape, string model)
    {
        var sums = new List<Func<long[], long>>();
        foreach (var term in model.Split(' '))
        {
            var axes = term.Select(letter => letter - 'A').ToArray();
            var groups = Enumerable.Range(0, shape.Counts.Length)
                .GroupBy(cell => string.Join(',', axes.Select(axis => shape.GetCoordinates(cell)[axis])));
            foreach (var cells in groups.Select(group => group.ToArray()))
                sums.Add(table => cells.Sum(cell => table[cell]));
        }

        return [.. sums];
    }

    internal static TableAxis[] Axes(params int[] levels) =>
        [.. levels.Select((count, i) => TableAxis.Create<int>(((char)('A' + i)).ToString(), [.. Enumerable.Range(0, count)]))];

    internal static LogLinearSpec Model(CountTable table, string model, SamplingPlan? plan = null) =>
        LogLinearSpec.Create(table, GeneratorSet.Maximal([.. model.Split(' ')
            .Select(term => Generator.Of([.. term.Select(letter => table.Axes[letter - 'A'])]))]), plan ?? SamplingPlan.Poisson);
}
