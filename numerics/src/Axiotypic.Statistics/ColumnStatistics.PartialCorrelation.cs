// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

public static partial class ColumnStatistics
{
    // The partial correlations come from the inverse of the correlation matrix C: that of columns i and j is -P[i, j]
    // / √(P[i, i] P[j, j]) with P = C⁻¹. Forming C would square the condition number and lose half the digits of
    // columns that nearly determine each other. Take Z = QR for the centered columns Z, with W the inverse of R. Then P
    // is WWᵀ apart from the scale of each column, which cancels. So each result is minus the cosine of the angle
    // between two rows of W, and the length of row i is one over the length of what is left of column i after a
    // regression on the rest.
    private static NumericMatrix<double> GetPartialCorrelation(CenteredColumns table)
    {
        var count = table.Count;
        var result = new double[checked(count * count)];
        var isConstant = new bool[count];

        for (var i = 0; i < count; i++)
        {
            var column = table[i];
            var length = PinnedPrimitives.Norm<double>(column);

            if (!double.IsFinite(length))
            {
                Array.Fill(result, double.NaN);
                return new NumericMatrix<double>(result, count, count);
            }

            var error = GetError(table, i);

            // Rounding could account for all of the differences between the values.
            if (length == 0.0 || error >= 1.0)
            {
                isConstant[i] = true;
                column.Clear();
                continue;
            }

            // Measure each column in units of its own error. Then a length of one means the same for all of them, and
            // the factorization chooses the most precise columns first.
            PinnedPrimitives.Divide(column, length * error, column);
        }

        var qr = QrFactorization.Create(table.AsTensor(), pivotColumns: true);
        var basis = new Basis(qr);

        for (var i = 0; i < count; i++)
        {
            var row = qr.ColumnPermutation[i];
            result[(row * count) + row] = isConstant[row] ? double.NaN : 1.0;

            for (var j = 0; j < i; j++)
            {
                var column = qr.ColumnPermutation[j];
                result[(row * count) + column] = result[(column * count) + row] = basis.GetPartialCorrelation(i, j);
            }
        }

        return new NumericMatrix<double>(result, count, count);
    }

    private const double Epsilon = 1.0 / (1L << 52);

    private const double RoundingFactor = 4.0;

    /// <summary>
    /// Gets the most that rounding can leave of a column that the others determine, as a fraction of its length.
    /// </summary>
    private static double GetError(in CenteredColumns table, int column)
    {
        // What the factorization leaves of a dependent column has two sources. Its own rounding grows with the size of
        // the table. That of the values is independent from one to the next, so it grows with the square root of the
        // number of columns that add up. In random tables of up to 100,000 rows, or with up to 30 columns that add up,
        // no more than 1.4 times the size in brackets was left. The factor leaves room for tables that do worse.
        return RoundingFactor * ((Epsilon * Math.Max(table.Length, table.Count))
            + (table.Roundings[column] * Math.Sqrt(table.Count)));
    }

    /// <summary>
    /// The columns that the factorization chose first, which are independent, and the others in terms of them. Each
    /// column is in units of its error, so a length of up to one can be rounding.
    /// </summary>
    /// <remarks>
    /// A dependent column k is a sum of basis columns i, each times a weight. That gives one relation between the
    /// columns for each k, with the weights for the basis columns, minus one for k and zero for the other dependent
    /// columns. Together these are all the relations. Take the two numbers that each relation has for columns i and
    /// j:
    /// <list type="bullet">
    /// <item>If they are always zero, no relation involves i or j. The dependent columns then add nothing to allow
    /// for that the basis does not have.</item>
    /// <item>If those of i are always a fixed multiple of those of j, what is left of the two columns is equal up to
    /// that multiple, and the correlation is -1 or 1.</item>
    /// <item>Otherwise some sum of relations involves only one of the two. The other columns determine that one, and
    /// nothing is left of it.</item>
    /// </list>
    /// </remarks>
    private readonly ref struct Basis
    {
        private readonly int _rank;
        private readonly int _dependentCount;
        private readonly double[] _correlations;

        // For each basis column, its weight in each relation, scaled to length one.
        private readonly double[] _weights;

        // How far rounding can turn each row of weights, or infinity for a row of zeros.
        private readonly double[] _errors;

        public Basis(QrFactorization qr)
        {
            var count = qr.ColumnCount;
            var r = qr.CopyR();
            _rank = 0;

            while (_rank < Math.Min(qr.RowCount, count) && Math.Abs(r[(_rank * count) + _rank]) > 1.0)
            {
                _rank++;
            }

            _dependentCount = count - _rank;
            _correlations = new double[_rank * _rank];
            _weights = new double[_rank * _dependentCount];
            _errors = new double[count];

            if (_rank == 0)
            {
                return;
            }

            // Solve R₁₁ [W T] = [I R₁₂] for the inverse W and the weights T.
            var solution = new double[_rank * count];

            for (var i = 0; i < _rank; i++)
            {
                solution[(i * count) + i] = 1.0;
                r.AsSpan((i * count) + _rank, _dependentCount).CopyTo(solution.AsSpan((i * count) + _rank));
            }

            var view = new TensorSpan<double>(solution, [_rank, count]);
            Triangular.SolveMany(
                TensorViews.AsMatrix(r, _rank, _rank, count, 1), view, view, Triangle.Upper);

            Matrix.Gram(
                TensorViews.AsMatrix(solution, _rank, _rank, count, 1),
                new TensorSpan<double>(_correlations, [_rank, _rank]),
                transpose: true);

            for (var i = 0; i < _rank; i++)
            {
                var weights = _weights.AsSpan(i * _dependentCount, _dependentCount);
                solution.AsSpan((i * count) + _rank, _dependentCount).CopyTo(weights);

                // A weight matters only for the part of column i that the rest of the basis cannot supply.
                var remainder = 1.0 / Math.Sqrt(_correlations[(i * _rank) + i]);
                var length = PinnedPrimitives.Norm<double>(weights);
                _errors[i] = length * remainder > 1.0 ? 1.0 / (length * remainder) : double.PositiveInfinity;
                PinnedPrimitives.Divide(weights, length, weights);
            }

            Normalize(_correlations, _rank);
        }

        /// <summary>Gets the partial correlation of the columns at two different places in the order of the
        /// factorization.</summary>
        public double GetPartialCorrelation(int i, int j)
        {
            // The basis determines each of the two. A table with more columns than rows has many such pairs.
            if (i >= _rank && j >= _rank)
            {
                return double.NaN;
            }

            var (isFreeI, isFreeJ) = (IsFree(i), IsFree(j));

            if (isFreeI && isFreeJ)
            {
                return 0.0 - _correlations[(i * _rank) + j];
            }

            if (isFreeI || isFreeJ)
            {
                return double.NaN;
            }

            // The sine of the angle between the two rows of weights is zero if one is a multiple of the other.
            var cosine = 0.0;

            for (var k = 0; k < _dependentCount; k++)
            {
                cosine += GetWeight(i, k) * GetWeight(j, k);
            }

            var squares = 0.0;

            for (var k = 0; k < _dependentCount; k++)
            {
                var difference = GetWeight(i, k) - (cosine * GetWeight(j, k));
                squares += difference * difference;
            }

            // Two large errors add up to more than any sine. An angle of 45 degrees is still far from a multiple.
            var sine = Math.Sqrt(squares);
            var isMultiple = sine <= GetError(i) + GetError(j) + (4.0 * Epsilon) && sine < Math.Abs(cosine);
            return isMultiple ? -Math.Sign(cosine) : double.NaN;
        }

        // Whether no relation involves the column.
        private bool IsFree(int column)
        {
            return column < _rank && double.IsPositiveInfinity(_errors[column]);
        }

        private double GetError(int column)
        {
            return column < _rank ? _errors[column] : 0.0;
        }

        private double GetWeight(int column, int relation)
        {
            return column < _rank ? _weights[(column * _dependentCount) + relation]
                : column - _rank == relation ? -1.0
                : 0.0;
        }
    }
}
