// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

/// <summary>A matrix by columns whose entries have about 32 digits. Each column also has a power of two.</summary>
internal sealed class PairColumns(int rows, int columns)
{
    private readonly double[] _high = new double[checked(rows * columns)];
    private readonly double[] _low = new double[checked(rows * columns)];
    private readonly int[] _exponents = new int[columns];

    internal int RowCount => rows;
    internal int Count => columns;

    private Span<double> High(int column) => _high.AsSpan(column * rows, rows);
    private Span<double> Low(int column) => _low.AsSpan(column * rows, rows);

    /// <summary>Gets the power of two that multiplies a column.</summary>
    internal int Exponent(int column) => _exponents[column];

    /// <summary>Writes a column. Its largest entry is then in [1, 2).</summary>
    /// <remarks>An entry that is about 1e308 times smaller than the largest one can become zero.</remarks>
    internal void Set(int column, ReadOnlySpan<WidePair> values)
    {
        var exponent = int.MinValue;
        foreach (var value in values)
        {
            exponent = value.IsZero ? exponent : Math.Max(exponent, value.Exponent);
        }

        var high = High(column);
        var low = Low(column);
        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i].IsZero ? default : values[i].Value.Scale(values[i].Exponent - exponent);
            (high[i], low[i]) = (value.High, value.Low);
        }

        _exponents[column] = exponent == int.MinValue ? 0 : exponent;
    }

    internal PairColumns Copy()
    {
        var copy = new PairColumns(rows, columns);
        _high.CopyTo(copy._high, 0);
        _low.CopyTo(copy._low, 0);
        _exponents.CopyTo(copy._exponents, 0);
        return copy;
    }

    /// <summary>Gets the length of the difference between the first column and that of a copy with the same power of two.</summary>
    internal Scaled MeasureDifference(PairColumns other)
    {
        var difference = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            difference[i] = (new DoublePair(_high[i], _low[i]) - new DoublePair(other._high[i], other._low[i])).High;
        }

        return new(DenseMatrix.Norm(difference), _exponents[0]);
    }

    /// <summary>Gets the entries of a column, rounded and without its power of two.</summary>
    internal double[] Round(int column) => High(column).ToArray();

    /// <summary>Gets the length of a column.</summary>
    internal Scaled Measure(int column) => new(DenseMatrix.Norm(High(column)), _exponents[column]);

    /// <summary>Solves L X = B in place, for a lower triangular matrix L by rows.</summary>
    internal void SolveLower(ReadOnlySpan<double> lower)
    {
        for (var i = 0; i < rows; i++)
        {
            var row = lower.Slice(i * rows, i + 1);
            for (var j = 0; j < columns; j++)
            {
                var high = High(j);
                var low = Low(j);
                var value = (new DoublePair(high[i], low[i]) - Dot(row[..i], [], high[..i], low[..i])) / new DoublePair(row[i]);
                (high[i], low[i]) = (value.High, value.Low);
            }
        }
    }

    /// <summary>Makes a column orthogonal to the first columns of another matrix, which have length one.</summary>
    /// <param name="column">The column.</param>
    /// <param name="basis">The other matrix, or this one.</param>
    /// <param name="parts">Receives the multiple of each of those columns that was in this one. Their number is its length.</param>
    internal void Remove(int column, PairColumns basis, Span<DoublePair> parts)
    {
        for (var k = 0; k < parts.Length; k++)
        {
            parts[k] = Dot(basis.High(k), basis.Low(k), High(column), Low(column));
            SubtractMultiple(column, parts[k], basis, k);
        }
    }

    /// <summary>Divides a column by its length, and returns the length without the power of two.</summary>
    internal DoublePair Normalize(int column)
    {
        var high = High(column);
        var low = Low(column);
        var square = Dot(high, low, high, low);
        if (!(square.High > 0))
        {
            return default;
        }

        var length = DoublePair.Sqrt(square);
        for (var i = 0; i < rows; i++)
        {
            var value = new DoublePair(high[i], low[i]) / length;
            (high[i], low[i]) = (value.High, value.Low);
        }

        return length;
    }

    // The first vector can have no low parts.
    private static DoublePair Dot(ReadOnlySpan<double> firstHigh, ReadOnlySpan<double> firstLow,
        ReadOnlySpan<double> secondHigh, ReadOnlySpan<double> secondLow)
    {
        var (sums, rests) = (Vector<double>.Zero, Vector<double>.Zero);
        var i = 0;
        for (; i <= firstHigh.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            var (x, y) = (new Vector<double>(firstHigh[i..]), new Vector<double>(secondHigh[i..]));
            var product = x * y;
            var rest = Vector.FusedMultiplyAdd(x, y, -product) + x * new Vector<double>(secondLow[i..]);
            if (!firstLow.IsEmpty)
            {
                rest += new Vector<double>(firstLow[i..]) * y;
            }

            // The error of an addition is a double (Knuth's TwoSum).
            var sum = sums + product;
            var added = sum - sums;
            rests += (sums - (sum - added)) + (product - added) + rest;
            sums = sum;
        }

        var total = default(DoublePair);
        for (var lane = 0; lane < Vector<double>.Count; lane++)
        {
            total += new DoublePair(sums[lane]) + new DoublePair(rests[lane]);
        }

        for (; i < firstHigh.Length; i++)
        {
            total += new DoublePair(firstHigh[i], firstLow.IsEmpty ? 0 : firstLow[i]) * new DoublePair(secondHigh[i], secondLow[i]);
        }

        return total;
    }

    private void SubtractMultiple(int column, DoublePair factor, PairColumns source, int other)
    {
        var high = High(column);
        var low = Low(column);
        var sourceHigh = source.High(other);
        var sourceLow = source.Low(other);
        var (factorHigh, factorLow) = (new Vector<double>(-factor.High), new Vector<double>(-factor.Low));
        var i = 0;
        for (; i <= rows - Vector<double>.Count; i += Vector<double>.Count)
        {
            var (x, old) = (new Vector<double>(sourceHigh[i..]), new Vector<double>(high[i..]));
            var product = factorHigh * x;
            var sum = old + product;
            var added = sum - old;
            var rest = (old - (sum - added)) + (product - added) + new Vector<double>(low[i..]) +
                Vector.FusedMultiplyAdd(factorHigh, x, -product) + factorHigh * new Vector<double>(sourceLow[i..]) + factorLow * x;
            var next = sum + rest;
            next.CopyTo(high[i..]);
            (rest - (next - sum)).CopyTo(low[i..]);
        }

        for (; i < rows; i++)
        {
            var value = new DoublePair(high[i], low[i]) - factor * new DoublePair(sourceHigh[i], sourceLow[i]);
            (high[i], low[i]) = (value.High, value.Low);
        }
    }
}
