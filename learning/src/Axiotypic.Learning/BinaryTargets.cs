// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

internal static class BinaryTargets
{
    // Returns 1 for each positive row and 0 for each negative one. Training needs rows with both labels.
    internal static double[] EncodeTraining(LabelRule rule, ReadOnlySpan<double> targets)
    {
        var encoded = rule.EncodeTargets(targets);
        return rule.FindOnlyLabel(encoded.Length, CountPositive(encoded)) is { } label
            ? throw new ArgumentException($"Every training row has the label {label}, but a classifier needs rows with both "
                + "labels.", nameof(targets))
            : encoded;
    }

    internal static int CountPositive(ReadOnlySpan<double> encoded) => encoded.Count(1.0);
}
