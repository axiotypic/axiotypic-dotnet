// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

internal static class BinaryTargets
{
    // Returns 1 for each positive row and 0 for each negative one. Training needs rows with both labels.
    internal static double[] EncodeTraining(LabelRule rule, ReadOnlySpan<double> targets, int[]? rows = null)
    {
        // Validate every label at its original row before leaving out rows with zero weight.
        var encoded = rule.EncodeTargets(targets);
        if (rows is not null)
        {
            encoded = RowWeights.Select(encoded, rows);
        }

        return rule.FindOnlyLabel(encoded.Length, CountPositive(encoded)) is { } label
            ? throw new ArgumentException($"Every training row has the label {label}, but a classifier needs rows with both "
                + "labels.", nameof(targets))
            : encoded;
    }

    internal static void CheckRule(LabelRule expected, LabelRule actual)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException("The fitted model must use the same label rule as its plan.");
        }
    }

    internal static int CountPositive(ReadOnlySpan<double> encoded) => encoded.Count(1.0);
}
