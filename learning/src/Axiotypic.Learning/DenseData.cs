// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

internal static class DenseData
{
    // Contiguous rows, including those with padding between rows, need no scratch.
    // For strided rows the caller reuses one buffer local to the batch.
    internal static ReadOnlySpan<double> ReadRow(in ReadOnlyTensorSpan<double> features, int row, ref double[]? buffer)
    {
        if (TryGetContiguousRow(features, row, out var values))
        {
            return values;
        }

        buffer ??= new double[checked((int)features.Lengths[1])];
        CopyStridedRow(features, row, buffer);
        return buffer;
    }

    internal static void CopyRow(in ReadOnlyTensorSpan<double> features, int row, Span<double> destination)
    {
        if (TryGetContiguousRow(features, row, out var values))
        {
            values.CopyTo(destination);
            return;
        }

        CopyStridedRow(features, row, destination);
    }

    private static bool TryGetContiguousRow(in ReadOnlyTensorSpan<double> features, int row,
        out ReadOnlySpan<double> values)
    {
        var width = checked((int)features.Lengths[1]);
        values = default;
        return (width == 1 || features.Strides[1] == 1) && features.TryGetSpan([row, 0], width, out values);
    }

    private static void CopyStridedRow(in ReadOnlyTensorSpan<double> features, int row, Span<double> destination)
    {
        for (var j = 0; j < destination.Length; j++)
        {
            destination[j] = features[row, j];
        }
    }

    internal static (int Rows, int Columns) Shape(in ReadOnlyTensorSpan<double> features)
    {
        if (features.Rank != 2 || features.Lengths[1] == 0)
        {
            throw new ArgumentException("Expected a matrix with at least one feature.", nameof(features));
        }

        return (checked((int)features.Lengths[0]), checked((int)features.Lengths[1]));
    }

    internal static (int Rows, int Columns) ValidateTraining(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets)
    {
        var shape = Shape(features);
        if (shape.Rows == 0)
        {
            throw new ArgumentException("Training requires at least one observation.", nameof(features));
        }

        if (targets.Length != shape.Rows)
        {
            throw new ArgumentException("Supply one target per observation.", nameof(targets));
        }

        CheckFeatures(features);
        for (var i = 0; i < targets.Length; i++)
        {
            if (!double.IsFinite(targets[i]))
            {
                throw new ArgumentException($"Target at row {i} must be finite.", nameof(targets));
            }
        }

        return shape;
    }

    // Check logical elements only. Padding can contain arbitrary values or serve as the output.
    internal static void CheckFeatures(in ReadOnlyTensorSpan<double> features, Span<double> destination = default)
    {
        var columns = (int)features.Lengths[1];
        for (var row = 0; row < features.Lengths[0]; row++)
        {
            if (TryGetContiguousRow(features, row, out var values))
            {
                CheckOverlap(values, destination);
                if (TensorPrimitives.IsFiniteAll(values))
                {
                    continue;
                }
            }

            for (var column = 0; column < columns; column++)
            {
                ref readonly var value = ref features[row, column];
                CheckOverlap(new ReadOnlySpan<double>(in value), destination);
                if (!double.IsFinite(value))
                {
                    throw new ArgumentException($"Feature at row {row}, column {column} must be finite.", nameof(features));
                }
            }
        }
    }

    private static void CheckOverlap(ReadOnlySpan<double> input, Span<double> destination)
    {
        if (input.Overlaps(destination))
        {
            throw new ArgumentException("The destination overlaps the input features.", nameof(destination));
        }
    }
}
