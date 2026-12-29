// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Decides whether some rows of a design determine a linear function of its coefficients.</summary>
/// <remarks>
/// They do exactly when the weights of the function are a combination of the rows. Regression makes the same decision for a
/// fit, with factors that it already has. This library cannot use that code, so its tests compare the two.
/// </remarks>
internal sealed class RowSpace
{
    // Singular values below this share of the largest are rounding. DesignRank in Regression uses the same figure.
    private const double RankTolerance = 1e-13;

    // The rounding that a mismatch can have, relative to the sizes that enter it, and the largest mismatch in any case. Large
    // numbers that differ by little need large weights, which make the limit large too. At 1e-12 the check then accepted
    // estimands that the rows do not determine. At 3e-15 it refused some that thousands of rows do determine.
    private const double Rounding = 1e-14;
    private const double LargestMismatch = 0.01;

    private readonly int _rowCount;
    private readonly bool[] _isZero;
    private readonly int[] _used;
    private readonly double[] _scales;
    private readonly double[] _equations;
    private readonly double _norm;
    private readonly SvdFactorization? _factors;

    /// <summary>Factors the rows once, for any number of contrasts.</summary>
    /// <remarks>
    /// A level, or a pair of them, that no row has gives a column of zeros. X leaves those out, because a plan can
    /// declare far more levels than a study has. If there are then more rows than columns, the factor R of X = QR
    /// stands for the rows. It has one row for each column of X, and its rows have the same combinations. A question
    /// then takes the same time for any number of rows, and the rounding of a sum over many rows does not enter the
    /// answer.
    /// </remarks>
    /// <param name="design">The design, with no missing values.</param>
    /// <param name="rows">The positions of the rows to use.</param>
    public RowSpace(DesignMatrix design, ReadOnlySpan<int> rows)
    {
        // To find a combination a of the rows of X, solve Xᵀa = c. Each column of X is then an equation. Divide each equation
        // by its largest entry, so that the units of an input do not matter.
        var width = design.ColumnCount;
        _isZero = new bool[width];
        _scales = new double[width];
        foreach (var row in rows)
        {
            var values = design.RowSpan(row);
            for (var j = 0; j < width; j++)
            {
                _scales[j] = Math.Max(_scales[j], Math.Abs(values[j]));
            }
        }

        for (var j = 0; j < width; j++)
        {
            if (_scales[j] == 0)
            {
                _isZero[j] = true;
                _scales[j] = 1;
            }
        }

        _used = [.. Enumerable.Range(0, width).Where(j => !_isZero[j])];
        width = _used.Length;
        var scaled = new double[checked(width * rows.Length)];
        for (var i = 0; i < rows.Length; i++)
        {
            var values = design.RowSpan(rows[i]);
            for (var j = 0; j < width; j++)
            {
                scaled[(i * width) + j] = values[_used[j]] / _scales[_used[j]];
            }
        }

        _rowCount = rows.Length;
        if (width > 0 && rows.Length > width)
        {
            scaled = QrFactorization.Create(new ReadOnlyTensorSpan<double>(scaled, [rows.Length, width])).CopyR();
            _rowCount = width;
        }

        _equations = new double[scaled.Length];
        for (var i = 0; i < _rowCount; i++)
        {
            for (var j = 0; j < width; j++)
            {
                _equations[(j * _rowCount) + i] = scaled[(i * width) + j];
            }
        }

        _norm = PinnedPrimitives.Norm<double>(_equations);
        _factors = _equations.Length == 0 ? null : SvdFactorization.Create(Equations);
    }

    private ReadOnlyTensorSpan<double> Equations => new(_equations, [_used.Length, _rowCount]);

    /// <summary>Whether a contrast is a combination of the rows.</summary>
    /// <param name="contrast">A contrast with one row. A row of zeros is not determined, because it states no difference.</param>
    public bool Contains(Contrast contrast)
    {
        if (_factors is null)
        {
            return false;
        }

        var weights = contrast.RowSpan(0);
        for (var j = 0; j < weights.Length; j++)
        {
            // If a column is zero in every row, the rows say nothing about its coefficient.
            if (_isZero[j] && weights[j] != 0)
            {
                return false;
            }
        }

        var target = new double[_used.Length];
        for (var j = 0; j < target.Length; j++)
        {
            target[j] = weights[_used[j]] / _scales[_used[j]];
        }

        var size = PinnedPrimitives.Norm<double>(target);
        if (size == 0 || !double.IsFinite(size))
        {
            return false;
        }

        var solution = LeastSquares.SolveMinimumNorm(Equations, _factors, _factors.GetRank(RankTolerance), target);

        // A row of the design has a rounding error in proportion to its entries, and the combination multiplies it. The
        // two profiles have errors of their own, which can be large next to a small difference.
        var entries = _norm * PinnedPrimitives.Norm(solution.Coefficients);
        if (contrast.TryGetSourceRows(0, out var first, out var second))
        {
            entries += ScaledNorm(first) + ScaledNorm(second);
        }

        return solution.ResidualNorm <= Math.Min(Rounding * (size + entries), LargestMismatch * size);
    }

    private double ScaledNorm(ReadOnlySpan<double> row)
    {
        var values = new double[row.Length];
        PinnedPrimitives.Divide(row, _scales, values);
        return PinnedPrimitives.Norm<double>(values);
    }
}
