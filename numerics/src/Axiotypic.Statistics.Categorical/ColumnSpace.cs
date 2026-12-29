// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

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

    /// <summary>Whether orthonormal columns contain some columns of a design, after multiplying each row by a root weight.</summary>
    /// <param name="basis">The orthonormal columns.</param>
    /// <param name="roots">The root weight of each row, or nothing if every weight is one.</param>
    /// <param name="design">The design.</param>
    /// <param name="columns">The positions of its columns to check.</param>
    internal static bool Contains(NumericMatrix<double> basis, ReadOnlySpan<double> roots, DesignMatrix design, int[] columns)
    {
        var vector = new double[design.RowCount];
        foreach (var column in columns)
        {
            for (var row = 0; row < vector.Length; row++)
                vector[row] = design[row, column] * (roots.IsEmpty ? 1 : roots[row]);
            var size = TensorPrimitives.Norm<double>(vector);
            if (!(PartOutside(basis, vector) <= LargestPartOutside * size))
                return false;
        }

        return true;
    }

    /// <summary>Gets the weights of each row of a contrast on the independent columns alone, one row after the other.</summary>
    /// <param name="columns">The independent columns.</param>
    /// <param name="contrast">The contrast.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave it.</param>
    /// <param name="property">The public member that has <paramref name="columns"/>.</param>
    /// <param name="source">What determines the coefficients.</param>
    internal static double[] Project(DesignRank columns, Contrast contrast, string parameter, string property, string source)
    {
        if (contrast.Schema != columns.Schema)
            throw new ArgumentException($"Use the schema of {property}.", parameter);

        // An estimable function has the same value for every solution. Take the one in which the repeated columns are zero.
        var rank = columns.Rank;
        var weights = new double[checked(contrast.RowCount * rank)];
        for (var i = 0; i < contrast.RowCount; i++)
        {
            if (!columns.IsEstimable(contrast, i))
                throw new ArgumentException($"The {source} cannot determine row {i} of the contrast.", parameter);

            for (var j = 0; j < rank; j++)
                weights[(i * rank) + j] = contrast.RowSpan(i)[columns.IndependentColumns[j].Index];
        }

        return weights;
    }
}
