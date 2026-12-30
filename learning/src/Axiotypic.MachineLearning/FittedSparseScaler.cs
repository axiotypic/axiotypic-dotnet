// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Applies the training scales to another sparse matrix.</summary>
public sealed class FittedSparseScaler
{
    private readonly double[] _scales;

    internal FittedSparseScaler(double[] scales) => _scales = scales;

    /// <summary>Number of training features.</summary>
    public int FeatureCount => _scales.Length;

    /// <summary>Population standard deviations of the training columns, with scale one for constant columns.</summary>
    public ReadOnlySpan<double> Scales => _scales;

    // A saved file reads this array without copying it. Do not change it.
    internal double[] State => _scales;

    /// <summary>Divides each value by the scale of its column and returns the result as a new matrix.</summary>
    /// <remarks>The result stores the same entries as the input, so every other value stays zero.</remarks>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public SparseMatrix<double> Transform(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        return TransformValidated(features);
    }

    internal SparseMatrix<double> TransformValidated(SparseMatrix<double> features)
    {
        // Multiplying by a rounded reciprocal would be faster, but near the largest double it can overflow where the
        // quotient does not, or hide that the quotient does.
        var source = features.Values;
        var columns = features.ColumnIndices;
        var values = new double[source.Length];
        for (var k = 0; k < values.Length; k++)
        {
            values[k] = source[k] / _scales[columns[k]];
        }

        var scaled = SparseMatrix.FromCompressedRows<double>(features.RowCount, FeatureCount, features.RowOffsets,
            columns, values);
        if (SparseData.FindInvalidFeature(scaled) is var (row, column))
        {
            throw new OverflowException($"Scaled value at row {row}, column {column} is outside the finite double range.");
        }

        return scaled;
    }
}
