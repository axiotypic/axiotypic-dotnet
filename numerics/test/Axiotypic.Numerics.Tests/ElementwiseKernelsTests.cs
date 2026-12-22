// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Series arithmetic on <see cref="NaFloat{T}"/> runs the TensorPrimitives kernel on the wrapped values.
/// It must give exactly what the element operators give, including signed zeros, infinities and NA.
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
