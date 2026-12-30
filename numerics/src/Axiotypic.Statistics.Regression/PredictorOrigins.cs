// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Measures predictors from their own origins in a model that has a constant.</summary>
/// <remarks>
/// A column of ones or one column for each group gives a model a constant. Such a model has the same fitted values if an origin is
/// subtracted from another column, and only its coefficients change. Without this, columns such as Unix times nearly repeat the
/// constant, and rounding can move the fitted values by many digits.
/// </remarks>
internal static class PredictorOrigins
{
    /// <summary>Subtracts the origins from both models, or returns null if there are none or the smaller model has no constant.</summary>
    internal static (RegressionSpec Small, RegressionSpec Large)? Subtract(RegressionSpec small, RegressionSpec large)
    {
        // The larger model has every column of the smaller one.
        return MoveWithoutIntercept(large.Design) is { } moved && HasConstant(small.Design)
            ? (WithDesign(small, MoveWithoutIntercept(small.Design) ?? small.Design), WithDesign(large, moved))
            : null;
    }

    // The ordinary regression solver already shifts columns when there is an explicit intercept.
    private static DesignMatrix? MoveWithoutIntercept(DesignMatrix design) =>
        design.Schema.Terms[0].Kind == TermKind.Intercept ? null : Move(design, []);

    // Measures values within a factor of two of each other from the one nearest zero, so that each
    // difference is exact by Sterbenz's lemma. The regression solver chooses the same origin.
    internal static bool Shift(Span<double> values)
    {
        var smallest = values[0];
        var largest = values[0];
        foreach (var value in values)
        {
            smallest = Math.Min(smallest, value);
            largest = Math.Max(largest, value);
        }

        var magnitude = Math.Max(Math.Abs(smallest), Math.Abs(largest));
        if (!double.IsFinite(magnitude) || !(largest - smallest <= magnitude / 2))
        {
            return false;
        }

        var origin = values[0];
        foreach (var value in values)
        {
            origin = double.MinMagnitude(origin, value);
        }

        PinnedPrimitives.Subtract(values, origin, values);
        return true;
    }

    private static RegressionSpec WithDesign(RegressionSpec spec, DesignMatrix design) =>
        new(design, spec.Response, spec.Link, spec.Offset);

    // Returns null if no column moves. A constant column has to stay, because its values would all be 0.
    internal static DesignMatrix? Move(DesignMatrix design, Span<double> origins)
    {
        var (n, p) = (design.RowCount, design.ColumnCount);
        double[]? values = null;
        var column = new double[n];
        for (var j = 0; j < p; j++)
        {
            CopyColumn(design, j, column);
            if (IsConstant(column) || !Shift(column))
            {
                continue;
            }

            if (values is null)
            {
                values = new double[checked(n * p)];
                design.AsTensorSpan().FlattenTo(values);
            }

            if (!origins.IsEmpty)
            {
                origins[j] = design[0, j] - column[0];
            }

            for (var i = 0; i < n; i++)
            {
                values[i * p + j] = column[i];
            }
        }

        return values is null ? null : new DesignMatrix(design.Schema, n, values, []);
    }

    // Looks for whole-number weights that make the columns add up to exactly 1. Only columns that stay in place can count. The
    // check of each row is exact, so other weights are only missed, and then the columns stay as they are.
    private static bool HasConstant(DesignMatrix design)
    {
        var n = design.RowCount;
        var column = new double[n];
        var fixedColumns = new List<int>();
        for (var j = 0; j < design.ColumnCount; j++)
        {
            CopyColumn(design, j, column);
            if (IsConstant(column))
            {
                return true;
            }

            if (!Shift(column))
            {
                fixedColumns.Add(j);
            }
        }

        var q = fixedColumns.Count;
        if (q == 0)
        {
            return false;
        }

        var part = new double[checked(n * q)];
        for (var i = 0; i < n; i++)
        {
            var row = design.RowSpan(i);
            for (var j = 0; j < q; j++)
            {
                part[i * q + j] = row[fixedColumns[j]];
            }
        }

        Array.Fill(column, 1);
        var weights = LeastSquares.Create(new ReadOnlyTensorSpan<double>(part, [n, q])).Solve<double>(column).Coefficients.ToArray();
        PinnedPrimitives.Round(weights, weights);
        for (var i = 0; i < n; i++)
        {
            if (LeastSquares.Difference(1, part.AsSpan(i * q, q), weights) != 0)
            {
                return false;
            }
        }

        return true;
    }

    // A fit with a column of zeros has dependent columns, so no such column gets here.
    private static bool IsConstant(ReadOnlySpan<double> column) => column.IndexOfAnyExcept(column[0]) < 0;

    private static void CopyColumn(DesignMatrix design, int index, Span<double> column)
    {
        for (var i = 0; i < column.Length; i++)
        {
            column[i] = design.RowSpan(i)[index];
        }
    }
}
