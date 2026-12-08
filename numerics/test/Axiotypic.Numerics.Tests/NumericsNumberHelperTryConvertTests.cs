// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class NumericsNumberHelperTryConvertTests
{
    [Fact]
    public void TryConvertToInt64Saturating_WithInt64_ShouldReturnValue()
    {
        var success = NumericsNumberHelper.TryConvertToInt64Saturating(123L, out var result);

        Assert.True(success);
        Assert.Equal(123L, result);
    }

    [Fact]
    public void TryConvertToInt64Saturating_WithUInt64AboveMax_ShouldReturnMaxValue()
    {
        var success = NumericsNumberHelper.TryConvertToInt64Saturating(ulong.MaxValue, out var result);

        Assert.True(success);
        Assert.Equal(long.MaxValue, result);
    }

    [Fact]
    public void TryConvertToInt64Truncating_WithInt64_ShouldReturnValue()
    {
        var success = NumericsNumberHelper.TryConvertToInt64Truncating(123L, out var result);

        Assert.True(success);
        Assert.Equal(123L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromByte_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked<byte>(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromShort_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked<short>(-100, out var result));
        Assert.Equal(-100L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromInt_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromUInt_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked(42u, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromLong_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked(123456789012345L, out var result));
        Assert.Equal(123456789012345L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromUShort_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked<ushort>(1000, out var result));
        Assert.Equal(1000L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromULong_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked(42uL, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromFloat_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked(42.0f, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromDouble_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked(42.0, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromUInt128_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Checked((UInt128)42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Saturating_FromByte_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Saturating<byte>(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Saturating_FromInt_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Saturating(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Truncating_FromInt_RoundTrips()
    {
        Assert.True(NumericsNumberHelper.TryConvertToInt64Truncating(42, out var result));
        Assert.Equal(42L, result);
    }
}
