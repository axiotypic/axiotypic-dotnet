// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

// The rows of a table that a fit can use, in increasing order, with a target and perhaps a weight for each. No row numbers means
// every row, and no weights that every row counts once.
internal readonly record struct TableRows(int[]? Numbers, double[] Targets, double[]? Weights)
{
    // Leaves out the rows with weight 0. As in Regressor, rows that all count once give no weights, and so the same bits as a fit
    // without weights.
    internal TableRows SelectTraining()
    {
        var rows = Weights is not null && RowWeights.FindPositive(Weights) is { } positive ? Select(positive) : this;
        return rows.Weights.AsSpan().ContainsAnyExcept(1) ? rows : rows with { Weights = null };
    }

    // Takes positions among these rows and not row numbers of the table.
    internal TableRows Select(int[] positions) => new(SelectNumbers(positions), RowWeights.Select(Targets, positions),
        Weights is null ? null : RowWeights.Select(Weights, positions));

    internal int[] SelectNumbers(int[] positions)
    {
        var numbers = Numbers;
        return numbers is null ? positions : Array.ConvertAll(positions, position => numbers[position]);
    }
}
