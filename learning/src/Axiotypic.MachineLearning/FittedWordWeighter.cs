// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Applies the training weights to the word counts of other documents.</summary>
/// <remarks>It does not change, so several threads can use it at once.</remarks>
public sealed class FittedWordWeighter
{
    private readonly double[] _weights;

    internal FittedWordWeighter(double[] weights) => _weights = weights;

    /// <summary>Number of words, which is the number of columns.</summary>
    public int FeatureCount => _weights.Length;

    /// <summary>The weight of each word in column order. It is 1 for a word in every training document, and larger for
    /// any other.</summary>
    public ReadOnlySpan<double> Weights => _weights;

    /// <summary>Weights the counts of each document and scales its row to length 1.</summary>
    /// <remarks><see cref="WordWeighter"/> gives the formula. The length is the square root of the sum of squares. A row
    /// of zeros stays as it is. The result stores the same entries as the input.</remarks>
    /// <param name="counts">One row per document, with the training columns in their original order. Unstored entries
    /// are zero.</param>
    /// <returns>A new matrix with the weighted rows.</returns>
    /// <exception cref="ArgumentException">The counts have another number of columns than the training data, or a value
    /// is not a whole number of zero or more.</exception>
    public SparseMatrix<double> Transform(SparseMatrix<double> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (counts.ColumnCount != FeatureCount)
        {
            throw new ArgumentException($"Expected {FeatureCount} columns.", nameof(counts));
        }

        CheckCounts(counts);
        return TransformValidated(counts);
    }

    internal double[] State => _weights;

    internal SparseMatrix<double> TransformValidated(SparseMatrix<double> counts)
    {
        var source = counts.Values;
        var columns = counts.ColumnIndices;
        var offsets = counts.RowOffsets;
        var values = new double[source.Length];
        for (var row = 0; row < counts.RowCount; row++)
        {
            var squares = 0.0;
            for (var k = offsets[row]; k < offsets[row + 1]; k++)
            {
                if (source[k] > 0)
                {
                    values[k] = (1 + Math.Log(source[k])) * _weights[columns[k]];
                    squares += values[k] * values[k];
                }
            }

            if (squares > 0)
            {
                var length = Math.Sqrt(squares);
                foreach (ref var value in values.AsSpan(offsets[row]..offsets[row + 1]))
                {
                    value /= length;
                }
            }
        }

        return SparseMatrix.FromCompressedRows<double>(counts.RowCount, FeatureCount, offsets, columns, values);
    }

    // The formula suits counts only. 1 + ln k is negative for a k below about 0.37, and k = 0.5 has no meaning here.
    internal static void CheckCounts(SparseMatrix<double> counts)
    {
        for (var row = 0; row < counts.RowCount; row++)
        {
            var values = counts.RowValues(row);
            for (var k = 0; k < values.Length; k++)
            {
                if (!(values[k] >= 0 && double.IsInteger(values[k])))
                {
                    throw new ArgumentException($"The count at row {row}, column {counts.RowColumns(row)[k]} must be a " +
                        "whole number of zero or more.", nameof(counts));
                }
            }
        }
    }
}
