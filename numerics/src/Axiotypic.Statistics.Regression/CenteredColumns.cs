// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The solution of a <see cref="GeneralizedLeastSquares"/> problem. It keeps powers of two apart from numbers that
/// they could overflow.</summary>
internal sealed record GlsSolution(int Iterations)
{
    // In the units of the original columns and response.
    internal required double[] Coefficients { get; init; }

    // Without the offset. Multiply these by two to the power of Unit.
    internal required DoublePair[] Means { get; init; }
    internal required DoublePair[] Residuals { get; init; }
    internal required int Unit { get; init; }

    // Multiply these by two to the power of WhiteExponent.
    internal required double[] White { get; init; }
    internal required int WhiteExponent { get; init; }
}

/// <summary>The columns of a design, each divided by a power of two and, if there is an intercept, less an origin.</summary>
/// <remarks>
/// An intercept takes up any number that is subtracted from the other columns. That must happen before the rows are whitened,
/// because the column of ones is not constant afterward. A column such as a time stamp is far from zero for its spread. It
/// would nearly repeat the intercept, and rounding would take most of its digits.
/// </remarks>
internal sealed class CenteredColumns
{
    private readonly DesignMatrix _design;
    private readonly bool _hasIntercept;

    // Column j is x / 2^_exponents[j] - _origins[j].
    private readonly int[] _exponents;
    private readonly double[] _origins;

    private CenteredColumns(DesignMatrix design)
    {
        _design = design;
        _hasIntercept = design.Schema.Terms[0].Kind == TermKind.Intercept;
        _exponents = new int[design.ColumnCount];
        _origins = new double[design.ColumnCount];
    }

    internal int RowCount => _design.RowCount;
    internal int Count => _design.ColumnCount;

    /// <summary>Chooses the scales and origins.</summary>
    /// <param name="design">A complete design without a column of zeros.</param>
    /// <param name="deviations">The standard deviation of each error, in any unit.</param>
    internal static CenteredColumns Create(DesignMatrix design, ReadOnlySpan<double> deviations)
    {
        var columns = new CenteredColumns(design);
        var smallest = double.PositiveInfinity;
        foreach (var deviation in deviations)
        {
            smallest = Math.Min(smallest, deviation);
        }

        for (var j = 0; j < columns.Count; j++)
        {
            var largest = 0.0;
            for (var i = 0; i < columns.RowCount; i++)
            {
                largest = Math.Max(largest, Math.Abs(design[i, j]));
            }

            columns._exponents[j] = Math.ILogB(largest);
            if (j == 0 || !columns._hasIntercept)
            {
                continue;
            }

            // Any origin gives the same solution. The precise rows matter most, so use one that is near them.
            var (sum, total) = (0.0, 0.0);
            for (var i = 0; i < columns.RowCount; i++)
            {
                var weight = smallest / deviations[i] * (smallest / deviations[i]);
                sum += weight * Math.ScaleB(design[i, j], -columns._exponents[j]);
                total += weight;
            }

            columns._origins[j] = sum / total;
        }

        return columns;
    }

    // The difference is exact, because the second number holds what the first one rounds away.
    private DoublePair Read(ReadOnlySpan<double> row, int j)
    {
        var (difference, removed) = GeneralizedLinearModel.SubtractOffset(Math.ScaleB(row[j], -_exponents[j]), _origins[j]);
        return new DoublePair(difference, removed);
    }

    /// <summary>Gets the whitened columns by rows, with each column divided by one more power of two.</summary>
    /// <param name="covariance">The covariance of the errors.</param>
    /// <param name="exponents">Receives those powers.</param>
    internal double[] Whiten(ObservationCovariance covariance, out int[] exponents)
    {
        var p = Count;
        var values = new double[checked(RowCount * p)];
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.RowSpan(i);
            for (var j = 0; j < p; j++)
            {
                values[i * p + j] = Read(row, j).High;
            }
        }

        covariance.Whiten(values);
        GeneralizedLeastSquares.CheckRange(values);
        exponents = new int[p];
        for (var j = 0; j < p; j++)
        {
            var largest = 0.0;
            for (var i = 0; i < RowCount; i++)
            {
                largest = Math.Max(largest, Math.Abs(values[i * p + j]));
            }

            exponents[j] = largest == 0 ? 0 : Math.ILogB(largest);
            for (var i = 0; i < RowCount; i++)
            {
                values[i * p + j] = Math.ScaleB(values[i * p + j], -exponents[j]);
            }
        }

        return values;
    }

    /// <summary>Multiplies one row of these columns by their coefficients.</summary>
    internal DoublePair Evaluate(int index, DoublePair[] coefficients)
    {
        var row = _design.RowSpan(index);
        var sum = default(DoublePair);
        for (var j = 0; j < coefficients.Length; j++)
        {
            var entry = Read(row, j);
            sum += entry.High * coefficients[j] + new DoublePair(entry.Low * coefficients[j].High);
        }

        return sum;
    }

    /// <summary>Changes the coefficients of these columns to those of the original ones.</summary>
    /// <param name="coefficients">The coefficients, divided by two to the power of the unit.</param>
    /// <param name="unit">The unit of the response.</param>
    /// <exception cref="OverflowException">A coefficient is outside the range of a double.</exception>
    internal double[] Restore(DoublePair[] coefficients, int unit)
    {
        var result = new double[Count];
        var intercept = coefficients[0];
        for (var j = 0; j < result.Length; j++)
        {
            intercept -= _origins[j] * coefficients[j];
            result[j] = Math.ScaleB(coefficients[j].High, unit - _exponents[j]);
        }

        if (_hasIntercept)
        {
            result[0] = Math.ScaleB(intercept.High, unit);
        }

        return VectorKernels.AllFinite(result) ? result : throw new OverflowException("A coefficient overflowed.");
    }

    /// <summary>Changes a square root of a covariance of coefficients in the same way.</summary>
    /// <param name="factor">A matrix with one row for each whitened column.</param>
    /// <param name="exponents">The powers from <see cref="Whiten"/>.</param>
    internal Scaled[] RestoreFactor(double[] factor, int[] exponents)
    {
        var p = Count;
        var result = new Scaled[factor.Length];
        for (var k = 0; k < p; k++)
        {
            var intercept = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            for (var j = 0; j < p; j++)
            {
                var value = Math.ScaleB(factor[j * p + k], -exponents[j]);
                result[j * p + k] = new Scaled(value, -_exponents[j]);
                var product = _origins[j] * value;
                intercept.Add(j == 0 ? value : -product);
                intercept.Add(j == 0 ? 0 : Math.FusedMultiplyAdd(-_origins[j], value, product));
            }

            if (_hasIntercept)
            {
                result[k] = new Scaled(intercept.GetSum(), 0);
            }
        }

        return result;
    }
}
