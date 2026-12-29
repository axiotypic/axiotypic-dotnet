// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

// The rows of a fit with early stopping: some to train on and others to score. Both are in source order.
internal readonly record struct StoppingRows(int[] Training, int[] HeldOut)
{
    // The data are checked. The training rows all have a weight above 0, and so does at least one held-out row.
    internal static StoppingRows Divide(ValidationSplit holdout, Tensor<double> features, double[]? weights, ulong seed)
    {
        var rows = checked((int)features.Lengths[0]);
        if (holdout.RowCount is { } expected && expected != rows)
        {
            throw new ArgumentException($"The split is for {expected} rows, but the data have {rows}. If the rows have weights, " +
                "a pipeline leaves out those of weight 0.", nameof(features));
        }

        // Labels belong to every row. Without them, a row of weight 0 must not take a place in the holdout.
        var divided = weights is null || holdout.RowCount is not null ? null : RowWeights.FindPositive(weights);
        if ((divided?.Length ?? rows) < 2)
        {
            throw new ArgumentException("Early stopping needs a row to train on and one to hold out.",
                divided is null ? nameof(features) : nameof(weights));
        }

        var source = divided ?? [.. Enumerable.Range(0, rows)];
        var assignments = holdout.Assign(source.Length, seed);
        var training = new List<int>();
        var heldOut = new List<int>();
        for (var i = 0; i < source.Length; i++)
        {
            var row = source[i];
            if (assignments[i] != FoldAssignment.NotHeldOut)
            {
                heldOut.Add(row);
            }
            else if (weights is null || weights[row] > 0)
            {
                training.Add(row);
            }
        }

        if (training.Count == 0)
        {
            throw new ArgumentException("Every training row has weight 0.", nameof(weights));
        }

        return weights is null || heldOut.Exists(row => weights[row] > 0)
            ? new StoppingRows([.. training], [.. heldOut])
            : throw new ArgumentException("Every held-out row has weight 0.", nameof(weights));
    }

    // The weights of the training rows. As in Regressor, rows that all count once give none, and so the same bits as a fit
    // without weights.
    internal double[] SelectTrainingWeights(double[]? weights)
    {
        var selected = weights is null ? [] : RowWeights.Select(weights, Training);
        return selected.AsSpan().ContainsAnyExcept(1) ? selected : [];
    }
}
