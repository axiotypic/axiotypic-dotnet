// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

internal static class SparseData
{
    internal static void ValidateTraining(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        bool acceptsMissingFeatures = false)
    {
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        CheckFeatures(features, acceptsMissingFeatures);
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

    internal static void CheckFeatures(SparseMatrix<double> features, bool acceptsMissingFeatures = false)
    {
        if (FindInvalidFeature(features, acceptsMissingFeatures) is var (row, column))
        {
            throw new ArgumentException($"Feature at row {row}, column {column} must be finite.", nameof(features));
        }
    }

    // Gets the position of the first invalid value, or null.
    internal static (int Row, int Column)? FindInvalidFeature(SparseMatrix<double> features,
        bool acceptsMissingFeatures = false)
    {
        if (DenseData.AreValidFeatures(features.Values, acceptsMissingFeatures))
        {
            return null;
        }

        for (var row = 0; row < features.RowCount; row++)
        {
            var values = features.RowValues(row);
            for (var k = 0; k < values.Length; k++)
            {
                if (!DenseData.IsValidFeature(values[k], acceptsMissingFeatures))
                {
                    return (row, features.RowColumns(row)[k]);
                }
            }
        }

        return null;
    }
}
