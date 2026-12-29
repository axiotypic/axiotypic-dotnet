// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class NaReductionTests
{
    [Fact]
    public void FloatingResults_UseTheUnderlyingValuesAndPropagateMissingInputs()
    {
        CheckReductions(NaInt<sbyte>.Na);
        CheckReductions(NaInt<byte>.Na);
        CheckReductions(NaInt<short>.Na);
        CheckReductions(NaInt<ushort>.Na);
        CheckReductions(NaInt<int>.Na);
        CheckReductions(NaInt<uint>.Na);
        CheckReductions(NaInt<long>.Na);
        CheckReductions(NaInt<ulong>.Na);
        CheckReductions(NaInt<Int128>.Na);
        CheckReductions(NaInt<UInt128>.Na);
        CheckReductions(NaInt<nint>.Na);
        CheckReductions(NaInt<nuint>.Na);
        CheckReductions(NaInt<DateTime64>.Na);
        CheckReductions(NaFloat<Half>.Na);
        CheckReductions(NaFloat<float>.Na);
        CheckReductions(NaFloat<double>.Na);
    }

    private static void CheckReductions<T>(T missing) where T : struct, INumberBase<T>
    {
        T[] values = [T.One, T.CreateChecked(4), T.CreateChecked(7)];
        var center = T.CreateChecked(2);
        Assert.Equal(12.0, Stats.SumChecked<T, double>(values));
        Assert.Equal(4.0, Sequence.Mean<T, double>(values));
        Assert.Equal(9.0, Stats.Variance<T, double>(values));
        if (Series<T>.IsSupported)
        {
            Assert.Equal(9.0, Series.Create(values).Variance<T, double>());
        }

        Assert.Equal(6.0, Stats.PopulationVariance<T, double>(values));
        Assert.Equal(15.0, Stats.Variance<T, double>(values, center));
        Assert.Equal(3.0, Stats.StandardDeviation<T, double>(values));
        Assert.True(double.IsNaN(Stats.Variance<T, double>(values, missing)));

        for (var i = 0; i < values.Length; i++)
        {
            var previous = values[i];
            values[i] = missing;
            Assert.True(double.IsNaN(Stats.SumChecked<T, double>(values)));
            Assert.True(Stats.SumChecked<T, NaFloat<Half>>(values).IsNa);
            Assert.True(Stats.Mean<T, NaFloat<double>>(values).IsNa);
            Assert.True(float.IsNaN(Stats.Variance<T, float>(values)));
            Assert.True(Stats.PopulationVariance<T, NaFloat<float>>(values, center).IsNa);
            Assert.True(double.IsNaN(Stats.StandardDeviation<T, double>(values)));
            Assert.True(Half.IsNaN(Stats.PopulationStandardDeviation<T, Half>(values)));
            values[i] = previous;
        }
    }

    [Fact]
    public void Int32SumToDouble_WidensBeforeAddingAndIncludesEveryTailLength()
    {
        var values = new NaInt<int>[(3 * Vector<int>.Count) + 2];
        values[0] = values[^1] = NaInt<int>.Na;
        double expected = 0;
        Assert.Equal(0.0, Stats.SumChecked<NaInt<int>, double>([]));

        for (var length = 1; length < values.Length - 1; length++)
        {
            var value = length % 3 == 0 ? int.MinValue : int.MaxValue - 1;
            values[length] = value;
            expected += value;

            var slice = values.AsSpan(1, length);
            Assert.Equal(expected, Stats.SumChecked<NaInt<int>, double>(slice));
            Assert.Equal(expected, (double)Stats.SumChecked<NaInt<int>, NaFloat<double>>(slice));
            Assert.Equal(expected / length, Stats.Mean<NaInt<int>, double>(slice));

            slice[^1] = NaInt<int>.Na;
            Assert.True(double.IsNaN(Stats.Mean<NaInt<int>, double>(slice)));
            slice[^1] = value;
        }
    }

    [Fact]
    public void Int32SumToDouble_TreatsTheRawMaximumAsData()
    {
        var values = new int[Vector<int>.Count + 1];
        Array.Fill(values, int.MaxValue);
        Assert.Equal((double)int.MaxValue * values.Length, Stats.SumChecked<int, double>(values));
        Assert.Equal((double)int.MaxValue, Stats.Mean<int, double>(values));
    }

    [Fact]
    public void Int32SumToDouble_AtAndBeyondTheExactRange_PreservesLeftToRightRounding()
    {
        const int length = 1 << 22;
        var values = new NaInt<int>[length + 2];
        values.AsSpan(0, length).Fill(int.MinValue);
        const double expected = -(1L << 53);
        Assert.Equal(expected, Stats.SumChecked<NaInt<int>, double>(values.AsSpan(0, length)));

        // After -2^53 each -1 rounds away separately. Combining the two would change the result.
        values[^2] = values[^1] = -1;
        Assert.Equal(expected, Stats.SumChecked<NaInt<int>, double>(values));
        Assert.Equal(expected / values.Length, Stats.Mean<NaInt<int>, double>(values));
    }

    [Fact]
    public void CheckedSum_ObservesSentinelAndRangeOverflowBeforeALaterMissingValue()
    {
        var max = NaInt<int>.MaxValue;
        var missing = NaInt<int>.Na;
        _ = Assert.Throws<OverflowException>(() => Stats.SumChecked<NaInt<int>>([max, 1, -1]));
        _ = Assert.Throws<OverflowException>(() => Stats.SumChecked<NaInt<int>>([max, 1, missing]));
        _ = Assert.Throws<OverflowException>(() => Stats.SumChecked<NaInt<int>>([max, 2, missing]));
        Assert.True(Stats.SumChecked<NaInt<int>>([missing, max, 2]).IsNa);
        // A different result type still has to check later conversions.
        _ = Assert.Throws<OverflowException>(() => Stats.SumChecked<NaInt<int>, NaInt<byte>>([missing, 300]));
        Assert.Equal((double)int.MaxValue, Stats.SumChecked<NaInt<int>, double>([max, 1]));
    }

    [Fact]
    public void Mean_WithAnIntegralOrDecimalResult_UsesCheckedArithmeticInThatType()
    {
        Assert.Equal(new NaInt<int>(1), Stats.Mean<NaInt<int>>([1, 2]));
        Assert.Equal(1.5m, Stats.Mean<NaInt<int>, decimal>([1, 2]));
        _ = Assert.Throws<OverflowException>(() => Stats.Mean<NaInt<int>>([NaInt<int>.MaxValue, 1]));
    }

    [Fact]
    public void NarrowSum_AccumulatesInTheRequestedPrecision()
    {
        NaInt<int>[] values = [1 << 24, 1, -(1 << 24)];
        Assert.Equal(0f, Stats.SumChecked<NaInt<int>, float>(values));
        Assert.Equal(0f, (float)Stats.SumChecked<NaInt<int>, NaFloat<float>>(values));
        Assert.Equal(1.0, Stats.SumChecked<NaInt<int>, double>(values));
    }

    [Fact]
    public void Variance_OfAdjacentLargeIntegers_KeepsDifferencesWithAndWithoutACenter()
    {
        const ulong origin = ulong.MaxValue - 3;
        NaInt<ulong>[] values = [origin, origin + 1, origin + 2];
        Assert.Equal(1.0, Stats.Variance<NaInt<ulong>, double>(values));
        Assert.Equal(2.5, Stats.Variance<NaInt<ulong>, double>(values, origin));
    }

    [Fact]
    public void NaFloat_PreservesOverflowScalingAndDetectsChangesToTheBackingArray()
    {
        NaFloat<double>[] values = [new(1e308), new(1e308)];
        Assert.Equal(1e308, (double)Stats.Mean<NaFloat<double>>(values));
        Assert.Equal(0.0, Stats.Variance<NaFloat<double>, double>(values));
        values[1] = NaFloat<double>.Na;
        Assert.True(Stats.SumChecked<NaFloat<double>>(values).IsNa);
        Assert.True(Stats.Mean<NaFloat<double>>(values).IsNa);
        values[1] = new(-1e308);
        Assert.Equal(0.0, (double)Stats.Mean<NaFloat<double>>(values));
        Assert.Equal(1e308, Stats.PopulationStandardDeviation<NaFloat<double>, double>(values));
    }
}
