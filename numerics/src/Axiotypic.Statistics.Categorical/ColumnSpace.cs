// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The vectors that the columns of a design can form.</summary>
internal static class ColumnSpace
{
    /// <summary>The longest part of a unit vector that can lie outside a design that contains it.</summary>
    /// <remarks>In tables of up to 540 cells, it was below 1e-13 for nested models and above 0.3 for others.</remarks>
    internal const double LargestPartOutside = 1e-10;

    /// <summary>Gets orthonormal columns that span the design, or the design times the root of each weight.</summary>
    internal static NumericMatrix<double> Orthonormal(DesignMatrix design, ReadOnlySpan<double> weights = default)
    {
        var (rows, columns) = (design.RowCount, design.ColumnCount);
        var values = new double[checked(rows * columns)];
        for (var row = 0; row < rows; row++)
        {
            var target = values.AsSpan(row * columns, columns);
            if (weights.IsEmpty)
                design.RowSpan(row).CopyTo(target);
            else
                TensorPrimitives.Multiply(design.RowSpan(row), Math.Sqrt(weights[row]), target);
        }

        return QrFactorization.Create(new ReadOnlyTensorSpan<double>(values, [rows, columns])).GetQ();
    }

    /// <summary>Gets the length of the part of a vector that orthonormal columns do not contain. Overwrites the vector.</summary>
    internal static double PartOutside(NumericMatrix<double> basis, double[] vector)
    {
        var inside = new double[basis.ColumnCount];
        for (var row = 0; row < vector.Length; row++)
            TensorPrimitives.MultiplyAdd(basis.RowSpan(row), vector[row], inside, inside);
        for (var row = 0; row < vector.Length; row++)
            vector[row] -= TensorPrimitives.Dot(basis.RowSpan(row), inside);

        return TensorPrimitives.Norm<double>(vector);
    }
}
