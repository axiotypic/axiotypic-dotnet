// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>Reads the entries of a matrix for an assertion.</summary>
internal static class MatrixEntries
{
    /// <summary>Lists the entries row by row. Two matrices are equal only if they share storage, so compare these.</summary>
    public static double[] ToRowMajor(this NumericMatrix<double> matrix)
    {
        var entries = new double[checked(matrix.RowCount * matrix.ColumnCount)];
        matrix.AsReadOnlyTensorSpan().FlattenTo(entries);
        return entries;
    }
}
