// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>Arithmetic with pairs of doubles, against exact arithmetic with integers.</summary>
public sealed class DoubleDoubleTests
{
    // A double from 2^-200 up is an integer when it is multiplied by this power of two.
    private const int Scale = 300;
    private static readonly BigInteger One = BigInteger.One << Scale;

    [Fact]
    public void EachOperationKeeps30Digits()
    {
        var random = new Philox(20261229);
        for (var i = 0; i < 1000; i++)
        {
            var (left, right) = (Draw(random), Draw(random));
            var (first, second) = (Exact(left), Exact(right));
            Near(first + second, Exact(left + right), BigInteger.Abs(first) + BigInteger.Abs(second));
            Assert.Equal(left + (DoubleDouble)right.High, left.Add(right.High));
            var sum = left.Add(right.High, out var remainder);
            Assert.Equal(first + Exact(right.High), Exact(sum) + Exact(remainder));
            Assert.Equal(left + (DoubleDouble)(-left.High), left.Add(-left.High));
            Near(first - second, Exact(left - right), BigInteger.Abs(first) + BigInteger.Abs(second));
            Near(first * second, Exact(left * right) * One);
            Near(first * One, Exact(left / right) * second);

            var square = left.High < 0 ? -left : left;
            var root = Exact(DoubleDouble.Sqrt(square));
            Near(Exact(square) * One, root * root);
        }

        Assert.Equal(new DoubleDouble(0, 0), DoubleDouble.Sqrt(0));
    }

    [Fact]
    public void ALargeCountIsExact()
    {
        foreach (var count in new[] { 0, 1, (1L << 53) + 1, (1L << 60) + 3, 1234567890123456789, long.MaxValue })
            Assert.Equal(count * One, Exact(DoubleDouble.FromInt64(count)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(11)]
    public void ColumnsKeep30Digits(int rows)
    {
        // The columns start at different places in their vectors, and the last vector is not full.
        var random = new Philox(rows);
        var (columns, other) = (new DoubleDoubleColumns(rows, 3), new DoubleDoubleColumns(rows, 2));
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < 3; column++)
                columns[row, column] = Draw(random);
            other[row, 1] = Draw(random);
        }

        BigInteger sum = 0, size = 0;
        var factor = Draw(random);
        var before = Enumerable.Range(0, rows).Select(row => Exact(other[row, 1])).ToArray();
        for (var row = 0; row < rows; row++)
        {
            var product = Exact(columns[row, 2]) * before[row];
            sum += product;
            size += BigInteger.Abs(product);
        }

        Near(sum, Exact(DoubleDoubleColumns.Dot(columns, 2, other, 1)) * One, size);
        other.SubtractMultiple(1, factor, columns, 2);
        for (var row = 0; row < rows; row++)
        {
            var product = Exact(factor) * Exact(columns[row, 2]);
            Near((before[row] * One) - product, Exact(other[row, 1]) * One, BigInteger.Abs(before[row] * One) + BigInteger.Abs(product));
            Assert.Equal(default, other[row, 0]);
        }
    }

    // A number of either sign between 2^-20 and 2^20, with a second half of any sign.
    private static DoubleDouble Draw(Philox random)
    {
        var exponent = (int)(40 * random.NextDouble()) - 20;
        var high = Math.CopySign(Math.ScaleB(random.NextDouble() + 1, exponent), random.NextDouble() - 0.5);
        return new(high, (random.NextDouble() - 0.5) * (Math.BitIncrement(Math.Abs(high)) - Math.Abs(high)));
    }

    private static BigInteger Exact(DoubleDouble value) =>
        new BigInteger(Math.ScaleB(value.High, Scale)) + new BigInteger(Math.ScaleB(value.Low, Scale));

    // The limit is 2^-100, or 8e-31, of the size.
    private static void Near(BigInteger expected, BigInteger actual, BigInteger? size = null) =>
        Assert.InRange(BigInteger.Abs(actual - expected) << 100, 0, size ?? BigInteger.Abs(expected));
}
