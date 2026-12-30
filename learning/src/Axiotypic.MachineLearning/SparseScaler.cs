// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Fits a separate scale for every feature of a sparse matrix. It does not center the features.</summary>
/// <remarks>
/// The scale is the population standard deviation, which <see cref="Standardizer"/> uses too. The zeros that the matrix
/// does not store count. The deviations are from the mean, but the transformation does not subtract the mean, because
/// that would fill in the zeros.
/// </remarks>
public sealed class SparseScaler
{
    internal SparseScaler()
    {
    }

    /// <summary>Learns the column scales from the training rows.</summary>
    /// <remarks>A column with the same value in every row, including one with no entries, gets scale one.</remarks>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <returns>The column scales to reuse on new rows.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is below the smallest normal double.</exception>
    public FittedSparseScaler Fit(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        _ = DenseData.TrainingShape([features.RowCount, features.ColumnCount]);
        SparseData.CheckFeatures(features);
        return FitValidated(features);
    }

    // The same configuration object is usable on its own and as a step in a pipeline.
#pragma warning disable CA1822
    internal FittedSparseScaler FitValidated(SparseMatrix<double> features)
#pragma warning restore CA1822
    {
        var columns = new Column[features.ColumnCount];
        var indices = features.ColumnIndices;
        var values = features.Values;
        for (var k = 0; k < values.Length; k++)
        {
            columns[indices[k]].Include(values[k]);
        }

        for (var j = 0; j < columns.Length; j++)
        {
            columns[j].ChooseUnit(features.RowCount);
        }

        for (var k = 0; k < values.Length; k++)
        {
            columns[indices[k]].AddToSum(values[k]);
        }

        for (var j = 0; j < columns.Length; j++)
        {
            columns[j].FindMean(features.RowCount);
        }

        for (var k = 0; k < values.Length; k++)
        {
            columns[indices[k]].AddDeviation(values[k]);
        }

        var scales = new double[columns.Length];
        for (var j = 0; j < scales.Length; j++)
        {
            scales[j] = columns[j].Scale(features.RowCount);
            if (!double.IsNormal(scales[j]))
            {
                throw new OverflowException($"The scale of column {j} is too small to represent.");
            }
        }

        return new FittedSparseScaler(scales);
    }

    // The matrix stores rows, so each pass over its entries updates every column a little.
    private struct Column
    {
        private int _count;
        private double _minimum;
        private double _maximum;
        private int _exponent;
        private double _unit;
        private double _sum;
        private double _lost;
        private double _mean;
        private double _deviations;
        private double _squares;
        private double _squaresLost;

        internal void Include(double value)
        {
            _minimum = _count == 0 ? value : Math.Min(_minimum, value);
            _maximum = _count == 0 ? value : Math.Max(_maximum, value);
            _count++;
        }

        // Works with values whose largest magnitude is between 1 and 2, so that no square overflows or vanishes.
        // Multiplying by a power of two does not round them. A constant column keeps a unit of zero.
        internal void ChooseUnit(int rows)
        {
            if (_count < rows)
            {
                (_minimum, _maximum) = (Math.Min(_minimum, 0), Math.Max(_maximum, 0));
            }

            if (_minimum != _maximum)
            {
                // The scale of a column of subnormal numbers is too small anyway. The limit keeps its unit finite.
                _exponent = Math.Max(Math.ILogB(Math.MaxMagnitude(_minimum, _maximum)), -1022);
                _unit = Math.ScaleB(1, -_exponent);
            }
        }

        // Neumaier's sum. An ordinary sum of many rows could leave the mean further from the values than they are from
        // each other.
        internal void AddToSum(double value)
        {
            value *= _unit;
            var sum = _sum + value;
            _lost += Math.Abs(_sum) >= Math.Abs(value) ? _sum - sum + value : value - sum + _sum;
            _sum = sum;
        }

        internal void FindMean(int rows) => _mean = (_sum + _lost) / rows;

        internal void AddDeviation(double value)
        {
            value *= _unit;
            var deviation = value - _mean;
            var back = deviation - value;
            var rounding = value - (deviation - back) - (_mean + back);
            _deviations += deviation;
            AddSquares(deviation, rounding, 1);
        }

        // Adds the square of deviation + rounding a number of times. Keeping what each step rounds away gives the sum
        // about twice the digits of a double. A scale at the smallest normal number then does not fall below it, and a
        // zero counts the same whether the matrix stores it or not.
        private void AddSquares(double deviation, double rounding, double times)
        {
            var square = deviation * deviation;
            var squareLost = Math.FusedMultiplyAdd(deviation, deviation, -square) + (2 * deviation * rounding);
            var product = times * square;
            var productLost = Math.FusedMultiplyAdd(times, square, -product) + (times * squareLost);
            var sum = _squares + product;
            _squaresLost += (_squares >= product ? _squares - sum + product : product - sum + _squares) + productLost;
            _squares = sum;
        }

        internal double Scale(int rows)
        {
            if (_unit == 0)
            {
                return 1;
            }

            // Each zero that is not stored deviates by the mean. The deviations would add up to zero if the mean were
            // exact, so their sum corrects for its rounding.
            double zeros = rows - _count;
            var deviations = _deviations - (zeros * _mean);
            AddSquares(-_mean, 0, zeros);
            var squares = _squares + (_squaresLost - (deviations * deviations / rows));
            return Math.ScaleB(Math.Sqrt(squares / rows), _exponent);
        }
    }
}
