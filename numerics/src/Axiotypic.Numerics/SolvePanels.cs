// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

// Work on a bounded number of columns at a time. Each panel is row-major,
// so one factor entry contributes to adjacent right-hand sides.
internal static class SolvePanels
{
    internal const int MaxWidth = 32;

    internal static int Validate(ReadOnlyTensorSpan<double> rightHandSide, TensorSpan<double> destination,
        int rows, int solutionRows)
    {
        var (height, count) = TensorViews.Dimensions(rightHandSide);
        if (height != rows)
        {
            throw new NumericsArgumentException("Expected one row per equation.", nameof(rightHandSide));
        }

        MatrixOutput.Validate(destination, solutionRows, count);
        if (!MatrixOutput.Identical(rightHandSide, destination))
        {
            MatrixOutput.Disjoint(rightHandSide, destination);
        }

        if (count == 0)
        {
            return 0;
        }

        // Check the entire input before overwriting any panel in an in-place solve.
        if ((long)rows * count <= int.MaxValue && rightHandSide.TryGetSpan([0, 0], rows * count, out var all))
        {
            EnsureFinite(all);
            return count;
        }

        for (var i = 0; i < rows; i++)
        {
            if (rightHandSide.TryGetSpan([i, 0], count, out var row))
            {
                EnsureFinite(row);
                continue;
            }

            for (var j = 0; j < count; j++)
            {
                if (!double.IsFinite(rightHandSide[i, j]))
                {
                    throw new NumericsArgumentException("All entries must be finite.", nameof(rightHandSide));
                }
            }
        }

        return count;
    }

    private static void EnsureFinite(ReadOnlySpan<double> rightHandSide)
    {
        if (!TensorPrimitives.IsFiniteAll(rightHandSide))
        {
            throw new NumericsArgumentException("All entries must be finite.", nameof(rightHandSide));
        }
    }

    internal static void Read(ReadOnlyTensorSpan<double> rightHandSide, Span<double> panel,
        int first, int width, ReadOnlySpan<int> permutation)
    {
        if (permutation.IsEmpty && width == rightHandSide.Lengths[1]
            && rightHandSide.TryGetSpan([0, 0], panel.Length, out var all))
        {
            all.CopyTo(panel);
            return;
        }

        var rows = panel.Length / width;
        for (var i = 0; i < rows; i++)
        {
            var source = permutation.IsEmpty ? i : permutation[i];
            var row = panel.Slice(i * width, width);
            if (rightHandSide.TryGetSpan([source, first], width, out var input))
            {
                input.CopyTo(row);
            }
            else
            {
                for (var j = 0; j < width; j++)
                {
                    row[j] = rightHandSide[source, first + j];
                }
            }
        }
    }

    internal static void Write(ReadOnlySpan<double> panel, TensorSpan<double> destination,
        int first, int width, ReadOnlySpan<int> permutation = default)
    {
        if (permutation.IsEmpty && width == destination.Lengths[1]
            && destination.TryGetSpan([0, 0], panel.Length, out Span<double> all))
        {
            panel.CopyTo(all);
            return;
        }

        var rows = panel.Length / width;
        for (var i = 0; i < rows; i++)
        {
            var target = permutation.IsEmpty ? i : permutation[i];
            var row = panel.Slice(i * width, width);
            if (destination.TryGetSpan([target, first], width, out Span<double> output))
            {
                row.CopyTo(output);
            }
            else
            {
                for (var j = 0; j < width; j++)
                {
                    destination[target, first + j] = row[j];
                }
            }
        }
    }
}
