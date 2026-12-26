// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

internal static class SparseData
{
    internal static void ValidateTraining(SparseMatrix<double> features, ReadOnlySpan<double> targets)
    {
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        CheckFeatures(features);
        DenseData.CheckTargets(targets);
    }

    internal static void CheckFeatures(SparseMatrix<double> features, int featureCount)
    {
        if (features.ColumnCount != featureCount)
        {
            throw new ArgumentException($"Expected {featureCount} features per row.", nameof(features));
        }

        CheckFeatures(features);
    }

    internal static void CheckFeatures(SparseMatrix<double> features)
    {
        if (FindNonfinite(features) is var (row, column))
        {
            throw new ArgumentException($"Feature at row {row}, column {column} must be finite.", nameof(features));
        }
    }

    // Gets the position of the first value that is not finite, or null.
    internal static (int Row, int Column)? FindNonfinite(SparseMatrix<double> features)
    {
        if (TensorPrimitives.IsFiniteAll(features.Values))
        {
            return null;
        }

        for (var row = 0; row < features.RowCount; row++)
        {
            var values = features.RowValues(row);
            for (var k = 0; k < values.Length; k++)
            {
                if (!double.IsFinite(values[k]))
                {
                    return (row, features.RowColumns(row)[k]);
                }
            }
        }

        return null;
    }
}
