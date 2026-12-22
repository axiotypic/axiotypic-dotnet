// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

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
        var centre = T.CreateChecked(2);
        Assert.Equal(12.0, SpanPrimitives.SumChecked<T, double>(values));
        Assert.Equal(4.0, Sequence.Mean<T, double>(values));
        Assert.Equal(9.0, SpanPrimitives.Variance<T, double>(values));
        if (Series<T>.IsSupported)
        {
            Assert.Equal(9.0, Series.Create(values).Variance<T, double>());
        }

        Assert.Equal(6.0, SpanPrimitives.PopulationVariance<T, double>(values));
        Assert.Equal(15.0, SpanPrimitives.Variance<T, double>(values, centre));
        Assert.Equal(3.0, SpanPrimitives.StandardDeviation<T, double>(values));
        Assert.True(double.IsNaN(SpanPrimitives.Variance<T, double>(values, missing)));

        for (var i = 0; i < values.Length; i++)
        {
            var previous = values[i];
            values[i] = missing;
            Assert.True(double.IsNaN(SpanPrimitives.SumChecked<T, double>(values)));
            Assert.True(SpanPrimitives.SumChecked<T, NaFloat<Half>>(values).IsNa);
            Assert.True(SpanPrimitives.Mean<T, NaFloat<double>>(values).IsNa);
            Assert.True(float.IsNaN(SpanPrimitives.Variance<T, float>(values)));
            Assert.True(SpanPrimitives.PopulationVariance<T, NaFloat<float>>(values, centre).IsNa);
            Assert.True(double.IsNaN(SpanPrimitives.StandardDeviation<T, double>(values)));
            Assert.True(Half.IsNaN(SpanPrimitives.PopulationStandardDeviation<T, Half>(values)));
            values[i] = previous;
        }
    }

    [Fact]
    public void Int32SumToDouble_WidensBeforeAddingAndIncludesEveryTailLength()
    {
        var values = new NaInt<int>[(3 * Vector<int>.Count) + 2];
        values[0] = values[^1] = NaInt<int>.Na;
        double expected = 0;
        Assert.Equal(0.0, SpanPrimitives.SumChecked<NaInt<int>, double>([]));

        for (var length = 1; length < values.Length - 1; length++)
        {
            var value = length % 3 == 0 ? int.MinValue : int.MaxValue - 1;
            values[length] = value;
            expected += value;

            var slice = values.AsSpan(1, length);
            Assert.Equal(expected, SpanPrimitives.SumChecked<NaInt<int>, double>(slice));
            Assert.Equal(expected, (double)SpanPrimitives.SumChecked<NaInt<int>, NaFloat<double>>(slice));
            Assert.Equal(expected / length, SpanPrimitives.Mean<NaInt<int>, double>(slice));

            slice[^1] = NaInt<int>.Na;
            Assert.True(double.IsNaN(SpanPrimitives.Mean<NaInt<int>, double>(slice)));
            slice[^1] = value;
        }
    }

    [Fact]
    public void Int32SumToDouble_TreatsTheRawMaximumAsData()
    {
        var values = new int[Vector<int>.Count + 1];
        Array.Fill(values, int.MaxValue);
        Assert.Equal((double)int.MaxValue * values.Length, SpanPrimitives.SumChecked<int, double>(values));
        Assert.Equal((double)int.MaxValue, SpanPrimitives.Mean<int, double>(values));
    }

    [Fact]
    public void Int32SumToDouble_AtAndBeyondTheExactRange_PreservesLeftToRightRounding()
    {
        const int length = 1 << 22;
        var values = new NaInt<int>[length + 2];
        values.AsSpan(0, length).Fill(int.MinValue);
        const double expected = -(1L << 53);
        Assert.Equal(expected, SpanPrimitives.SumChecked<NaInt<int>, double>(values.AsSpan(0, length)));

        // After -2^53 each -1 rounds away separately. Combining the two would change the result.
        values[^2] = values[^1] = -1;
        Assert.Equal(expected, SpanPrimitives.SumChecked<NaInt<int>, double>(values));
        Assert.Equal(expected / values.Length, SpanPrimitives.Mean<NaInt<int>, double>(values));
    }

    [Fact]
    public void CheckedSum_ObservesSentinelAndRangeOverflowBeforeALaterMissingValue()
    {
        var max = NaInt<int>.MaxValue;
        var missing = NaInt<int>.Na;
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.SumChecked<NaInt<int>>([max, 1, -1]));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.SumChecked<NaInt<int>>([max, 1, missing]));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.SumChecked<NaInt<int>>([max, 2, missing]));
        Assert.True(SpanPrimitives.SumChecked<NaInt<int>>([missing, max, 2]).IsNa);
        // A different result type still has to check later conversions.
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.SumChecked<NaInt<int>, NaInt<byte>>([missing, 300]));
        Assert.Equal((double)int.MaxValue, SpanPrimitives.SumChecked<NaInt<int>, double>([max, 1]));
    }

    [Fact]
    public void Mean_WithAnIntegralOrDecimalResult_UsesCheckedArithmeticInThatType()
    {
        Assert.Equal(new NaInt<int>(1), SpanPrimitives.Mean<NaInt<int>>([1, 2]));
        Assert.Equal(1.5m, SpanPrimitives.Mean<NaInt<int>, decimal>([1, 2]));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Mean<NaInt<int>>([NaInt<int>.MaxValue, 1]));
    }

    [Fact]
    public void NarrowSum_AccumulatesInTheRequestedPrecision()
    {
        NaInt<int>[] values = [1 << 24, 1, -(1 << 24)];
        Assert.Equal(0f, SpanPrimitives.SumChecked<NaInt<int>, float>(values));
        Assert.Equal(0f, (float)SpanPrimitives.SumChecked<NaInt<int>, NaFloat<float>>(values));
        Assert.Equal(1.0, SpanPrimitives.SumChecked<NaInt<int>, double>(values));
    }

    [Fact]
    public void Variance_OfAdjacentLargeIntegers_KeepsDifferencesWithAndWithoutACentre()
    {
        const ulong origin = ulong.MaxValue - 3;
        NaInt<ulong>[] values = [origin, origin + 1, origin + 2];
        Assert.Equal(1.0, SpanPrimitives.Variance<NaInt<ulong>, double>(values));
        Assert.Equal(2.5, SpanPrimitives.Variance<NaInt<ulong>, double>(values, origin));
    }

    [Fact]
    public void NaFloat_PreservesOverflowScalingAndDetectsChangesToTheBackingArray()
    {
        NaFloat<double>[] values = [new(1e308), new(1e308)];
        Assert.Equal(1e308, (double)SpanPrimitives.Mean<NaFloat<double>>(values));
        Assert.Equal(0.0, SpanPrimitives.Variance<NaFloat<double>, double>(values));
        values[1] = NaFloat<double>.Na;
        Assert.True(SpanPrimitives.SumChecked<NaFloat<double>>(values).IsNa);
        Assert.True(SpanPrimitives.Mean<NaFloat<double>>(values).IsNa);
        values[1] = new(-1e308);
        Assert.Equal(0.0, (double)SpanPrimitives.Mean<NaFloat<double>>(values));
        Assert.Equal(1e308, SpanPrimitives.PopulationStandardDeviation<NaFloat<double>, double>(values));
    }
}
