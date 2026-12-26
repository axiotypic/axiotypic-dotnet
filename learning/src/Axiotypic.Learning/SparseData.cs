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

    internal static void CheckFeatures(SparseMatrix<double> features)
    {
        if (TensorPrimitives.IsFiniteAll(features.Values))
        {
            return;
        }

        // Find the first fault only after the fast check, to report where it is.
        for (var row = 0; row < features.RowCount; row++)
        {
            var values = features.RowValues(row);
            for (var k = 0; k < values.Length; k++)
            {
                if (!double.IsFinite(values[k]))
                {
                    throw new ArgumentException(
                        $"Feature at row {row}, column {features.RowColumns(row)[k]} must be finite.", nameof(features));
                }
            }
        }
    }
}
