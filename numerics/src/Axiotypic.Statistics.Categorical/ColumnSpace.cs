// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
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

    // A shifted product can be almost entirely intercept and main effects. Keep the extra precision until the
    // independent part is a unit vector, or even two copies of the same model can appear to have different spans.
    internal static NumericMatrix<double> Orthonormal(TableFit fit, ReadOnlySpan<double> weights = default)
    {
        var design = fit.Columns;
        if (!fit.Basis.HasScores)
            return Orthonormal(design, weights);

        var (rows, columns) = (design.RowCount, design.ColumnCount);
        var basis = new DoubleDoubleColumns(rows, columns);
        var result = new NumericMatrix<double>(rows, columns);
        var coordinates = new DoubleDouble[columns];
        var roots = new DoubleDouble[weights.Length];
        for (var row = 0; row < roots.Length; row++)
            roots[row] = DoubleDouble.Sqrt(weights[row]);
        for (var j = 0; j < columns; j++)
        {
            var largest = 0.0;
            for (var row = 0; row < rows; row++)
                largest = Math.Max(largest, Math.Abs(design[row, j]));
            var exponent = Math.ILogB(largest);
            for (var row = 0; row < rows; row++)
            {
                var value = Math.ScaleB(design[row, j], -exponent);
                basis[row, j] = weights.IsEmpty ? value : roots[row] * value;
            }

            if (!basis.TryNormalize(j, coordinates, out _))
                throw new InvalidOperationException("Cannot resolve the independent columns. Rescale the scores.");
            for (var row = 0; row < rows; row++)
                result[row, j] = basis[row, j].High;
        }

        return result;
    }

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
                PinnedPrimitives.Multiply(design.RowSpan(row), Math.Sqrt(weights[row]), target);
        }

        return QrFactorization.Create(new ReadOnlyTensorSpan<double>(values, [rows, columns])).GetQ();
    }

    /// <summary>Gets the length of the part of a vector that orthonormal columns do not contain. Overwrites the vector.</summary>
    internal static double PartOutside(NumericMatrix<double> basis, double[] vector)
    {
        var inside = new double[basis.ColumnCount];
        for (var row = 0; row < vector.Length; row++)
            PinnedPrimitives.MultiplyAdd(basis.RowSpan(row), vector[row], inside, inside);
        for (var row = 0; row < vector.Length; row++)
            vector[row] -= PinnedPrimitives.Dot(basis.RowSpan(row), inside);

        return PinnedPrimitives.Norm<double>(vector);
    }

    /// <summary>Whether orthonormal columns contain every column of a design.</summary>
    internal static bool Contains(NumericMatrix<double> basis, DesignMatrix design)
    {
        var vector = new double[design.RowCount];
        for (var column = 0; column < design.ColumnCount; column++)
        {
            for (var row = 0; row < vector.Length; row++)
                vector[row] = design[row, column];
            var size = PinnedPrimitives.Norm<double>(vector);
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

            var row = columns.FittedRow(contrast, i);
            for (var j = 0; j < rank; j++)
                weights[(i * rank) + j] = row[columns.IndependentColumns[j].Index];
        }

        return weights;
    }
}
