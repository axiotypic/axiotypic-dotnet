// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Numerics;

/// <summary>
/// Series comparisons and span equality compare several elements at a time for primitive and
/// <see cref="NaFloat{T}"/> elements. They must give exactly what the element operators give, including NaN,
/// NA, signed zeros, infinities and integer extremes, in vector blocks and in the scalar tail.
/// </summary>
public sealed class ComparisonKernelsTests
{
    // Lengths on both sides of each vector block, which holds 16 or 32 elements.
    public static TheoryData<int> Lengths => [0, 1, 7, 15, 16, 17, 31, 32, 33, 63, 64, 65, 97];

    [Theory]
    [MemberData(nameof(Lengths))]
    public void FloatingPointComparisons_MatchTheElementOperators(int length)
    {
        double[] specials =
        [
            double.NaN, 0.0, -0.0, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon,
            -double.Epsilon, double.MaxValue, double.MinValue, 1, -1, 2.5,
        ];

        AssertMatchesOperators(length, specials, static v => v);
        AssertMatchesOperators(length, specials, static v => (float)v);
        AssertMatchesOperators(length, specials, static v => new NaFloat<double>(v));
        AssertMatchesOperators(length, specials, static v => new NaFloat<float>((float)v));
        AssertMatchesOperators(length, specials, static v => (Half)v);
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void IntegerComparisons_MatchTheElementOperators(int length)
    {
        long[] specials = [long.MinValue, long.MaxValue, 0, 1, -1, 2, int.MinValue, int.MaxValue, 255, 128, -129];

        AssertMatchesOperators(length, specials, static v => v);
        AssertMatchesOperators(length, specials, static v => unchecked((ulong)v));
        AssertMatchesOperators(length, specials, static v => unchecked((int)v));
        AssertMatchesOperators(length, specials, static v => unchecked((uint)v));
        AssertMatchesOperators(length, specials, static v => unchecked((short)v));
        AssertMatchesOperators(length, specials, static v => unchecked((ushort)v));
        AssertMatchesOperators(length, specials, static v => unchecked((sbyte)v));
        AssertMatchesOperators(length, specials, static v => unchecked((byte)v));
        AssertMatchesOperators(length, specials, static v => (decimal)v);
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void NativeIntegerSpanEquality_MatchesTheElementOperators(int length)
    {
        // A series cannot hold native integers.
        long[] specials = [long.MinValue, long.MaxValue, 0, 1, -1, 2, int.MinValue, int.MaxValue];

        AssertSpanEqualityMatchesOperators(length, specials, static v => unchecked((nint)v));
        AssertSpanEqualityMatchesOperators(length, specials, static v => unchecked((nuint)v));
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void NaIntComparisons_KeepTheirNaRules(int length)
    {
        AssertNaRules<int>(length);
        AssertNaRules<long>(length);
        AssertNaRules<short>(length);

        static void AssertNaRules<T>(int length)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            NaInt<T>[] specials =
                [NaInt<T>.Na, T.Zero, T.One, -T.One, T.MinValue, NaInt<T>.MaxValue, T.CreateTruncating(300)];
            AssertMatchesOperators(length, specials, static v => v);
        }
    }

    [Fact]
    public void EqualsAllAndEqualsAny_StopAtEveryPosition()
    {
        for (var length = 1; length <= 70; length++)
        {
            var x = new double[length];
            for (var i = 0; i < length; i++)
            {
                x[i] = i - 0.5;
            }

            Assert.True(SpanPrimitives.EqualsAll<double>(x, (double[])x.Clone()));
            Assert.False(SpanPrimitives.EqualsAny<double>(x, double.NaN));
            for (var position = 0; position < length; position++)
            {
                var y = (double[])x.Clone();
                y[position] = double.NaN;
                Assert.False(SpanPrimitives.EqualsAll<double>(x, y), $"Length {length}, NaN at {position}.");

                var z = new double[length];
                z.AsSpan().Fill(double.NaN);
                z[position] = x[position];
                Assert.True(SpanPrimitives.EqualsAny<double>(x, z), $"Length {length}, match at {position}.");
                Assert.True(SpanPrimitives.EqualsAny<double>(x, x[position]), $"Length {length}, value at {position}.");

                var same = new double[length];
                same.AsSpan().Fill(-0.0);
                same[position] = 0.0;
                Assert.True(SpanPrimitives.EqualsAll<double>(same, 0.0), $"Length {length}, zeros.");
                same[position] = double.NaN;
                Assert.False(SpanPrimitives.EqualsAll<double>(same, 0.0), $"Length {length}, NaN at {position}.");
            }
        }
    }

    private static void AssertMatchesOperators<TSource, T>(int length, TSource[] specials, Func<TSource, T> convert)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        AssertSpanEqualityMatchesOperators(length, specials, convert);

        var (values, x, y) = CreateSamples(length, specials, convert);
        var left = Series.Create<T>(x);
        var right = Series.Create<T>(y);
        foreach (var scalar in values)
        {
            AssertElements(length, left.GreaterThan(scalar), i => x[i] > scalar);
            AssertElements(length, left.GreaterThanOrEqual(scalar), i => x[i] >= scalar);
            AssertElements(length, left.LessThan(scalar), i => x[i] < scalar);
            AssertElements(length, left.LessThanOrEqual(scalar), i => x[i] <= scalar);
            AssertElements(length, scalar.GreaterThan(left), i => scalar > x[i]);
            AssertElements(length, scalar.GreaterThanOrEqual(left), i => scalar >= x[i]);
            AssertElements(length, scalar.LessThan(left), i => scalar < x[i]);
            AssertElements(length, scalar.LessThanOrEqual(left), i => scalar <= x[i]);
            AssertElements(length, SeriesPrimitives.Equals(left, scalar), i => x[i] == scalar);
        }

        AssertElements(length, left.GreaterThan(right), i => x[i] > y[i]);
        AssertElements(length, left.GreaterThanOrEqual(right), i => x[i] >= y[i]);
        AssertElements(length, left.LessThan(right), i => x[i] < y[i]);
        AssertElements(length, left.LessThanOrEqual(right), i => x[i] <= y[i]);
        AssertElements(length, SeriesPrimitives.Equals(left, right), i => x[i] == y[i]);
        Assert.Equal(Enumerable.Range(0, length).All(i => x[i] == y[i]), left.EqualsAll(right));
        Assert.Equal(Enumerable.Range(0, length).Any(i => x[i] == y[i]), left.EqualsAny(right));
    }

    private static void AssertSpanEqualityMatchesOperators<TSource, T>(
        int length, TSource[] specials, Func<TSource, T> convert)
        where T : IEqualityOperators<T, T, bool>
    {
        var (values, x, y) = CreateSamples(length, specials, convert);
        var destination = new bool[length];
        foreach (var scalar in values)
        {
            SpanPrimitives.Equals<T>(x, scalar, destination);
            AssertElements(length, destination, i => x[i] == scalar);
            Assert.Equal(x.All(v => v == scalar), SpanPrimitives.EqualsAll<T>(x, scalar));
            Assert.Equal(x.Any(v => v == scalar), SpanPrimitives.EqualsAny<T>(x, scalar));

            var constant = Enumerable.Repeat(scalar, length).ToArray();
            Assert.Equal(constant.All(v => v == scalar), SpanPrimitives.EqualsAll<T>(constant, scalar));
            Assert.Equal(constant.All(v => v == scalar), SpanPrimitives.EqualsAll<T>(constant, constant));
        }

        SpanPrimitives.Equals<T>(x, y, destination);
        AssertElements(length, destination, i => x[i] == y[i]);
        Assert.Equal(Enumerable.Range(0, length).All(i => x[i] == y[i]), SpanPrimitives.EqualsAll<T>(x, y));
        Assert.Equal(Enumerable.Range(0, length).Any(i => x[i] == y[i]), SpanPrimitives.EqualsAny<T>(x, y));
    }

    private static (T[] Values, T[] X, T[] Y) CreateSamples<TSource, T>(
        int length, TSource[] specials, Func<TSource, T> convert)
    {
        var values = specials.Select(convert).ToArray();
        var x = new T[length];
        var y = new T[length];
        for (var i = 0; i < length; i++)
        {
            x[i] = values[i % values.Length];
            // Every third pair is equal, and the others cycle through the specials at a different rate.
            y[i] = i % 3 == 0 ? x[i] : values[(i * 5 / 2) % values.Length];
        }

        return (values, x, y);
    }

    private static void AssertElements(int length, IReadOnlyList<bool> actual, Func<int, bool> expected)
    {
        Assert.Equal(length, actual.Count);
        for (var i = 0; i < actual.Count; i++)
        {
            Assert.True(expected(i) == actual[i], $"Element {i} of {actual.Count}.");
        }
    }
}
