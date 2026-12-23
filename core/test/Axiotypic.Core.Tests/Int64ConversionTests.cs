// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic;

public class Int64ConversionTests
{
    [Fact]
    public void ConvertToInt64_WideIntegers_DistinguishesCheckedSaturatingAndTruncating()
    {
        _ = Assert.Throws<OverflowException>(() => Int64Conversion.TryChecked(UInt128.MaxValue, out _));
        Assert.True(Int64Conversion.TrySaturating(UInt128.MaxValue, out var clamped));
        Assert.True(Int64Conversion.TryTruncating(UInt128.MaxValue, out var truncated));
        Assert.Equal(long.MaxValue, clamped);
        Assert.Equal(-1L, truncated);
    }

    [Fact]
    public void ConvertToInt64_BFloat16AndBigInteger_DistinguishesCheckedSaturatingAndTruncating()
    {
        var tooBig = (BigInteger.One << 64) + 5;

        _ = Assert.Throws<OverflowException>(() => Int64Conversion.TryChecked(tooBig, out _));
        Assert.True(Int64Conversion.TrySaturating(tooBig, out var clamped));
        Assert.True(Int64Conversion.TryTruncating(tooBig, out var truncated));
        Assert.Equal(long.MaxValue, clamped);
        Assert.Equal(5L, truncated);

        _ = Assert.Throws<OverflowException>(() => Int64Conversion.TryChecked(BFloat16.MaxValue, out _));
        Assert.True(Int64Conversion.TrySaturating(BFloat16.MinValue, out clamped));
        Assert.True(Int64Conversion.TryTruncating((BFloat16)42.5f, out truncated));
        Assert.Equal(long.MinValue, clamped);
        Assert.Equal(42L, truncated);
    }

    [Fact]
    public void ConvertToInt64_NativeFloatAndDecimalFloats_DistinguishesCheckedAndSaturating()
    {
        AssertConverts<NFloat>();
        AssertConverts<Decimal32>();
        AssertConverts<Decimal64>();
        AssertConverts<Decimal128>();

        static void AssertConverts<T>()
            where T : INumberBase<T>
        {
            Assert.True(Int64Conversion.TryChecked(T.CreateChecked(42.5), out var value));
            Assert.Equal(42L, value);
            Assert.True(Int64Conversion.TryTruncating(T.CreateChecked(-42.5), out value));
            Assert.Equal(-42L, value);

            var tooBig = T.CreateChecked(1e30);
            _ = Assert.Throws<OverflowException>(() => Int64Conversion.TryChecked(tooBig, out _));
            Assert.True(Int64Conversion.TrySaturating(tooBig, out value));
            Assert.Equal(long.MaxValue, value);
        }
    }

    [Fact]
    public void ConvertToInt64_LeavesCustomTypesToTheSourceConversion()
    {
        var custom = new DateTime64(42);

        Assert.False(Int64Conversion.TryChecked(custom, out _));
        Assert.False(Int64Conversion.TrySaturating(custom, out _));
        Assert.False(Int64Conversion.TryTruncating(custom, out _));
    }

    [Fact]
    public void TryConvertToInt64Saturating_WithInt64_ShouldReturnValue()
    {
        var success = Int64Conversion.TrySaturating(123L, out var result);

        Assert.True(success);
        Assert.Equal(123L, result);
    }

    [Fact]
    public void TryConvertToInt64Saturating_WithUInt64AboveMax_ShouldReturnMaxValue()
    {
        var success = Int64Conversion.TrySaturating(ulong.MaxValue, out var result);

        Assert.True(success);
        Assert.Equal(long.MaxValue, result);
    }

    [Fact]
    public void TryConvertToInt64Truncating_WithInt64_ShouldReturnValue()
    {
        var success = Int64Conversion.TryTruncating(123L, out var result);

        Assert.True(success);
        Assert.Equal(123L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromByte_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked<byte>(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromShort_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked<short>(-100, out var result));
        Assert.Equal(-100L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromInt_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromUInt_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked(42u, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromLong_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked(123456789012345L, out var result));
        Assert.Equal(123456789012345L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromUShort_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked<ushort>(1000, out var result));
        Assert.Equal(1000L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromULong_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked(42uL, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromFloat_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked(42.0f, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromDouble_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked(42.0, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Checked_FromUInt128_RoundTrips()
    {
        Assert.True(Int64Conversion.TryChecked((UInt128)42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Saturating_FromByte_RoundTrips()
    {
        Assert.True(Int64Conversion.TrySaturating<byte>(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Saturating_FromInt_RoundTrips()
    {
        Assert.True(Int64Conversion.TrySaturating(42, out var result));
        Assert.Equal(42L, result);
    }

    [Fact]
    public void TryConvertToInt64Truncating_FromInt_RoundTrips()
    {
        Assert.True(Int64Conversion.TryTruncating(42, out var result));
        Assert.Equal(42L, result);
    }
}
