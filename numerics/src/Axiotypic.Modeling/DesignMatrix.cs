// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;

namespace Axiotypic.Modeling;

/// <summary>A missing source value, identified before applying the training transformations.</summary>
public readonly record struct MissingObservation(string Input, int Row);

/// <summary>Owned, immutable design values in observation by coefficient order.</summary>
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
    public IReadOnlyList<MissingObservation> Missing { get; }
    /// <summary>Gets an encoded observation at a coefficient position.</summary>
    public double this[int row, int column] => RowSpan(row)[column];

    /// <summary>Borrows the encoded values of a single observation.</summary>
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

    /// <summary>Borrows a rank-two view over the encoded rows.</summary>
    public ReadOnlyTensorSpan<double> AsTensorSpan() => new(_values, [RowCount, ColumnCount]);
}
