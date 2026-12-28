// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Numerics;

public class NaScalarsNaIntNumberTests
{
    [Theory]
    [InlineData((byte)1)]
    [InlineData((sbyte)1)]
    [InlineData((short)1)]
    [InlineData((ushort)1)]
    [InlineData(1)]
    [InlineData(1u)]
    [InlineData(1L)]
    [InlineData(1UL)]
    public void Identities_ForEveryUnderlyingType_WrapTheUnderlyingIdentities<T>(T one)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Assert.Equal(T.One, one);
        Assert.Equal(T.Zero, (T)NaInt<T>.Zero);
        Assert.Equal(T.One, (T)NaInt<T>.One);
        Assert.Equal(T.Zero, (T)NaInt<T>.AdditiveIdentity);
        Assert.Equal(T.One, (T)NaInt<T>.MultiplicativeIdentity);
        Assert.Equal(2, NaInt<T>.Radix);
        Assert.Equal(2, NaScalarsMath.Radix<NaInt<T>>());
        Assert.Equal(T.Zero, (T)NaScalarsMath.AdditiveIdentity<NaInt<T>>());
        Assert.Equal(T.One, (T)NaScalarsMath.MultiplicativeIdentity<NaInt<T>>());
        Assert.Equal(T.MaxValue - T.One, (T)NaScalarsMath.MaxValue<NaInt<T>>());
        Assert.Equal(T.MinValue, (T)NaScalarsMath.MinValue<NaInt<T>>());
        Assert.True(NaScalarsMath.Na<NaInt<T>, T>().IsNa);
        Assert.Equal(one, (T)NaScalarsConvert.FromValue<NaInt<T>, T>(one));
        Assert.Equal(one, NaScalarsMath.ValueOf<NaInt<T>, T>(one));
        Assert.Equal(NaScalarsMath.GetByteCount(one), NaScalarsMath.GetByteCount<NaInt<T>>(one));
        Assert.Equal(NaScalarsMath.GetByteCount(one), NaScalarsMath.GetByteCount(NaInt<T>.Na));
    }

    [Fact]
    public void NaValueInterface_ExposesHasValueAndBoxedValue_AndThrowsForNa()
    {
        INaValue value = new NaInt<int>(5);
        INaValue na = NaInt<int>.Na;

        Assert.True(value.HasValue);
        Assert.False(value.IsNa);
        Assert.Equal(5, Assert.IsType<int>(value.Value));

        Assert.False(na.HasValue);
        Assert.True(na.IsNa);
        _ = Assert.Throws<NaValueException>(() => na.Value);
        _ = Assert.Throws<NaValueException>(() => NaScalarsMath.ValueOf<NaInt<int>, int>(NaInt<int>.Na));
    }

    [Fact]
    public void Equals_Object_IsTrueOnlyForAnEqualNaIntOrBothNa()
    {
        NaInt<int> five = 5;
        var na = NaInt<int>.Na;

        Assert.True(five.Equals((object)new NaInt<int>(5)));
        Assert.False(five.Equals((object)new NaInt<int>(6)));
        Assert.False(five.Equals((object)5));
        Assert.False(five.Equals((object)new NaInt<long>(5L)));
        Assert.False(five.Equals((object?)null));
        Assert.True(na.Equals((object)NaInt<int>.Na));
        Assert.False(na.Equals((object)five));
        Assert.False(five.Equals((object)na));
    }

    [Fact]
    public void GetHashCode_IsEqualForEqualValuesAndZeroForNa()
    {
        Assert.Equal(new NaInt<long>(123456789012L).GetHashCode(), new NaInt<long>(123456789012L).GetHashCode());
        Assert.Equal(123456789012L.GetHashCode(), new NaInt<long>(123456789012L).GetHashCode());
        Assert.Equal(0, NaInt<long>.Na.GetHashCode());
    }

    [Fact]
    public void CompareTo_Object_OrdersNaIntsWithNaFirst()
    {
        IComparable five = new NaInt<int>(5);
        IComparable na = NaInt<int>.Na;

        Assert.Equal(0, five.CompareTo(new NaInt<int>(5)));
        Assert.True(five.CompareTo(new NaInt<int>(9)) < 0);
        Assert.True(five.CompareTo(new NaInt<int>(1)) > 0);
        Assert.Equal(1, five.CompareTo(NaInt<int>.Na));
        Assert.Equal(-1, na.CompareTo(new NaInt<int>(5)));
        Assert.Equal(0, na.CompareTo(NaInt<int>.Na));
    }

    [Fact]
    public void CompareTo_ObjectOfAnotherType_ThrowsArgumentException()
    {
        IComparable five = new NaInt<int>(5);

        var exception = Assert.Throws<ArgumentException>(() => five.CompareTo(5));
        Assert.Equal("obj", exception.ParamName);
        _ = Assert.Throws<ArgumentException>(() => five.CompareTo("5"));
        _ = Assert.Throws<ArgumentException>(() => five.CompareTo(new NaInt<long>(5L)));
    }

    [Theory]
    [InlineData(0, true, false, false, false, true, true)]
    [InlineData(4, true, false, true, false, true, false)]
    [InlineData(7, false, false, true, true, true, false)]
    [InlineData(-3, false, true, true, true, false, false)]
    [InlineData(-8, true, true, true, false, false, false)]
    public void Predicates_WithValue_DescribeTheUnderlyingInteger(
        int value,
        bool isEven,
        bool isNegative,
        bool isNormal,
        bool isOdd,
        bool isPositive,
        bool isZero)
    {
        NaInt<int> x = value;

        Assert.Equal(isEven, NaInt<int>.IsEvenInteger(x));
        Assert.Equal(isNegative, NaInt<int>.IsNegative(x));
        Assert.Equal(isNormal, NaInt<int>.IsNormal(x));
        Assert.Equal(isOdd, NaInt<int>.IsOddInteger(x));
        Assert.Equal(isPositive, NaInt<int>.IsPositive(x));
        Assert.Equal(isZero, NaInt<int>.IsZero(x));

        Assert.True(NaInt<int>.IsCanonical(x));
        Assert.True(NaInt<int>.IsFinite(x));
        Assert.True(NaInt<int>.IsInteger(x));
        Assert.True(NaInt<int>.IsRealNumber(x));
        Assert.False(NaInt<int>.IsComplexNumber(x));
        Assert.False(NaInt<int>.IsImaginaryNumber(x));
        Assert.False(NaInt<int>.IsInfinity(x));
        Assert.False(NaInt<int>.IsNaN(x));
        Assert.False(NaInt<int>.IsNegativeInfinity(x));
        Assert.False(NaInt<int>.IsPositiveInfinity(x));
        Assert.False(NaInt<int>.IsSubnormal(x));
    }

    [Fact]
    public void Predicates_WithNa_AreAllFalseExceptIsNaN()
    {
        var na = NaInt<int>.Na;

        Assert.True(NaInt<int>.IsNaN(na));
        Assert.True(NaScalarsMath.IsNaN(na));

        Assert.False(NaInt<int>.IsCanonical(na));
        Assert.False(NaInt<int>.IsComplexNumber(na));
        Assert.False(NaInt<int>.IsEvenInteger(na));
        Assert.False(NaInt<int>.IsFinite(na));
        Assert.False(NaInt<int>.IsImaginaryNumber(na));
        Assert.False(NaInt<int>.IsInfinity(na));
        Assert.False(NaInt<int>.IsInteger(na));
        Assert.False(NaInt<int>.IsNegative(na));
        Assert.False(NaInt<int>.IsNegativeInfinity(na));
        Assert.False(NaInt<int>.IsNormal(na));
        Assert.False(NaInt<int>.IsOddInteger(na));
        Assert.False(NaInt<int>.IsPositive(na));
        Assert.False(NaInt<int>.IsPositiveInfinity(na));
        Assert.False(NaInt<int>.IsRealNumber(na));
        Assert.False(NaInt<int>.IsSubnormal(na));
        Assert.False(NaInt<int>.IsZero(na));
        Assert.False(NaScalarsMath.IsPow2(na));
    }

    [Fact]
    public void Abs_ReturnsMagnitude_PropagatesNa_AndThrowsWhenNotRepresentable()
    {
        Assert.Equal(5, (int)NaInt<int>.Abs(-5));
        Assert.Equal(5, (int)NaInt<int>.Abs(5));
        Assert.Equal(0, (int)NaInt<int>.Abs(0));
        Assert.True(NaInt<int>.Abs(NaInt<int>.Na).IsNa);
        _ = Assert.Throws<OverflowException>(() => NaInt<int>.Abs(NaInt<int>.MinValue));
    }

    [Fact]
    public void CopySign_TakesTheSignOfTheSecondValue_PropagatesNa_AndThrowsWhenNotRepresentable()
    {
        NaInt<int> five = 5;
        NaInt<int> minusFive = -5;
        var na = NaInt<int>.Na;

        Assert.Equal(minusFive, NaScalarsMath.CopySign(five, minusFive));
        Assert.Equal(five, NaScalarsMath.CopySign(minusFive, five));
        Assert.Equal(five, NaScalarsMath.CopySign(minusFive, NaInt<int>.Zero));
        Assert.Equal(NaInt<int>.MinValue, NaScalarsMath.CopySign(NaInt<int>.MinValue, minusFive));
        Assert.True(NaScalarsMath.CopySign(five, na).IsNa);
        Assert.True(NaScalarsMath.CopySign(minusFive, na).IsNa);
        Assert.True(NaScalarsMath.CopySign(na, minusFive).IsNa);
        Assert.True(NaScalarsMath.CopySign(NaInt<uint>.Na, 5u).IsNa);
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CopySign(NaInt<int>.MinValue, five));

        // The positive value is the one that stands for NA.
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CopySign(-int.MaxValue, five));
    }

    [Fact]
    public void CopySign_OfASeries_PropagatesNa()
    {
        var na = NaInt<int>.Na;
        var x = Series.Create<NaInt<int>>([5, -5, na, 7]);

        Assert.Equal([-5, 5, na, na], x.CopySign(Series.Create<NaInt<int>>([-1, 0, 1, na])).AsReadOnlySpan());
        Assert.Equal([na, na, na, na], x.CopySign(na).AsReadOnlySpan());
    }

    [Theory]
    [InlineData(0b1011, 3, 0, 4)]
    [InlineData(8, 1, 3, 4)]
    [InlineData(0, 0, 32, 0)]
    [InlineData(-1, 32, 0, 1)]
    public void BinaryIntegerCounts_WithValue_MatchInt32(
        int value,
        int popCount,
        int trailingZeroCount,
        int shortestBitLength)
    {
        NaInt<int> x = value;

        Assert.Equal(popCount, (int)NaScalarsMath.PopCount(x));
        Assert.Equal(trailingZeroCount, (int)NaScalarsMath.TrailingZeroCount(x));
        Assert.Equal(shortestBitLength, NaScalarsMath.GetShortestBitLength(x));
        Assert.Equal(sizeof(int), NaScalarsMath.GetByteCount(x));
    }

    [Theory]
    [InlineData(1, true, 0)]
    [InlineData(8, true, 3)]
    [InlineData(9, false, 3)]
    [InlineData(1024, true, 10)]
    public void IsPow2AndLog2_WithValue_MatchInt32(int value, bool isPow2, int log2)
    {
        NaInt<int> x = value;

        Assert.Equal(isPow2, NaScalarsMath.IsPow2(x));
        Assert.Equal(log2, (int)NaScalarsMath.Log2(x));
    }

    [Fact]
    public void BinaryIntegerFunctions_WithNa_ReturnNa()
    {
        var na = NaInt<int>.Na;

        Assert.True(NaScalarsMath.PopCount(na).IsNa);
        Assert.True(NaScalarsMath.TrailingZeroCount(na).IsNa);
        Assert.True(NaScalarsMath.Log2(na).IsNa);
        Assert.True(NaScalarsMath.Log10(na).IsNa);
        Assert.True(NaScalarsMath.RotateLeft(na, 1).IsNa);
        Assert.True(NaScalarsMath.RotateRight(na, 1).IsNa);
        Assert.False(NaScalarsMath.IsPow2(na));
    }

    [Fact]
    public void RotateAndLog10_AgreeWithTheUnderlyingType()
    {
        for (int raw = sbyte.MinValue; raw < sbyte.MaxValue; raw++)
        {
            var value = (sbyte)raw;
            for (var amount = -17; amount <= 17; amount++)
            {
                AssertAgrees(sbyte.RotateLeft(value, amount), () => NaScalarsMath.RotateLeft<NaInt<sbyte>>(value, amount));
                AssertAgrees(
                    sbyte.RotateRight(value, amount), () => NaScalarsMath.RotateRight<NaInt<sbyte>>(value, amount));
            }

            if (value > 0)
            {
                Assert.Equal(sbyte.Log10(value), (sbyte)NaScalarsMath.Log10<NaInt<sbyte>>(value));
            }
        }

        static void AssertAgrees(sbyte expected, Func<NaInt<sbyte>> actual)
        {
            if (expected == NaInt<sbyte>.Sentinel)
            {
                Assert.Throws<OverflowException>(() => actual());
            }
            else
            {
                Assert.Equal(expected, (sbyte)actual());
            }
        }
    }

    [Fact]
    public void TryWriteBigEndianAndLittleEndian_WriteTheUnderlyingBytes()
    {
        NaInt<int> value = 0x01020304;
        Span<byte> buffer = stackalloc byte[sizeof(int)];
        byte[] bigEndian = [1, 2, 3, 4];
        byte[] littleEndian = [4, 3, 2, 1];

        Assert.True(NaScalarsMath.TryWriteBigEndian(value, buffer, out var written));
        Assert.Equal(sizeof(int), written);
        Assert.Equal(bigEndian, buffer.ToArray());

        Assert.True(NaScalarsMath.TryWriteLittleEndian(value, buffer, out written));
        Assert.Equal(sizeof(int), written);
        Assert.Equal(littleEndian, buffer.ToArray());
    }

    [Fact]
    public void TryWriteBigEndianAndLittleEndian_DestinationTooSmall_ReturnFalse()
    {
        NaInt<int> value = 0x01020304;
        Span<byte> buffer = stackalloc byte[sizeof(int) - 1];

        Assert.False(NaScalarsMath.TryWriteBigEndian(value, buffer, out var written));
        Assert.Equal(0, written);
        Assert.False(NaScalarsMath.TryWriteLittleEndian(value, buffer, out written));
        Assert.Equal(0, written);
    }

    [Fact]
    public void TryReadBigEndianAndLittleEndian_ReadTheUnderlyingBytes()
    {
        ReadOnlySpan<byte> bigEndian = [1, 2, 3, 4];
        ReadOnlySpan<byte> littleEndian = [4, 3, 2, 1];

        Assert.True(NaScalarsMath.TryReadBigEndian<NaInt<int>>(bigEndian, isUnsigned: false, out var fromBig));
        Assert.Equal(0x01020304, (int)fromBig);

        Assert.True(NaScalarsMath.TryReadLittleEndian<NaInt<int>>(littleEndian, isUnsigned: false, out var fromLittle));
        Assert.Equal(0x01020304, (int)fromLittle);
    }

    [Fact]
    public void TryReadBigEndianAndLittleEndian_SentinelBytes_ReadAsNa()
    {
        ReadOnlySpan<byte> bigEndian = [0x7F, 0xFF, 0xFF, 0xFF];
        ReadOnlySpan<byte> littleEndian = [0xFF, 0xFF, 0xFF, 0x7F];

        Assert.True(NaScalarsMath.TryReadBigEndian<NaInt<int>>(bigEndian, isUnsigned: false, out var fromBig));
        Assert.True(fromBig.IsNa);

        Assert.True(NaScalarsMath.TryReadLittleEndian<NaInt<int>>(littleEndian, isUnsigned: false, out var fromLittle));
        Assert.True(fromLittle.IsNa);
    }

    [Fact]
    public void TryReadBigEndianAndLittleEndian_ValueTooLargeForTheUnderlyingType_ReturnFalse()
    {
        ReadOnlySpan<byte> bigEndian = [1, 0, 0, 0, 0];
        ReadOnlySpan<byte> littleEndian = [0, 0, 0, 0, 1];

        Assert.False(NaScalarsMath.TryReadBigEndian<NaInt<int>>(bigEndian, isUnsigned: true, out var fromBig));
        Assert.Equal(0, (int)fromBig);

        Assert.False(NaScalarsMath.TryReadLittleEndian<NaInt<int>>(littleEndian, isUnsigned: true, out var fromLittle));
        Assert.Equal(0, (int)fromLittle);
    }

    [Fact]
    public void WriteThenRead_RoundTripsNa()
    {
        Span<byte> buffer = stackalloc byte[sizeof(long)];

        Assert.True(NaScalarsMath.TryWriteBigEndian(NaInt<long>.Na, buffer, out _));
        Assert.True(NaScalarsMath.TryReadBigEndian<NaInt<long>>(buffer, isUnsigned: false, out var fromBig));
        Assert.True(fromBig.IsNa);

        Assert.True(NaScalarsMath.TryWriteLittleEndian(NaInt<long>.Na, buffer, out _));
        Assert.True(NaScalarsMath.TryReadLittleEndian<NaInt<long>>(buffer, isUnsigned: false, out var fromLittle));
        Assert.True(fromLittle.IsNa);
    }

    [Fact]
    public void NaInt_OverDateTime64_ReadsAndWritesIso8601()
    {
        const string Text = "2026-01-02T03:04:05.678Z";
        NaInt<DateTime64> value = new DateTime64(1767323045678);

        Assert.Equal(Text, value.ToString());
        Assert.Equal(value, NaInt<DateTime64>.Parse(Text, null));
        Assert.Equal(NaValue.NaValueLabel, NaInt<DateTime64>.Na.ToString());
        Assert.True(NaInt<DateTime64>.Parse(NaValue.NaValueLabel, null).IsNa);
        Assert.False(NaInt<DateTime64>.TryParse(DateTime64.MaxValue.ToString(), null, out _));
    }

    [Fact]
    public void NaInt_OverDateTime64_ReservesTheMaximumDateAsNa()
    {
        NaInt<DateTime64> five = new DateTime64(5);
        NaInt<DateTime64> seven = new DateTime64(7);
        var na = NaInt<DateTime64>.Na;

        Assert.Equal(DateTime64.MaxValue, NaInt<DateTime64>.Sentinel);
        Assert.Equal(
            DateTime64.MaxValue.TotalMilliseconds - 1,
            ((DateTime64)NaInt<DateTime64>.MaxValue).TotalMilliseconds);
        Assert.Equal(DateTime64.MinValue, (DateTime64)NaInt<DateTime64>.MinValue);
        Assert.Equal(12L, ((DateTime64)(five + seven)).TotalMilliseconds);
        Assert.True(five < seven);
        Assert.True((five + na).IsNa);
        Assert.False(five < na);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NaInt<DateTime64>(DateTime64.MaxValue));
    }
}
