// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// The population design X = Q R in orthonormal coordinates, and its projection off the group effects.
// Predictors that lie far from zero or nearly coincide would otherwise cancel in X beta and leave their
// information matrix to rounding error. QR keeps an intercept as a column of its own, which matters
// because large group effects take away nearly all of its information and little of the other columns'.
//
// With A = Z L and K = I + A'WA, a column b gives a stacked vector of K^-1 A'Wb and
// W^1/2 (b - A K^-1 A'Wb). The inner products of these vectors are those of V^-1, for V = W^-1 + A A'.
// They are sums of squares at a minimum, without the cancellation in b'Wb - b'WA K^-1 A'Wb.
internal sealed class PopulationColumns
{
    // Far below what a search can notice. Unless the groups differ by very much, no column needs a second refinement.
    private const double RefinementTolerance = 1e-10;

    private readonly int _n;
    private readonly int _p;
    private readonly int _d;
    private readonly double[] _q;
    private readonly double[] _r;
    private readonly double[][] _projected;
    private readonly double[] _root;

    // Pass a response to project it as the last column.
    internal PopulationColumns(DesignMatrix design, int dimension, bool response = false)
    {
        _n = design.RowCount;
        _p = design.ColumnCount;
        _d = dimension;
        (_q, _r) = Orthonormalize(design);
        _projected = new double[response ? _p + 1 : _p][];
        for (var j = 0; j < _projected.Length; j++)
        {
            _projected[j] = new double[checked(_d + _n)];
        }

        _root = new double[checked(_p * _projected.Length)];
    }

    // The factors of X = Q R, with Q by columns and the upper triangular R by rows.
    internal static (double[] Q, double[] R) Orthonormalize(DesignMatrix design)
    {
        var (n, p) = (design.RowCount, design.ColumnCount);
        var scaled = new double[checked(n * p)];
        var exponents = new int[p];
        for (var j = 0; j < p; j++)
        {
            var largest = 0.0;
            for (var i = 0; i < n; i++)
            {
                largest = Math.Max(largest, Math.Abs(design[i, j]));
            }

            // Powers of two keep the columns exact and their products in range.
            exponents[j] = Math.ILogB(largest);
            for (var i = 0; i < n; i++)
            {
                scaled[i * p + j] = Math.ScaleB(design[i, j], -exponents[j]);
            }
        }

        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(scaled, [n, p]));
        var rows = qr.CopyQ();
        var q = new double[rows.Length];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < p; j++)
            {
                q[j * n + i] = rows[i * p + j];
            }
        }

        var r = qr.CopyR();
        for (var i = 0; i < p; i++)
        {
            for (var j = i; j < p; j++)
            {
                r[i * p + j] = Math.ScaleB(r[i * p + j], exponents[j]);
            }
        }

        return (q, r);
    }

    internal ReadOnlySpan<double> this[int column] => _q.AsSpan(column * _n, _n);

    // Group coordinates come first. The population columns are orthonormal and the response is orthogonal to them.
    internal ReadOnlySpan<double> Projected(int column) => _projected[column];

    // The coordinates R beta, and their inverse.
    internal double[] Rotate(ReadOnlySpan<double> coefficients)
    {
        var result = new double[_p];
        for (var i = 0; i < _p; i++)
        {
            result[i] = PinnedPrimitives.Dot(_r.AsSpan(i * _p + i, _p - i), coefficients[i..]);
        }

        return result;
    }

    // The sum of the lengths of the terms X_j beta_j.
    internal double GetTermLength(ReadOnlySpan<double> coefficients)
    {
        var sum = 0.0;
        for (var j = 0; j < _p; j++)
        {
            var length = 0.0;
            for (var i = 0; i <= j; i++)
            {
                length = double.Hypot(length, _r[i * _p + j] * coefficients[j]);
            }

            sum += length;
        }

        return sum;
    }

    internal double[] Restore(ReadOnlySpan<double> rotated)
    {
        var result = rotated.ToArray();
        Solve(_r, _p, result);
        return result;
    }

    internal void Project(MixedDesign design, MixedSystem system, ReadOnlySpan<double> weights = default,
        ReadOnlySpan<double> response = default)
    {
        for (var j = 0; j < _projected.Length; j++)
        {
            var column = _projected[j];
            design.Project(system, j < _p ? this[j] : response, weights, column);
            for (var k = 0; k < Math.Min(j, _p); k++)
            {
                var dot = PinnedPrimitives.Dot<double>(_projected[k], column);
                PinnedPrimitives.MultiplyAdd<double>(_projected[k], -dot, column, column);
                _root[k * _projected.Length + j] = dot;
            }

            // Between groups, the coefficients of the earlier columns can be far larger than within them. They multiply the
            // rounding errors of those columns, so refine what is left.
            design.Refine(system, weights, column, RefinementTolerance);

            if (j < _p)
            {
                var norm = PinnedPrimitives.Norm<double>(column);
                if (!(norm > 0) || !double.IsFinite(norm))
                {
                    throw new NumericsArgumentException("The population columns must be finite and linearly independent.");
                }

                PinnedPrimitives.Divide<double>(column, norm, column);
                _root[j * _projected.Length + j] = norm;
            }
        }
    }

    // The largest imbalance of a projected column, for a Gaussian model.
    internal double GetImbalance(MixedDesign design)
    {
        var error = new double[_d];
        return _projected.Max(column => design.GetImbalance(default, column, error));
    }

    // Half the log determinant of X'V^-1 X.
    internal double HalfLogDeterminant
    {
        get
        {
            var value = 0.0;
            for (var j = 0; j < _p; j++)
            {
                value += Math.Log(_root[j * _projected.Length + j]) + Math.Log(Math.Abs(_r[j * _p + j]));
            }

            return value;
        }
    }

    // The generalized least-squares coefficients of the projected response, in rotated coordinates.
    internal double[] ResponseCoefficients()
    {
        var result = new double[_p];
        for (var j = 0; j < _p; j++)
        {
            result[j] = _root[j * _projected.Length + _p];
        }

        Solve(_root, _projected.Length, result);
        return result;
    }

    // The upper triangular factor F with F F' = (X'V^-1 X)^-1, in the original coordinates.
    internal double[] InverseRoot()
    {
        var result = RotatedInverseRoot();
        var column = new double[_p];
        for (var j = 0; j < _p; j++)
        {
            for (var i = 0; i < _p; i++)
            {
                column[i] = result[i * _p + j];
            }

            Solve(_r, _p, column);
            for (var i = 0; i <= j; i++)
            {
                result[i * _p + j] = column[i];
            }
        }

        return result;
    }

    // The upper triangular factor F with F F' = (Q'V^-1 Q)^-1, in rotated coordinates.
    internal double[] RotatedInverseRoot()
    {
        var result = new double[_p * _p];
        var column = new double[_p];
        for (var j = 0; j < _p; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            Solve(_root, _projected.Length, column);
            for (var i = 0; i <= j; i++)
            {
                result[i * _p + j] = column[i];
            }
        }

        return result;
    }

    // g'(Q'V^-1 Q)^-1 g for a gradient in rotated coordinates.
    internal double Decrement(ReadOnlySpan<double> gradient)
    {
        var solved = new double[_p];
        for (var j = 0; j < _p; j++)
        {
            var sum = gradient[j];
            for (var k = 0; k < j; k++)
            {
                sum -= _root[k * _projected.Length + j] * solved[k];
            }

            solved[j] = sum / _root[j * _projected.Length + j];
        }

        return PinnedPrimitives.SumOfSquares<double>(solved);
    }

    internal static void Solve(double[] upper, int stride, Span<double> vector)
    {
        for (var i = vector.Length - 1; i >= 0; i--)
        {
            var sum = vector[i];
            for (var j = i + 1; j < vector.Length; j++)
            {
                sum -= upper[i * stride + j] * vector[j];
            }

            vector[i] = sum / upper[i * stride + i];
        }
    }
}
