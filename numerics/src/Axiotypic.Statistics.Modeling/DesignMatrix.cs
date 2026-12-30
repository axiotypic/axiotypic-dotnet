// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Modeling;

/// <summary>An immutable matrix of encoded predictors, with observations in rows and coefficients in columns.</summary>
/// <remarks>
/// In a linear model, multiply each entry in a row by its column's coefficient and sum the products.
/// Adding any offset gives that observation's linear predictor. A categorical input can contribute
/// several entries to the row. <see cref="Schema"/> explains how the input values became columns.
/// </remarks>
public sealed class DesignMatrix
{
    private readonly double[] _values;

    internal DesignMatrix(DesignSchema schema, int rows, double[] values, List<MissingObservation> missing)
    {
        Schema = schema;
        RowCount = rows;
        _values = values;
        Missing = missing.ToImmutableArray();
    }

    /// <summary>Gets the training schema shared by matrices produced from it.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the number of observations.</summary>
    public int RowCount { get; }
    /// <summary>Gets the number of coefficients.</summary>
    public int ColumnCount => Schema.ColumnCount;
    /// <summary>Gets the missing source coordinates in the untransformed input.</summary>
    /// <remarks>
    /// One missing predictor can affect several encoded columns, including any products that use it.
    /// The list identifies the original input and zero-based row so you can locate the source value.
    /// </remarks>
    public IReadOnlyList<MissingObservation> Missing { get; }
    /// <summary>Gets an encoded observation at a coefficient position.</summary>
    public double this[int row, int column] => RowSpan(row)[column];

    /// <summary>Returns a read-only view of one encoded row in coefficient order.</summary>
    public ReadOnlySpan<double> RowSpan(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return _values.AsSpan(row * ColumnCount, ColumnCount);
    }

    internal DesignMatrix SelectRows(ReadOnlySpan<int> indices)
    {
        var matrix = new double[checked(indices.Length * ColumnCount)];
        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] < 0 || indices[i] >= RowCount)
            {
                throw new ArgumentOutOfRangeException(nameof(indices));
            }

            RowSpan(indices[i]).CopyTo(matrix.AsSpan(i * ColumnCount, ColumnCount));
        }

        return new DesignMatrix(Schema, indices.Length, matrix, []);
    }

    /// <summary>Returns a read-only view with shape [row count, column count] without copying the values.</summary>
    public ReadOnlyTensorSpan<double> AsTensorSpan() => new(_values, [RowCount, ColumnCount]);
}
