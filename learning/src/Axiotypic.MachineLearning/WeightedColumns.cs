// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Exact sums Σ w x z, for one set of positive row weights w and every pair of columns x and z.</summary>
/// <remarks>
/// The product w x has up to 106 bits. This splits it into two integers of 53 bits, because an exact dot product takes
/// numbers of that size. Each sum therefore costs two dot products.
/// </remarks>
internal sealed class WeightedColumns : IDisposable
{
    private const int SignificandBits = 53;

    // ExactDotProduct stores a double as an integer times 2^(e - 1074), with e from 0 to 2045.
    private const int LargestExponent = 2045;
    private const int UnitExponent = 1074;

    private readonly int _rows;
    private readonly long[] _significands;
    private readonly short[] _exponents;

    /// <summary>Splits the weights. Set every column before a product reads it.</summary>
    internal WeightedColumns(ReadOnlySpan<double> weights, int count)
    {
        _rows = weights.Length;
        var length = checked(_rows * (count + 1));
        _significands = ArrayPool<long>.Shared.Rent(length);
        _exponents = ArrayPool<short>.Shared.Rent(length);
        Set(-1, weights);
    }

    // The weights are in front of the first column.
    private Span<long> Significands(int column) => _significands.AsSpan((column + 1) * _rows, _rows);

    private Span<short> Exponents(int column) => _exponents.AsSpan((column + 1) * _rows, _rows);

    internal void Set(int column, ReadOnlySpan<double> values) =>
        ExactDotProduct.Split(values, Significands(column), Exponents(column));

    /// <summary>Returns the sum of a column times the weights.</summary>
    internal ExactProductSum Sum(int column, CancellationToken cancellationToken) => ExactDotProduct.Compute(
        Significands(-1), Exponents(-1), Significands(column), Exponents(column), cancellationToken);

    /// <summary>Writes the sums of products of one column with the columns from <paramref name="first"/> on.</summary>
    internal void Multiply(int column, int first, Span<ExactProductSum> sums, CancellationToken cancellationToken)
    {
        var weights = Significands(-1);
        var weightExponents = Exponents(-1);
        var values = Significands(column);
        var valueExponents = Exponents(column);
        var (lowest, highest) = (int.MaxValue, int.MinValue);
        for (var i = 0; i < _rows; i++)
        {
            if (values[i] != 0)
            {
                var exponent = weightExponents[i] + valueExponents[i];
                lowest = Math.Min(lowest, exponent);
                highest = Math.Max(highest, exponent);
            }
        }

        if (highest == int.MinValue)
        {
            sums.Clear();
            return;
        }

        if (highest - lowest + SignificandBits > LargestExponent)
        {
            // The products differ too much in size for a dot product. Real data do not reach this.
            for (var i = 0; i < sums.Length; i++)
            {
                sums[i] = MultiplyRows(column, first + i, cancellationToken);
            }

            return;
        }

        var parts = ArrayPool<long>.Shared.Rent(checked(2 * _rows));
        var partExponents = ArrayPool<short>.Shared.Rent(checked(2 * _rows));
        try
        {
            var high = parts.AsSpan(0, _rows);
            var low = parts.AsSpan(_rows, _rows);
            var highExponents = partExponents.AsSpan(0, _rows);
            var lowExponents = partExponents.AsSpan(_rows, _rows);
            for (var i = 0; i < _rows; i++)
            {
                // The shift rounds down, so the low part is never negative.
                var product = Math.BigMul(weights[i], values[i]);
                high[i] = (long)(product >> SignificandBits);
                low[i] = unchecked((long)product) & ((1L << SignificandBits) - 1);
                var exponent = values[i] == 0 ? 0 : weightExponents[i] + valueExponents[i] - lowest;
                highExponents[i] = (short)(exponent + SignificandBits);
                lowExponents[i] = (short)exponent;
            }

            for (var i = 0; i < sums.Length; i++)
            {
                var right = Significands(first + i);
                var rightExponents = Exponents(first + i);
                var sum = ExactDotProduct.Compute(high, highExponents, right, rightExponents, cancellationToken);
                sum.Add(ExactDotProduct.Compute(low, lowExponents, right, rightExponents, cancellationToken));
                sum.Multiply(1, lowest - UnitExponent);
                sums[i] = sum;
            }
        }
        finally
        {
            ArrayPool<long>.Shared.Return(parts);
            ArrayPool<short>.Shared.Return(partExponents);
        }
    }

    private ExactProductSum MultiplyRows(int left, int right, CancellationToken cancellationToken)
    {
        var sum = new ExactProductSum();
        for (var i = 0; i < _rows; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var product = (BigInteger)Math.BigMul(Significands(-1)[i], Significands(left)[i]) * Significands(right)[i];
            sum.Add(ExactProductSum.FromFixedPoint(product,
                3 * UnitExponent - Exponents(-1)[i] - Exponents(left)[i] - Exponents(right)[i]));
        }

        return sum;
    }

    public void Dispose()
    {
        ArrayPool<long>.Shared.Return(_significands);
        ArrayPool<short>.Shared.Return(_exponents);
    }
}
