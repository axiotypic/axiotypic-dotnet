// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Columns of numbers with about 32 digits.</summary>
internal sealed class DoubleDoubleColumns
{
    // Rounding hides a column if the others leave less than this share of it.
    private const double SmallestPart = 1e-24;

    private readonly int _rows;

    // Each column has zeros at the end to fill its last vector.
    private readonly int _stride;
    private readonly Vector<double>[] _high;
    private readonly Vector<double>[] _low;

    internal DoubleDoubleColumns(int rows, int columns)
    {
        _rows = rows;
        _stride = (rows + Vector<double>.Count - 1) / Vector<double>.Count;
        _high = new Vector<double>[checked(_stride * columns)];
        _low = new Vector<double>[_high.Length];
    }

    internal DoubleDouble this[int row, int column]
    {
        get
        {
            var (place, lane) = Find(row, column);
            return new(_high[place][lane], _low[place][lane]);
        }

        set
        {
            var (place, lane) = Find(row, column);
            _high[place] = Vector.WithElement(_high[place], lane, value.High);
            _low[place] = Vector.WithElement(_low[place], lane, value.Low);
        }
    }

    /// <summary>Copies a column to the first column of another instance with the same number of rows.</summary>
    internal void CopyTo(DoubleDoubleColumns destination, int column)
    {
        _high.AsSpan(column * _stride, _stride).CopyTo(destination._high);
        _low.AsSpan(column * _stride, _stride).CopyTo(destination._low);
    }

    internal DoubleDouble Length(int column) => DoubleDouble.Sqrt(Dot(this, column, this, column));

    // Subtract the projection onto the first coordinates.Length columns, which must be orthonormal.
    // Modified Gram-Schmidt with a second pass removes the rounding of the first.
    // See Giraud et al. (2005), https://doi.org/10.1007/s00211-005-0615-4.
    internal void RemoveProjection(DoubleDoubleColumns vectors, int column, Span<DoubleDouble> coordinates)
    {
        coordinates.Clear();
        for (var pass = 0; pass < 2; pass++)
        {
            for (var k = 0; k < coordinates.Length; k++)
            {
                var part = Dot(this, k, vectors, column);
                coordinates[k] += part;
                vectors.SubtractMultiple(column, part, this, k);
            }
        }
    }

    // The preceding columns are orthonormal. Return this column's entries in the upper triangle.
    internal bool TryNormalize(int column, Span<DoubleDouble> coordinates, out DoubleDouble left)
    {
        var length = Length(column).High;
        RemoveProjection(this, column, coordinates[..column]);
        left = Length(column);
        if (!(left.High > SmallestPart * length))
            return false;

        for (var row = 0; row < _rows; row++)
            this[row, column] /= left;
        return true;
    }

    /// <summary>Gets the sum of the products of two columns.</summary>
    internal static DoubleDouble Dot(DoubleDoubleColumns first, int i, DoubleDoubleColumns second, int j)
    {
        var stride = first._stride;
        var leftHigh = first._high.AsSpan(i * stride, stride);
        var leftLow = first._low.AsSpan(i * stride, stride);
        var rightHigh = second._high.AsSpan(j * stride, stride);
        var rightLow = second._low.AsSpan(j * stride, stride);
        var high = Vector<double>.Zero;
        var low = Vector<double>.Zero;
        for (var k = 0; k < leftHigh.Length; k++)
        {
            var product = leftHigh[k] * rightHigh[k];
            var lost = Vector.FusedMultiplyAdd(leftHigh[k], rightHigh[k], -product);
            var sum = high + product;
            var added = sum - high;
            low += (high - (sum - added)) + (product - added) + lost + (leftHigh[k] * rightLow[k]) + (leftLow[k] * rightHigh[k]);
            high = sum;
        }

        DoubleDouble total = 0;
        for (var lane = 0; lane < Vector<double>.Count; lane++)
            total = total + high[lane] + low[lane];
        return total;
    }

    /// <summary>Subtracts a multiple of a column of another instance from a column of this one.</summary>
    internal void SubtractMultiple(int column, DoubleDouble factor, DoubleDoubleColumns source, int j)
    {
        var targetHigh = _high.AsSpan(column * _stride, _stride);
        var targetLow = _low.AsSpan(column * _stride, _stride);
        var sourceHigh = source._high.AsSpan(j * _stride, _stride);
        var sourceLow = source._low.AsSpan(j * _stride, _stride);
        var factorHigh = new Vector<double>(-factor.High);
        var factorLow = new Vector<double>(-factor.Low);
        for (var k = 0; k < targetHigh.Length; k++)
        {
            var product = factorHigh * sourceHigh[k];
            var lost = Vector.FusedMultiplyAdd(factorHigh, sourceHigh[k], -product);
            var old = targetHigh[k];
            var sum = old + product;
            var added = sum - old;
            var low = (old - (sum - added)) + (product - added) + targetLow[k] + lost + (factorHigh * sourceLow[k])
                + (factorLow * sourceHigh[k]);
            var next = sum + low;
            targetHigh[k] = next;
            targetLow[k] = low - (next - sum);
        }
    }

    private (int Place, int Lane) Find(int row, int column)
    {
        var (quotient, lane) = Math.DivRem(row, Vector<double>.Count);
        return ((column * _stride) + quotient, lane);
    }
}
