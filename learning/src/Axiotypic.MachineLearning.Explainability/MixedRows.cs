// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Copies reference rows into a batch so selected columns can take their values from one query.</summary>
internal static class MixedRows
{
    internal static void Copy(in ReadOnlyTensorSpan<double> reference, int first, int length, int width,
        Span<double> destination)
    {
        // CheckSize keeps the number of values in a batch within the length of an array.
        if (reference.TryGetSpan([first, 0], length * width, out var values))
        {
            values.CopyTo(destination);
            return;
        }

        for (var row = 0; row < length; row++)
        {
            for (var column = 0; column < width; column++)
            {
                destination[row * width + column] = reference[first + row, column];
            }
        }
    }

    internal static void SetColumn(Span<double> batch, int width, int column, double value)
    {
        for (var start = 0; start < batch.Length; start += width)
        {
            batch[start + column] = value;
        }
    }
}
