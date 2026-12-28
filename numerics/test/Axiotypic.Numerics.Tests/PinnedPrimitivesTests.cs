// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>Each function must give the values that <see cref="TensorPrimitives"/> gives for the same data.</summary>
public sealed class PinnedPrimitivesTests
{
    // Covers no values, a scalar loop, whole vectors and most lengths of the tail, for vectors of up to 512 bits.
    private const int LongestLength = 150;

    private delegate void Writer<T, TResult>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, ReadOnlySpan<T> z,
        Span<TResult> destination);

    private delegate T Reducer<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y);

    [Fact]
    public void Arithmetic_MatchesTensorPrimitives()
    {
        AssertArithmetic<double>();
        AssertArithmetic<float>();
        AssertArithmetic<int>();
        AssertArithmetic<NaFloat<double>>();
    }

    [Fact]
    public void Functions_MatchTensorPrimitives()
    {
        AssertFunctions<double>();
        AssertFunctions<float>();
        AssertFunctions<Half>();
    }

    [Fact]
    public void Reductions_MatchTensorPrimitives()
    {
        AssertReductions<double>();
        AssertReductions<float>();
        AssertReductions<Half>();
    }

    [Fact]
    public void Conversions_MatchTensorPrimitives()
    {
        AssertWrites<int, double>((x, _, _, d) => PinnedPrimitives.ConvertChecked(x, d),
            (x, _, _, d) => TensorPrimitives.ConvertChecked(x, d));
        AssertWrites<double, float>((x, _, _, d) => PinnedPrimitives.ConvertSaturating(x, d),
            (x, _, _, d) => TensorPrimitives.ConvertSaturating(x, d));
    }

    [Fact]
    public void Functions_AcceptEmptySpans()
    {
        PinnedPrimitives.Add<double>([], [], []);
        PinnedPrimitives.Exp<double>([], []);
        Assert.Equal(0.0, PinnedPrimitives.Sum<double>([]));
    }

    private static void AssertArithmetic<T>()
        where T : struct, INumber<T>
    {
        var two = T.CreateChecked(2);
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Add(x, y, d),
            (x, y, _, d) => TensorPrimitives.Add(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Add(x, two, d),
            (x, _, _, d) => TensorPrimitives.Add(x, two, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Subtract(x, y, d),
            (x, y, _, d) => TensorPrimitives.Subtract(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Subtract(x, two, d),
            (x, _, _, d) => TensorPrimitives.Subtract(x, two, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Subtract(two, x, d),
            (x, _, _, d) => TensorPrimitives.Subtract(two, x, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Multiply(x, y, d),
            (x, y, _, d) => TensorPrimitives.Multiply(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Multiply(x, two, d),
            (x, _, _, d) => TensorPrimitives.Multiply(x, two, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Divide(x, y, d),
            (x, y, _, d) => TensorPrimitives.Divide(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Divide(x, two, d),
            (x, _, _, d) => TensorPrimitives.Divide(x, two, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Divide(two, x, d),
            (x, _, _, d) => TensorPrimitives.Divide(two, x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Negate(x, d),
            (x, _, _, d) => TensorPrimitives.Negate(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Abs(x, d), (x, _, _, d) => TensorPrimitives.Abs(x, d));
        AssertWrites<T, int>((x, _, _, d) => PinnedPrimitives.Sign(x, d), (x, _, _, d) => TensorPrimitives.Sign(x, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.CopySign(x, y, d),
            (x, y, _, d) => TensorPrimitives.CopySign(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.CopySign(x, two, d),
            (x, _, _, d) => TensorPrimitives.CopySign(x, two, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Max(x, y, d),
            (x, y, _, d) => TensorPrimitives.Max(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Max(x, two, d),
            (x, _, _, d) => TensorPrimitives.Max(x, two, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Min(x, y, d),
            (x, y, _, d) => TensorPrimitives.Min(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Min(x, two, d),
            (x, _, _, d) => TensorPrimitives.Min(x, two, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Clamp(x, T.One, two, d),
            (x, _, _, d) => TensorPrimitives.Clamp(x, T.One, two, d));
        AssertWrites<T, T>((x, y, z, d) => PinnedPrimitives.MultiplyAdd(x, y, z, d),
            (x, y, z, d) => TensorPrimitives.MultiplyAdd(x, y, z, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.MultiplyAdd(x, two, y, d),
            (x, y, _, d) => TensorPrimitives.MultiplyAdd(x, two, y, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.MultiplyAddEstimate(x, two, y, d),
            (x, y, _, d) => TensorPrimitives.MultiplyAddEstimate(x, two, y, d));
    }

    private static void AssertFunctions<T>()
        where T : struct, IFloatingPointIeee754<T>
    {
        var two = T.CreateChecked(2);
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.FusedMultiplyAdd(x, two, y, d),
            (x, y, _, d) => TensorPrimitives.FusedMultiplyAdd(x, two, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Sqrt(x, d), (x, _, _, d) => TensorPrimitives.Sqrt(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Cbrt(x, d), (x, _, _, d) => TensorPrimitives.Cbrt(x, d));
        AssertWrites<T, T>((x, y, _, d) => PinnedPrimitives.Pow(x, y, d),
            (x, y, _, d) => TensorPrimitives.Pow(x, y, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Pow(x, two, d),
            (x, _, _, d) => TensorPrimitives.Pow(x, two, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Exp(x, d), (x, _, _, d) => TensorPrimitives.Exp(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Sigmoid(x, d),
            (x, _, _, d) => TensorPrimitives.Sigmoid(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Log(x, d), (x, _, _, d) => TensorPrimitives.Log(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Log2(x, d), (x, _, _, d) => TensorPrimitives.Log2(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Log10(x, d), (x, _, _, d) => TensorPrimitives.Log10(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.ScaleB(x, 3, d),
            (x, _, _, d) => TensorPrimitives.ScaleB(x, 3, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Round(x, d), (x, _, _, d) => TensorPrimitives.Round(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Floor(x, d), (x, _, _, d) => TensorPrimitives.Floor(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Ceiling(x, d),
            (x, _, _, d) => TensorPrimitives.Ceiling(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Truncate(x, d),
            (x, _, _, d) => TensorPrimitives.Truncate(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Sin(x, d), (x, _, _, d) => TensorPrimitives.Sin(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Cos(x, d), (x, _, _, d) => TensorPrimitives.Cos(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Tan(x, d), (x, _, _, d) => TensorPrimitives.Tan(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Asin(x, d), (x, _, _, d) => TensorPrimitives.Asin(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Acos(x, d), (x, _, _, d) => TensorPrimitives.Acos(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Atan(x, d), (x, _, _, d) => TensorPrimitives.Atan(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Asinh(x, d), (x, _, _, d) => TensorPrimitives.Asinh(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Acosh(x, d), (x, _, _, d) => TensorPrimitives.Acosh(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.Atanh(x, d), (x, _, _, d) => TensorPrimitives.Atanh(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.DegreesToRadians(x, d),
            (x, _, _, d) => TensorPrimitives.DegreesToRadians(x, d));
        AssertWrites<T, T>((x, _, _, d) => PinnedPrimitives.RadiansToDegrees(x, d),
            (x, _, _, d) => TensorPrimitives.RadiansToDegrees(x, d));
    }

    private static void AssertReductions<T>()
        where T : struct, IFloatingPointIeee754<T>
    {
        AssertReturns<T>((x, y) => PinnedPrimitives.Dot(x, y), (x, y) => TensorPrimitives.Dot(x, y));
        AssertReturns<T>((x, _) => PinnedPrimitives.Sum(x), (x, _) => TensorPrimitives.Sum(x));
        AssertReturns<T>((x, _) => PinnedPrimitives.SumOfMagnitudes(x), (x, _) => TensorPrimitives.SumOfMagnitudes(x));
        AssertReturns<T>((x, _) => PinnedPrimitives.SumOfSquares(x), (x, _) => TensorPrimitives.SumOfSquares(x));
        AssertReturns<T>((x, _) => PinnedPrimitives.Norm(x), (x, _) => TensorPrimitives.Norm(x));
    }

    private static void AssertWrites<T, TResult>(Writer<T, TResult> pinned, Writer<T, TResult> direct)
        where T : INumber<T>
        where TResult : INumber<TResult>
    {
        for (var length = 1; length <= LongestLength; length++)
        {
            var (x, y, z) = (Values<T>(length, 1), Values<T>(length, 2), Values<T>(length, 3));

            // One more element than the input, to show that it stays as it was.
            var expected = new TResult[length + 1];
            var actual = new TResult[length + 1];
            expected[length] = actual[length] = TResult.CreateChecked(7);
            direct(x, y, z, expected);
            pinned(x, y, z, actual);
            Assert.Equal(expected, actual);
        }
    }

    private static void AssertReturns<T>(Reducer<T> pinned, Reducer<T> direct)
        where T : INumber<T>
    {
        for (var length = 0; length <= LongestLength; length++)
        {
            var (x, y) = (Values<T>(length, 1), Values<T>(length, 2));
            Assert.Equal(direct(x, y), pinned(x, y));
        }
    }

    // Positive, so that the logarithm is a number, and no integer is zero. Multiples of the golden ratio have fractional
    // parts that spread out and do not repeat.
    private static T[] Values<T>(int length, int seed)
        where T : INumber<T>
        => [.. Enumerable.Range(1, length).Select(i => T.CreateChecked(1 + (3 * (i * seed * 0.6180339887498949 % 1))))];
}
