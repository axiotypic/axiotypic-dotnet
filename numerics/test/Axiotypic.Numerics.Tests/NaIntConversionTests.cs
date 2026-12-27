// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        Assert.Equal(NaInt<int>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<int>, long>(long.MaxValue));
        Assert.Equal(NaInt<int>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<int>, long>(int.MaxValue));
        Assert.Equal(NaInt<int>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<int>, double>(1e20));
        Assert.Equal(NaInt<int>.MinValue, NaScalarsMath.CreateSaturating<NaInt<int>, long>(long.MinValue));
    }

    [Fact]
    public void GenericMathConversions_BetweenNaIntAndNaFloat_Succeed()
    {
        var intVal = new NaInt<int>(42);

        var widened = NaScalarsMath.CreateChecked<NaInt<long>, NaInt<int>>(intVal);
        Assert.Equal(new NaInt<long>(42L), widened);

        var widenedSat = NaScalarsMath.CreateSaturating<NaInt<long>, NaInt<int>>(intVal);
        Assert.Equal(new NaInt<long>(42L), widenedSat);

        var widenedTrunc = NaScalarsMath.CreateTruncating<NaInt<long>, NaInt<int>>(intVal);
        Assert.Equal(new NaInt<long>(42L), widenedTrunc);

        var asFloat = NaScalarsMath.CreateChecked<NaFloat<double>, NaInt<int>>(intVal);
        Assert.Equal(new NaFloat<double>(42.0), asFloat);

        var hugeLong = new NaInt<long>(5_000_000_000L);
        Assert.Equal(NaInt<int>.MaxValue, NaScalarsMath.CreateSaturating<NaInt<int>, NaInt<long>>(hugeLong));
    }

    [Fact]
    public void GenericMathConversions_PropagateNaAndNaN()
    {
        Assert.True(NaScalarsMath.CreateSaturating<NaInt<int>, NaFloat<double>>(NaFloat<double>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateChecked<NaInt<int>, NaFloat<double>>(NaFloat<double>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaInt<int>, NaFloat<double>>(NaFloat<double>.Na).IsNa);

        Assert.True(NaScalarsMath.CreateSaturating<NaInt<int>, double>(double.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateChecked<NaInt<int>, double>(double.NaN).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaInt<int>, double>(double.NaN).IsNa);

        Assert.True(NaScalarsMath.CreateChecked<NaInt<long>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaInt<long>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaInt<long>, NaInt<int>>(NaInt<int>.Na).IsNa);

        Assert.True(NaScalarsMath.CreateChecked<NaFloat<double>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateSaturating<NaFloat<double>, NaInt<int>>(NaInt<int>.Na).IsNa);
        Assert.True(NaScalarsMath.CreateTruncating<NaFloat<double>, NaInt<int>>(NaInt<int>.Na).IsNa);
    }
}
