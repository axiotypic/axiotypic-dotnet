// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

namespace Axiotypic.Numerics;

/// <summary>
/// Series arithmetic and reductions on <see cref="NaFloat{T}"/> run the TensorPrimitives kernel on the wrapped
/// values, and so do the sums, extremes and additions of <see cref="NaInt{T}"/>. They must give exactly what the
/// element operators give, including signed zeros, infinities and NA. But a sum of <see cref="NaInt{T}"/> may pass
/// through the sentinel, where the <c>+</c> operator throws.
/// </summary>
public sealed class ElementwiseKernelsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(37)]
    public void NaFloatSeriesArithmetic_MatchesTheElementOperators(int length)
    {
        AssertMatchesOperators<double>(length);
        AssertMatchesOperators<float>(length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(37)]
    public void NaFloatSeriesReductions_MatchTheElementOperators(int length)
    {
        AssertReductions<double>(length);
        AssertReductions<float>(length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(37)]
    public void NaIntExtremes_MatchTheElementOperators(int length)
    {
        AssertExtremes<int>(length);
        AssertExtremes<long>(length);
        AssertExtremes<short>(length);

        static void AssertExtremes<T>(int length)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            // At -1, no element is missing. The ends are the smallest and largest values apart from NA.
            for (var missing = -1; missing < length; missing++)
            {
                var values = new NaInt<T>[length];

                for (var i = 0; i < length; i++)
                {
                    values[i] = T.CreateChecked((i * 7 % 23) - 11);
                }

                AssertExtremesOf(values, missing);
                values[length / 2] = T.MinValue;
                values[length / 3] = NaInt<T>.MaxValue;
                AssertExtremesOf(values, missing);
            }
        }

        static void AssertExtremesOf<T>(NaInt<T>[] values, int missing)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            values = [.. values];

            if (missing >= 0)
            {
                values[missing] = NaInt<T>.Na;
            }

            var largest = values.Aggregate(Largest);
            var smallest = values.Aggregate(Smallest);
            Assert.Equal(missing >= 0, largest.IsNa);
            Assert.Equal(missing >= 0, smallest.IsNa);
            Assert.Equal(largest, Series.Create(values).Max());
            Assert.Equal(smallest, Series.Create(values).Min());
            Assert.Equal(largest, Sequence.Max(values));
            Assert.Equal(smallest, Sequence.Min(values));
        }

        static TNumber Largest<TNumber>(TNumber x, TNumber y)
            where TNumber : INumber<TNumber> => TNumber.Max(x, y);

        static TNumber Smallest<TNumber>(TNumber x, TNumber y)
            where TNumber : INumber<TNumber> => TNumber.Min(x, y);
    }

    [Fact]
    public void NaIntSum_WrapsAndRefusesOnlyATotalEqualToTheSentinel()
    {
        Assert.Equal(2_147_483_642, (int)Series.Create<NaInt<int>>([2_147_483_646, 1, -5]).Sum());

        AssertSums<sbyte>();
        AssertSums<short>();
        AssertSums<int>();
        AssertSums<long>();
        AssertSums<Int128>();
        AssertSums<byte>();
        AssertSums<ushort>();
        AssertSums<uint>();
        AssertSums<ulong>();
        AssertSums<UInt128>();

        static void AssertSums<T>()
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            for (var length = 0; length <= 70; length++)
            {
                // The first two values add up to the sentinel, and later ones wrap the sum around several times.
                var values = new NaInt<T>[length];
                var total = BigInteger.Zero;

                for (var i = 0; i < length; i++)
                {
                    values[i] = i % 9 == 0 ? NaInt<T>.MaxValue : i % 9 == 5 ? T.MinValue : T.CreateChecked(i * i % 23);
                    total += BigInteger.CreateChecked((T)values[i]);
                }

                var wrapped = T.CreateTruncating(total);
                var series = Series.Create(values);

                if (wrapped == T.MaxValue)
                {
                    _ = Assert.Throws<OverflowException>(() => series.Sum());
                }
                else
                {
                    Assert.Equal(wrapped, (T)series.Sum());
                }

                for (var missing = 0; missing < length; missing++)
                {
                    NaInt<T>[] withNa = [.. values];
                    withNa[missing] = NaInt<T>.Na;
                    Assert.True(Series.Create(withNa).Sum().IsNa);
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(37)]
    public void NaIntAddition_MatchesTheElementOperator(int length)
    {
        AssertAddition<int>(length);
        AssertAddition<long>(length);
        AssertAddition<short>(length);

        static void AssertAddition<T>(int length)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            var x = new NaInt<T>[length];
            var y = new NaInt<T>[length];

            for (var i = 0; i < length; i++)
            {
                // Every fourth sum wraps around.
                x[i] = i % 5 == 1 ? NaInt<T>.Na : i % 4 == 0 ? NaInt<T>.MaxValue : T.CreateChecked(i - 17);
                y[i] = i % 7 == 2 ? NaInt<T>.Na : T.CreateChecked(i + 2);
            }

            var left = Series.Create(x);
            Assert.Equal(x.Zip(y, (a, b) => a + b), left.Add(Series.Create(y)).ToArray());

            // The largest value and 1 add up to the sentinel.
            for (var i = 0; i < length; i++)
            {
                var largest = new NaInt<T>[length];
                var ones = new NaInt<T>[length];
                largest[i] = NaInt<T>.MaxValue;
                ones[i] = T.One;
                _ = Assert.Throws<OverflowException>(() => Series.Create(largest).Add(Series.Create(ones)));
            }
        }
    }

    [Theory]
    [InlineData(new[] { 1.0, -1 }, 4)]
    [InlineData(new[] { 1, -0.5, -0.5, 0 }, 3)]
    [InlineData(new[] { 1, -0.5, -0.5, 0 }, 5)]
    public void Sum_ThatIsFinite_DoesNotDependOnTheOrderOfAddition(double[] pattern, int repeats)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        AssertSum(1e308);
        AssertSum(3e38f);

        void AssertSum<T>(T scale)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            T[] values = [.. Enumerable.Repeat(pattern, repeats).SelectMany(p => p).Select(v => T.CreateChecked(v) * scale)];
            NaFloat<T>[] wrapped = [.. values.Select(v => new NaFloat<T>(v))];

            Assert.Equal(T.Zero, Series.Create(values).Sum());
            Assert.Equal(NaFloat<T>.Zero, Series.Create(wrapped).Sum());

            values[^1] = T.PositiveInfinity;
            wrapped[^1] = NaFloat<T>.Na;
            Assert.Equal(T.PositiveInfinity, Series.Create(values).Sum());
            Assert.True(Series.Create(wrapped).Sum().IsNa);
        }
    }

    private static void AssertReductions<T>(int length)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        // Whole numbers have the same sum in any order.
        T[][] samples =
        [
            [.. Enumerable.Range(0, length).Select(i => T.CreateChecked((i * 7 % 23) - 11))],
            [.. Enumerable.Range(0, length).Select(i => i % 2 == 0 ? T.Zero : T.NegativeZero)],
            [.. Enumerable.Range(0, length).Select(i => i == length / 2 ? T.NegativeInfinity : T.CreateChecked(i))],
            [.. Enumerable.Range(0, length).Select(i => i == length - 1 ? T.PositiveInfinity : -T.CreateChecked(i))],
        ];

        foreach (var sample in samples)
        {
            // At -1, no element is missing.
            for (var missing = -1; missing < length; missing++)
            {
                var values = sample.Select((value, i) => i == missing ? NaFloat<T>.Na : new(value)).ToArray();
                var series = Series.Create(values);

                AssertSame(values.Aggregate(Largest), series.Max());
                AssertSame(values.Aggregate(Smallest), series.Min());
                AssertSame(values.Aggregate(Largest), Sequence.Max(values));
                AssertSame(values.Aggregate(Smallest), Sequence.Min(values));
                AssertSame(values.Aggregate((a, b) => a + b), series.Sum());

                NaFloat<T> low = T.CreateChecked(-3);
                NaFloat<T> high = T.NegativeZero;
                var clamped = series.Clamp(low, high);
                for (var i = 0; i < length; i++)
                {
                    AssertSame(Smallest(Largest(values[i], low), high), clamped[i]);
                }
            }
        }

        static NaFloat<T> Largest(NaFloat<T> x, NaFloat<T> y) => T.Max(x, y);
        static NaFloat<T> Smallest(NaFloat<T> x, NaFloat<T> y) => T.Min(x, y);

        static void AssertSame(NaFloat<T> expected, NaFloat<T> actual)
        {
            Assert.Equal(expected.IsNa, actual.IsNa);
            Assert.True(expected.IsNa || ((T)expected == (T)actual && T.IsNegative(expected) == T.IsNegative(actual)),
                $"{typeof(T).Name}: {actual}, not {expected}.");
        }
    }

    private static void AssertMatchesOperators<T>(int length)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T[] specials =
        [
            T.NaN, T.Zero, T.NegativeZero, T.PositiveInfinity, T.NegativeInfinity,
            T.Epsilon, T.MaxValue, T.MinValue, T.One,
        ];

        var x = new NaFloat<T>[length];
        var y = new NaFloat<T>[length];
        for (var i = 0; i < length; i++)
        {
            x[i] = i % 2 == 0 ? specials[i % specials.Length] : T.CreateChecked(i - 17) / T.CreateChecked(3);
            y[i] = i % 3 == 0 ? specials[(i / 3) % specials.Length] : T.CreateChecked(11 - i) / T.CreateChecked(7);
        }

        var left = Series.Create<NaFloat<T>>(x);
        var right = Series.Create<NaFloat<T>>(y);
        NaFloat<T> scalar = T.CreateChecked(-2.5);

        AssertElements(left.Add(right), i => x[i] + y[i]);
        AssertElements(left.Subtract(right), i => x[i] - y[i]);
        AssertElements(left.Multiply(right), i => x[i] * y[i]);
        AssertElements(left.Divide(right), i => x[i] / y[i]);
        AssertElements(left.Add(scalar), i => x[i] + scalar);
        AssertElements(left.Subtract(scalar), i => x[i] - scalar);
        AssertElements(left.Multiply(scalar), i => x[i] * scalar);
        AssertElements(left.Divide(scalar), i => x[i] / scalar);
        AssertElements(left.Add(NaFloat<T>.Na), _ => NaFloat<T>.Na);
        AssertElements(left.Negate(), i => -x[i]);
        AssertElements(left.Abs(), i => new NaFloat<T>(T.Abs(x[i])));

        void AssertElements(Series<NaFloat<T>> actual, Func<int, NaFloat<T>> expected)
        {
            Assert.Equal(length, actual.Length);
            for (var i = 0; i < length; i++)
            {
                T want = expected(i);
                T got = actual[i];
                if (T.IsNaN(want))
                {
                    Assert.True(actual[i].IsNa, $"{typeof(T).Name} element {i} is {got}, not NA.");
                }
                else
                {
                    Assert.True(want == got && T.IsNegative(want) == T.IsNegative(got),
                        $"{typeof(T).Name} element {i} is {got}, not {want}.");
                }
            }
        }
    }
}
