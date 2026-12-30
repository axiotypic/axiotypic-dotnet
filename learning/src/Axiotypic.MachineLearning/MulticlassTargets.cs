// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

internal static class MulticlassTargets
{
    // Returns the position of the class of each training row that counts. Every declared class needs one.
    internal static int[] EncodeTraining(ClassLabels classes, ReadOnlySpan<string> targets, int[]? rows = null)
    {
        // Validate every label at its original row before leaving out rows with zero weight.
        var encoded = classes.EncodeTargets(targets);
        if (rows is not null)
        {
            encoded = Select<int>(encoded, rows);
        }

        CheckEveryClass(classes, encoded, null, nameof(targets), hasWeights: rows is not null);
        return encoded;
    }

    // Leaves out rows with a weight of zero, if there are weights.
    internal static void CheckEveryClass(ClassLabels classes, ReadOnlySpan<int> encoded, double[]? weights,
        string parameter, bool hasWeights)
    {
        var occurs = new bool[classes.Count];
        for (var row = 0; row < encoded.Length; row++)
        {
            occurs[encoded[row]] |= weights is null || weights[row] > 0;
        }

        int[] missing = [.. Enumerable.Range(0, occurs.Length).Where(position => !occurs[position])];
        if (missing.Length > 0)
        {
            throw new ArgumentException($"The training rows{(hasWeights ? " with a weight above 0" : "")} have no "
                + $"example of {classes.Describe(missing)}. A classifier needs one of every declared class.", parameter);
        }
    }

    internal static T[] Select<T>(ReadOnlySpan<T> values, int[] rows)
    {
        var selected = new T[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            selected[i] = values[rows[i]];
        }

        return selected;
    }
}
