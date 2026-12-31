// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Bounds the storage of a support search before it stores any equation.</summary>
internal static class SupportWorkspace
{
    internal static long Estimate(MarginProblem problem, uint[] sets, int maxConstraints) =>
        Estimate(problem.Support.Length, problem.PossibleCells,
            sets.Zip(problem.Margins).DistinctBy(pair => pair.First).Select(pair => (long)pair.Second.Counts.Length),
            maxConstraints);

    /// <summary>Estimates the bytes of the equations, the search and the proof.</summary>
    /// <remarks>
    /// This is storage that the search holds at once, not the total that it allocates. It adds the buffers of successive
    /// phases, so it is usually too large. It leaves out the digits of a BigInteger that do not fit in its structure. A
    /// result beyond Int64 becomes the largest Int64.
    /// </remarks>
    /// <param name="size">The number of cells in the full table.</param>
    /// <param name="cells">The number of possible cells.</param>
    /// <param name="margins">The number of totals in each margin, with one entry for each set of axes.</param>
    /// <param name="maxConstraints">The limit on the independent equations.</param>
    internal static long Estimate(long size, long cells, IEnumerable<long> margins, int maxConstraints)
    {
        // Each margin has at most one equation for each possible cell. Contradictory totals can add one more.
        Int128 m = cells, terms = 1, equations = 1;
        foreach (var totals in margins)
        {
            terms++;
            equations += Math.Min(cells, totals);
        }

        // A coefficient takes 16 bytes. The builder, the problem and the lists by equation hold it, the last with spare room.
        var coefficients = 64 * m * terms;
        // Targets, origins, the list of its cells, four sets of weights and one line of a proof, with their object headers.
        var totalsAndWeights = 384 * equations;
        // Counts, positions, sums of weights, the copies of the witness and the headers of two arrays.
        var tables = 256 * m;
        // The findings, the forced zeros and two copies of the witness have room for the impossible cells too.
        var results = 40 * (Int128)size;
        // The tableau in Int64 and then in BigInteger, with a row for the objective.
        var rows = Int128.Min(Int128.Min(m, equations), maxConstraints);
        var tableau = 24 * (rows + 1) * (m + rows + 1);
        return (long)Int128.Min(coefficients + totalsAndWeights + tables + results + tableau, long.MaxValue);
    }
}
