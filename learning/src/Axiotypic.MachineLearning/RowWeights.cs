// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// The rules for row weights, which every caller shares.
internal static class RowWeights
{
    /// <summary>Checks that there is one finite weight of 0 or more for each row, and that one is above 0.</summary>
    internal static void Check(ReadOnlySpan<double> weights, int rows)
    {
        CheckLength(weights, rows);
        CheckValues(weights);
    }

    internal static void CheckValues(ReadOnlySpan<double> weights)
    {
        var largest = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            // The comparison is false for NaN.
            if (!(weights[i] >= 0 && double.IsFinite(weights[i])))
            {
                throw new ArgumentException($"The weight at row {i} must be finite and not negative.", nameof(weights));
            }

            largest = Math.Max(largest, weights[i]);
        }

        if (largest == 0)
        {
            throw new ArgumentException($"At least one weight must be above 0. Rows 0 through {weights.Length - 1} "
                + "all have weight 0.", nameof(weights));
        }
    }

    // Rows without weight have no score.
    internal static bool AllZero(double[]? weights) => weights is not null && !weights.AsSpan().ContainsAnyExcept(0);

    internal static void CheckLength(ReadOnlySpan<double> weights, int rows)
    {
        if (weights.Length != rows)
        {
            var detail = weights.Length < rows ? $" Row {weights.Length} has no weight." : $" Row {rows} does not exist.";
            throw new ArgumentException("Supply one weight for each row." + detail, nameof(weights));
        }
    }

    internal static NotSupportedException NotSupported(object regressor) =>
        new($"The regressor '{StepName(regressor)}' does not support row weights.");

    internal static NotSupportedException ClassifierNotSupported(object classifier) =>
        new($"The classifier '{StepName(classifier)}' does not support row weights.");

    internal static NotSupportedException SparseNotSupported(object plan) =>
        new($"The sparse step '{StepName(plan)}' does not support row weights.");

    // Candidate lists can widen the model type. Follow the steps without casting back to a specific model.
    private static string StepName(object plan)
    {
        while (plan is IWeightCheck pipeline)
        {
            plan = pipeline.Step;
        }

        return plan.GetType().Name;
    }

    /// <summary>Returns the positions of the rows with a weight above 0, or null if that is every row.</summary>
    internal static int[]? FindPositive(ReadOnlySpan<double> weights)
    {
        if (!weights.Contains(0))
        {
            return null;
        }

        var rows = new List<int>();
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0)
            {
                rows.Add(i);
            }
        }

        return [.. rows];
    }

    internal static double[] Select(ReadOnlySpan<double> values, int[] rows)
    {
        var selected = new double[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            selected[i] = values[rows[i]];
        }

        return selected;
    }

    /// <summary>
    /// Multiplies checked weights by one power of two, so that the largest is at least 1/2 and below 1. A mean does not
    /// depend on it, and a sum of the results cannot overflow.
    /// </summary>
    internal static double[] Scale(ReadOnlySpan<double> weights) => Scale(weights, out _);

    /// <inheritdoc cref="Scale(ReadOnlySpan{double})"/>
    /// <param name="weights">The weights.</param>
    /// <param name="exponent">Each weight is its result times two to this power.</param>
    internal static double[] Scale(ReadOnlySpan<double> weights, out int exponent)
    {
        exponent = 1 + Math.ILogB(TensorPrimitives.Max(weights));
        var scaled = new double[weights.Length];
        ScaleB(weights, -exponent, scaled);
        return scaled;
    }

    /// <summary>Multiplies values by a power of two that can be larger than any double.</summary>
    internal static void ScaleB(ReadOnlySpan<double> values, int exponent, Span<double> destination)
    {
        // TensorPrimitives multiplies by the power itself, which is infinite from 2^1024. Two steps up do not round.
        const int largest = 1023;
        PinnedPrimitives.ScaleB(values, Math.Min(exponent, largest), destination);
        if (exponent > largest)
        {
            PinnedPrimitives.ScaleB(destination, exponent - largest, destination);
        }
    }
}
