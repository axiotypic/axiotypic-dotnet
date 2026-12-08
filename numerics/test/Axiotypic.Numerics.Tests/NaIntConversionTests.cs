// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class NaIntConversionTests
{
    [Fact]
    public void OperationsProducingSentinel_ThrowOverflowException()
    {
        var negMax = new NaInt<int>(-int.MaxValue);
        _ = Assert.Throws<OverflowException>(() => _ = -negMax);
        _ = Assert.Throws<OverflowException>(() => _ = checked(-negMax));
        _ = Assert.Throws<OverflowException>(() => _ = NaInt<int>.Abs(negMax));

        var maxRepresentable = NaInt<int>.MaxValue;
        _ = Assert.Throws<OverflowException>(() =>
        {
            var v = maxRepresentable;
            _ = ++v;
        });
        _ = Assert.Throws<OverflowException>(() =>
        {
            var v = maxRepresentable;
            _ = checked(++v);
        });

        var zeroUnsigned = new NaInt<uint>(0u);
        _ = Assert.Throws<OverflowException>(() =>
        {
            var v = zeroUnsigned;
            _ = --v;
        });
        _ = Assert.Throws<OverflowException>(() =>
        {
            var v = zeroUnsigned;
            _ = checked(--v);
        });
    }

    [Fact]
    public void CheckedArithmetic_OverflowsThrowOverflowExceptionAndPropagateNa()
    {
        var max = NaInt<int>.MaxValue;
        var two = new NaInt<int>(2);

        _ = Assert.Throws<OverflowException>(() => _ = checked(max + two));
        _ = Assert.Throws<OverflowException>(() => _ = checked(max + 2));
        _ = Assert.Throws<OverflowException>(() => _ = checked(NaInt<int>.MinValue - two));
        _ = Assert.Throws<OverflowException>(() => _ = checked(max * two));
        _ = Assert.Throws<OverflowException>(() => _ = checked(NaInt<int>.MinValue / new NaInt<int>(-1)));

        Assert.True(checked(NaInt<int>.Na + two).IsNa);
        Assert.True(checked(NaInt<int>.Na - two).IsNa);
        Assert.True(checked(NaInt<int>.Na * two).IsNa);
        Assert.True(checked(NaInt<int>.Na / two).IsNa);
    }

    [Fact]
    public void CreateSaturating_ClampsOverflowingValuesToMaxRepresentable()
    {
        Assert.Equal(NaInt<int>.MaxValue, CreateSaturating<NaInt<int>, long>(long.MaxValue));
        Assert.Equal(NaInt<int>.MaxValue, CreateSaturating<NaInt<int>, long>(int.MaxValue));
        Assert.Equal(NaInt<int>.MaxValue, CreateSaturating<NaInt<int>, double>(1e20));
        Assert.Equal(NaInt<int>.MinValue, CreateSaturating<NaInt<int>, long>(long.MinValue));
    }

    [Fact]
    public void GenericMathConversions_BetweenNaIntAndNaFloat_Succeed()
    {
        var intVal = new NaInt<int>(42);

        var widened = CreateChecked<NaInt<long>, NaInt<int>>(intVal);
        Assert.Equal(new NaInt<long>(42L), widened);

        var widenedSat = CreateSaturating<NaInt<long>, NaInt<int>>(intVal);
        Assert.Equal(new NaInt<long>(42L), widenedSat);

        var widenedTrunc = CreateTruncating<NaInt<long>, NaInt<int>>(intVal);
        Assert.Equal(new NaInt<long>(42L), widenedTrunc);

        var asFloat = CreateChecked<NaFloat<double>, NaInt<int>>(intVal);
        Assert.Equal(new NaFloat<double>(42.0), asFloat);

        var hugeLong = new NaInt<long>(5_000_000_000L);
        Assert.Equal(NaInt<int>.MaxValue, CreateSaturating<NaInt<int>, NaInt<long>>(hugeLong));
    }

    [Fact]
    public void GenericMathConversions_PropagateNaAndNaN()
    {
        Assert.True(CreateSaturating<NaInt<int>, NaFloat<double>>(NaFloat<double>.Na).IsNa);
        Assert.True(CreateChecked<NaInt<int>, NaFloat<double>>(NaFloat<double>.Na).IsNa);
        Assert.True(CreateTruncating<NaInt<int>, NaFloat<double>>(NaFloat<double>.Na).IsNa);

        Assert.True(CreateSaturating<NaInt<int>, double>(double.NaN).IsNa);
        Assert.True(CreateChecked<NaInt<int>, double>(double.NaN).IsNa);
        Assert.True(CreateTruncating<NaInt<int>, double>(double.NaN).IsNa);

        Assert.True(CreateChecked<NaInt<long>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(CreateSaturating<NaInt<long>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(CreateTruncating<NaInt<long>, NaInt<int>>(NaInt<int>.Na).IsNa);

        Assert.True(CreateChecked<NaFloat<double>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(CreateSaturating<NaFloat<double>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(CreateTruncating<NaFloat<double>, NaInt<int>>(NaInt<int>.Na).IsNa);
    }

    private static TTarget CreateChecked<TTarget, TSource>(TSource value)
        where TTarget : System.Numerics.INumberBase<TTarget>
        where TSource : System.Numerics.INumberBase<TSource> =>
        TTarget.CreateChecked(value);

    private static TTarget CreateSaturating<TTarget, TSource>(TSource value)
        where TTarget : System.Numerics.INumberBase<TTarget>
        where TSource : System.Numerics.INumberBase<TSource> =>
        TTarget.CreateSaturating(value);

    private static TTarget CreateTruncating<TTarget, TSource>(TSource value)
        where TTarget : System.Numerics.INumberBase<TTarget>
        where TSource : System.Numerics.INumberBase<TSource> =>
        TTarget.CreateTruncating(value);
}
