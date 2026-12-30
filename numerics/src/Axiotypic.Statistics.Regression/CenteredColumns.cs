// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The columns of a design, each less an origin if there is an intercept.</summary>
/// <remarks>
/// An intercept takes up any number that is subtracted from the other columns. That must happen before the rows are whitened,
/// because the column of ones is not constant afterward. A column such as a time stamp is far from zero for its spread, so it
/// would nearly repeat the intercept.
/// </remarks>
internal sealed class CenteredColumns
{
    private readonly DesignMatrix _design;
    private readonly bool _hasIntercept;

    // Column j is x / 2^_shifts[j] - _origins[j]. The power is one unless the difference could overflow.
    private readonly int[] _shifts;
    private readonly double[] _origins;

    private CenteredColumns(DesignMatrix design)
    {
        _design = design;
        _hasIntercept = design.Schema.Terms[0].Kind == TermKind.Intercept;
        _shifts = new int[design.ColumnCount];
        _origins = new double[design.ColumnCount];
    }

    internal int RowCount => _design.RowCount;
    internal int Count => _design.ColumnCount;

    /// <summary>Chooses the origins.</summary>
    /// <param name="design">A complete design without a column of zeros.</param>
    /// <param name="covariance">The covariance of the errors.</param>
    internal static CenteredColumns Create(DesignMatrix design, ObservationCovariance covariance)
    {
        var columns = new CenteredColumns(design);
        if (!columns._hasIntercept)
        {
            return columns;
        }

        // Any origin gives the same solution. The precise rows matter most, so use one that is near them.
        var weights = new double[design.RowCount];
        var smallest = covariance.GetDeviation(0);
        for (var i = 1; i < weights.Length; i++)
        {
            smallest = (covariance.GetDeviation(i) - smallest).Value.High < 0 ? covariance.GetDeviation(i) : smallest;
        }

        var total = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            var ratio = (smallest / covariance.GetDeviation(i)).Restore();
            total += weights[i] = ratio * ratio;
        }

        for (var j = 1; j < columns.Count; j++)
        {
            var largest = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                largest = Math.Max(largest, Math.Abs(design[i, j]));
            }

            var exponent = Math.ILogB(largest);
            var sum = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                sum += weights[i] * Math.ScaleB(design[i, j], -exponent);
            }

            columns._shifts[j] = Math.Max(0, exponent - 1000);
            columns._origins[j] = Math.ScaleB(sum / total, exponent - columns._shifts[j]);
        }

        return columns;
    }

    // The difference is exact, because the second number holds what the first one rounds away.
    private WidePair Read(ReadOnlySpan<double> row, int j)
    {
        var (difference, removed) = GeneralizedLinearModel.SubtractOffset(Math.ScaleB(row[j], -_shifts[j]), _origins[j]);
        return WidePair.From(new DoublePair(difference, removed), _shifts[j]);
    }

    /// <summary>Gets the whitened columns.</summary>
    internal PairColumns Whiten(ObservationCovariance covariance)
    {
        var result = new PairColumns(RowCount, Count);
        var values = new WidePair[RowCount];
        for (var j = 0; j < Count; j++)
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = Read(_design.RowSpan(i), j) / covariance.GetDeviation(i);
            }

            result.Set(j, values);
        }

        covariance.RemoveCorrelations(result);
        return result;
    }

    /// <summary>Multiplies one row of these columns by their coefficients.</summary>
    /// <param name="index">The row.</param>
    /// <param name="coefficients">The coefficients.</param>
    /// <param name="size">Receives the largest term.</param>
    internal WidePair Evaluate(int index, WidePair[] coefficients, out WidePair size)
    {
        size = default;
        var row = _design.RowSpan(index);
        var sum = default(WidePair);
        for (var j = 0; j < coefficients.Length; j++)
        {
            var term = Read(row, j) * coefficients[j];
            size = size.GetLarger(term);
            sum += term;
        }

        return sum;
    }

    /// <summary>Subtracts one row of these columns times their coefficients from a response, and rounds only the result.</summary>
    /// <param name="index">The row.</param>
    /// <param name="coefficients">The coefficients.</param>
    /// <param name="response">The response.</param>
    /// <param name="offset">The offset, which is also subtracted.</param>
    internal WidePair SubtractExactly(int index, WidePair[] coefficients, double response, double offset)
    {
        var row = _design.RowSpan(index);
        var sum = default(ExactProductSum);
        sum.AddProduct(response, 1);
        sum.AddProduct(-offset, 1);
        for (var j = 0; j < coefficients.Length; j++)
        {
            var (value, exponent) = coefficients[j];
            sum.AddProduct(-row[j], value.High, exponent);
            sum.AddProduct(-row[j], value.Low, exponent);
            sum.AddProduct(_origins[j], value.High, exponent + _shifts[j]);
            sum.AddProduct(_origins[j], value.Low, exponent + _shifts[j]);
        }

        if (sum.Sign == 0)
        {
            return default;
        }

        var (high, first) = sum.GetNormalizedSum();
        sum.AddProduct(-high, 1, first);
        var (low, second) = sum.Sign == 0 ? default : sum.GetNormalizedSum();
        return WidePair.From(new DoublePair(high), first) + WidePair.From(new DoublePair(low), second);
    }

    /// <summary>Changes numbers that belong to the coefficients of these columns to those of the original columns.</summary>
    /// <param name="values">A matrix by rows, with a row for each column of the design. The result replaces it.</param>
    internal void Restore(WidePair[] values)
    {
        var width = values.Length / Count;
        for (var j = 1; _hasIntercept && j < Count; j++)
        {
            var origin = WidePair.From(new DoublePair(_origins[j]), _shifts[j]);
            for (var k = 0; k < width; k++)
            {
                values[k] -= origin * values[j * width + k];
            }
        }
    }
}
