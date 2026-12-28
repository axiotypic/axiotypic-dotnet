// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>Each function must give the bits that <see cref="TensorPrimitives"/> gives for the same data.</summary>
public sealed class PinnedPrimitivesTests
{
    // Covers no values, a scalar loop, whole vectors and every length of the tail, for vectors of up to 512 bits.
    private const int LongestLength = 150;

    private delegate void Writer(ReadOnlySpan<double> x, ReadOnlySpan<double> y, ReadOnlySpan<double> z,
        Span<double> destination);

    private delegate double Reducer(ReadOnlySpan<double> x, ReadOnlySpan<double> y);

    [Fact]
    public void Add_MatchesTensorPrimitives()
    {
        AssertWrites((x, y, _, d) => PinnedPrimitives.Add(x, y, d), (x, y, _, d) => TensorPrimitives.Add(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Add(x, 1.7, d), (x, _, _, d) => TensorPrimitives.Add(x, 1.7, d));
    }

    [Fact]
    public void Subtract_MatchesTensorPrimitives()
    {
        AssertWrites((x, y, _, d) => PinnedPrimitives.Subtract(x, y, d),
            (x, y, _, d) => TensorPrimitives.Subtract(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Subtract(x, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Subtract(x, 1.7, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Subtract(1.7, x, d),
            (x, _, _, d) => TensorPrimitives.Subtract(1.7, x, d));
    }

    [Fact]
    public void Multiply_MatchesTensorPrimitives()
    {
        AssertWrites((x, y, _, d) => PinnedPrimitives.Multiply(x, y, d),
            (x, y, _, d) => TensorPrimitives.Multiply(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Multiply(x, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Multiply(x, 1.7, d));
    }

    [Fact]
    public void Divide_MatchesTensorPrimitives()
    {
        AssertWrites((x, y, _, d) => PinnedPrimitives.Divide(x, y, d),
            (x, y, _, d) => TensorPrimitives.Divide(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Divide(x, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Divide(x, 1.7, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Divide(1.7, x, d),
            (x, _, _, d) => TensorPrimitives.Divide(1.7, x, d));
    }

    [Fact]
    public void MultiplyAdd_MatchesTensorPrimitives()
    {
        AssertWrites((x, y, z, d) => PinnedPrimitives.MultiplyAdd(x, y, z, d),
            (x, y, z, d) => TensorPrimitives.MultiplyAdd(x, y, z, d));
        AssertWrites((x, _, z, d) => PinnedPrimitives.MultiplyAdd(x, 1.7, z, d),
            (x, _, z, d) => TensorPrimitives.MultiplyAdd(x, 1.7, z, d));
        AssertWrites((x, _, z, d) => PinnedPrimitives.FusedMultiplyAdd(x, 1.7, z, d),
            (x, _, z, d) => TensorPrimitives.FusedMultiplyAdd(x, 1.7, z, d));
    }

    [Fact]
    public void ElementwiseFunctions_MatchTensorPrimitives()
    {
        AssertWrites((x, y, _, d) => PinnedPrimitives.Max(x, y, d), (x, y, _, d) => TensorPrimitives.Max(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Min(x, 1.7, d), (x, _, _, d) => TensorPrimitives.Min(x, 1.7, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.CopySign(x, -1.0, d),
            (x, _, _, d) => TensorPrimitives.CopySign(x, -1.0, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Negate(x, d), (x, _, _, d) => TensorPrimitives.Negate(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Sqrt(x, d), (x, _, _, d) => TensorPrimitives.Sqrt(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Log(x, d), (x, _, _, d) => TensorPrimitives.Log(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Exp(x, d), (x, _, _, d) => TensorPrimitives.Exp(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Sigmoid(x, d),
            (x, _, _, d) => TensorPrimitives.Sigmoid(x, d), shortest: 1);
    }

    [Fact]
    public void Reductions_MatchTensorPrimitives()
    {
        AssertReturns((x, y) => PinnedPrimitives.Dot(x, y), (x, y) => TensorPrimitives.Dot(x, y));
        AssertReturns((x, _) => PinnedPrimitives.Sum(x), (x, _) => TensorPrimitives.Sum(x));
        AssertReturns((x, _) => PinnedPrimitives.SumOfMagnitudes(x), (x, _) => TensorPrimitives.SumOfMagnitudes(x));
        AssertReturns((x, _) => PinnedPrimitives.SumOfSquares(x), (x, _) => TensorPrimitives.SumOfSquares(x));
    }

    private static void AssertWrites(Writer pinned, Writer direct, int shortest = 0)
    {
        for (var length = shortest; length <= LongestLength; length++)
        {
            var (x, y, z) = (Values(length, 1), Values(length, 2), Values(length, 3));

            // One more element than the input, to show that it stays as it was.
            var expected = new double[length + 1];
            var actual = new double[length + 1];
            expected[length] = actual[length] = -7;
            direct(x, y, z, expected);
            pinned(x, y, z, actual);
            Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));
        }
    }

    private static void AssertReturns(Reducer pinned, Reducer direct)
    {
        for (var length = 0; length <= LongestLength; length++)
        {
            var (x, y) = (Values(length, 1), Values(length, 2));
            Assert.Equal(BitConverter.DoubleToInt64Bits(direct(x, y)), BitConverter.DoubleToInt64Bits(pinned(x, y)));
        }
    }

    // Positive, so that the square root and the logarithm are numbers, and on both sides of 1.7. Multiples of the golden
    // ratio have fractional parts that spread out and do not repeat.
    private static double[] Values(int length, int seed)
        => [.. Enumerable.Range(1, length).Select(i => 0.1 + (3 * (i * seed * 0.6180339887498949 % 1)))];
}
