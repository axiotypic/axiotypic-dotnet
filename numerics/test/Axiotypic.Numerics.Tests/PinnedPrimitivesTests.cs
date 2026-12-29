// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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
        AssertWrites((x, y, _, d) => PinnedPrimitives.Max(x, y, d),
            (x, y, _, d) => TensorPrimitives.Max(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Max(x, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Max(x, 1.7, d));
        AssertWrites((x, y, _, d) => PinnedPrimitives.Min(x, y, d),
            (x, y, _, d) => TensorPrimitives.Min(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Min(x, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Min(x, 1.7, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Clamp(x, 0.9, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Clamp(x, 0.9, 1.7, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.CopySign(x, -1.0, d),
            (x, _, _, d) => TensorPrimitives.CopySign(x, -1.0, d));

        // The signs of the second argument vary.
        AssertWrites((x, y, _, d) => PinnedPrimitives.CopySign(x, Signed(y), d),
            (x, y, _, d) => TensorPrimitives.CopySign(x, Signed(y), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Abs(Signed(x), d),
            (x, _, _, d) => TensorPrimitives.Abs(Signed(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Negate(x, d),
            (x, _, _, d) => TensorPrimitives.Negate(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.ScaleB(x, 5, d),
            (x, _, _, d) => TensorPrimitives.ScaleB(x, 5, d));
        AssertWrites((x, _, z, d) => PinnedPrimitives.MultiplyAddEstimate(x, 1.7, z, d),
            (x, _, z, d) => TensorPrimitives.MultiplyAddEstimate(x, 1.7, z, d));
        AssertWrites((x, y, _, d) => PinnedPrimitives.BitwiseOr(x, y, d),
            (x, y, _, d) => TensorPrimitives.BitwiseOr(x, y, d));
    }

    [Fact]
    public void RoundingFunctions_MatchTensorPrimitives()
    {
        AssertWrites((x, _, _, d) => PinnedPrimitives.Floor(Signed(x), d),
            (x, _, _, d) => TensorPrimitives.Floor(Signed(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Ceiling(Signed(x), d),
            (x, _, _, d) => TensorPrimitives.Ceiling(Signed(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Round(Signed(x), d),
            (x, _, _, d) => TensorPrimitives.Round(Signed(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Truncate(Signed(x), d),
            (x, _, _, d) => TensorPrimitives.Truncate(Signed(x), d));
    }

    [Fact]
    public void PowersAndLogarithms_MatchTensorPrimitives()
    {
        AssertWrites((x, _, _, d) => PinnedPrimitives.Sqrt(x, d),
            (x, _, _, d) => TensorPrimitives.Sqrt(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Cbrt(x, d),
            (x, _, _, d) => TensorPrimitives.Cbrt(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Log(x, d),
            (x, _, _, d) => TensorPrimitives.Log(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Log2(x, d),
            (x, _, _, d) => TensorPrimitives.Log2(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Log10(x, d),
            (x, _, _, d) => TensorPrimitives.Log10(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Exp(x, d),
            (x, _, _, d) => TensorPrimitives.Exp(x, d));
        AssertWrites((x, y, _, d) => PinnedPrimitives.Pow(x, y, d),
            (x, y, _, d) => TensorPrimitives.Pow(x, y, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Pow(x, 1.7, d),
            (x, _, _, d) => TensorPrimitives.Pow(x, 1.7, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Sigmoid(x, d),
            (x, _, _, d) => TensorPrimitives.Sigmoid(x, d), shortest: 1);
    }

    [Fact]
    public void TrigonometricFunctions_MatchTensorPrimitives()
    {
        AssertWrites((x, _, _, d) => PinnedPrimitives.Sin(x, d),
            (x, _, _, d) => TensorPrimitives.Sin(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Cos(x, d),
            (x, _, _, d) => TensorPrimitives.Cos(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Tan(x, d),
            (x, _, _, d) => TensorPrimitives.Tan(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Atan(x, d),
            (x, _, _, d) => TensorPrimitives.Atan(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Asinh(x, d),
            (x, _, _, d) => TensorPrimitives.Asinh(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.DegreesToRadians(x, d),
            (x, _, _, d) => TensorPrimitives.DegreesToRadians(x, d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.RadiansToDegrees(x, d),
            (x, _, _, d) => TensorPrimitives.RadiansToDegrees(x, d));

        // These are defined only up to one, or only from one.
        AssertWrites((x, _, _, d) => PinnedPrimitives.Asin(Fractions(x), d),
            (x, _, _, d) => TensorPrimitives.Asin(Fractions(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Acos(Fractions(x), d),
            (x, _, _, d) => TensorPrimitives.Acos(Fractions(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Atanh(Fractions(x), d),
            (x, _, _, d) => TensorPrimitives.Atanh(Fractions(x), d));
        AssertWrites((x, _, _, d) => PinnedPrimitives.Acosh(AboveOne(x), d),
            (x, _, _, d) => TensorPrimitives.Acosh(AboveOne(x), d));
    }

    [Fact]
    public void Sign_MatchesTensorPrimitives()
    {
        for (var length = 0; length <= LongestLength; length++)
        {
            var x = Signed(Values(length, 1));
            var (expected, actual) = (new int[length], new int[length]);
            TensorPrimitives.Sign<double>(x, expected);
            PinnedPrimitives.Sign<double>(x, actual);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void Conversions_MatchTensorPrimitives()
    {
        for (var length = 0; length <= LongestLength; length++)
        {
            var x = Values(length, 1);
            var (expected, actual) = (new float[length], new float[length]);
            TensorPrimitives.ConvertChecked<double, float>(x, expected);
            PinnedPrimitives.ConvertChecked<double, float>(x, actual);
            Assert.Equal(expected, actual);

            // Some of these are too large for an int.
            var large = Array.ConvertAll(x, value => value * 1e9);
            var (limited, result) = (new int[length], new int[length]);
            TensorPrimitives.ConvertSaturating<double, int>(large, limited);
            PinnedPrimitives.ConvertSaturating<double, int>(large, result);
            Assert.Equal(limited, result);
        }
    }

    // Elements of other sizes, with and without vectors.
    [Fact]
    public void OtherElementTypes_MatchTensorPrimitives()
    {
        AssertElements<float>();
        AssertElements<Half>();
        AssertElements<decimal>();
        AssertElements<NaFloat<double>>();
    }

    [Fact]
    public void Reductions_MatchTensorPrimitives()
    {
        AssertReturns((x, y) => PinnedPrimitives.Dot(x, y), (x, y) => TensorPrimitives.Dot(x, y));
        AssertReturns((x, _) => PinnedPrimitives.Norm(x), (x, _) => TensorPrimitives.Norm(x));
        AssertReturns((x, _) => PinnedPrimitives.Sum(x), (x, _) => TensorPrimitives.Sum(x));
        AssertReturns((x, _) => PinnedPrimitives.SumOfMagnitudes(x), (x, _) => TensorPrimitives.SumOfMagnitudes(x));
        AssertReturns((x, _) => PinnedPrimitives.SumOfSquares(x), (x, _) => TensorPrimitives.SumOfSquares(x));
    }

    private static void AssertElements<T>()
        where T : struct, INumber<T>
    {
        for (var length = 0; length <= LongestLength; length++)
        {
            var x = Array.ConvertAll(Values(length, 1), T.CreateChecked);
            var y = Array.ConvertAll(Values(length, 2), T.CreateChecked);
            var (expected, actual) = (new T[length], new T[length]);
            TensorPrimitives.Multiply<T>(x, y, expected);
            PinnedPrimitives.Multiply<T>(x, y, actual);
            Assert.Equal(expected, actual);
            Assert.Equal(TensorPrimitives.Dot<T>(x, y), PinnedPrimitives.Dot<T>(x, y));
        }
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

    private static double[] Signed(ReadOnlySpan<double> values)
    {
        var result = values.ToArray();
        for (var i = 0; i < result.Length; i += 3)
        {
            result[i] = -result[i];
        }

        return result;
    }

    private static double[] Fractions(ReadOnlySpan<double> values) => Array.ConvertAll(values.ToArray(), value => value / 4);

    private static double[] AboveOne(ReadOnlySpan<double> values) => Array.ConvertAll(values.ToArray(), value => value + 1);
}
