// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic;

public class UnboundedRangeTests
{
    [Fact]
    public void Constructor_BothBounds_StoresValues()
    {
        var range = new UnboundedRange<int>(1, 10);

        Assert.Equal(1, range.Start);
        Assert.Equal(10, range.End);
    }

    [Fact]
    public void Constructor_StartGreaterThanEnd_Throws()
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => new UnboundedRange<int>(10, 1));

        Assert.Equal("start", exception.ParamName);
    }

    [Fact]
    public void Constructor_EqualBounds_Allowed()
    {
        var range = new UnboundedRange<int>(5, 5);

        Assert.Equal(5, range.Start);
        Assert.Equal(5, range.End);
    }

    [Fact]
    public void Constructor_NullBounds_StoresNull()
    {
        var range = new UnboundedRange<int>(null, null);

        Assert.Null(range.Start);
        Assert.Null(range.End);
    }

    [Fact]
    public void Infinite_BothBoundsNull()
    {
        var range = UnboundedRange<int>.Infinite;

        Assert.Null(range.Start);
        Assert.Null(range.End);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void Includes_Bounded(int value, bool expected)
    {
        var range = new UnboundedRange<int>(1, 10);

        Assert.Equal(expected, range.Includes(value));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, true)]
    [InlineData(int.MaxValue, true)]
    public void Includes_GreaterThanOrEqual(int value, bool expected)
    {
        var range = UnboundedRange.GreaterThanOrEqual(5);

        Assert.Equal(expected, range.Includes(value));
    }

    [Theory]
    [InlineData(int.MinValue, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Includes_LessThanOrEqual(int value, bool expected)
    {
        var range = UnboundedRange.LessThanOrEqual(5);

        Assert.Equal(expected, range.Includes(value));
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void Includes_Infinite_ReturnsTrueForAnyValue(int value)
    {
        Assert.True(UnboundedRange<int>.Infinite.Includes(value));
    }

    [Fact]
    public void Between_StoresBothBounds()
    {
        var range = UnboundedRange.Between(2, 8);

        Assert.Equal(2, range.Start);
        Assert.Equal(8, range.End);
    }

    [Fact]
    public void GreaterThanOrEqual_HasNoUpperBound()
    {
        var range = UnboundedRange.GreaterThanOrEqual(2);

        Assert.Equal(2, range.Start);
        Assert.Null(range.End);
    }

    [Fact]
    public void LessThanOrEqual_HasNoLowerBound()
    {
        var range = UnboundedRange.LessThanOrEqual(2);

        Assert.Null(range.Start);
        Assert.Equal(2, range.End);
    }

    [Fact]
    public void Equality_SameBoundsAreEqual()
    {
        var a = new UnboundedRange<int>(1, 10);
        var b = new UnboundedRange<int>(1, 10);

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Equality_DifferentBoundsAreNotEqual()
    {
        var a = new UnboundedRange<int>(1, 10);
        var b = new UnboundedRange<int>(1, 11);

        Assert.NotEqual(a, b);
        Assert.True(a != b);
    }

    [Fact]
    public void DecimalFloatingPointRanges_RejectNaN()
    {
        AssertNaNExcluded(Decimal32.NaN);
        AssertNaNExcluded(Decimal64.NaN);
        AssertNaNExcluded(Decimal128.NaN);

        static void AssertNaNExcluded<T>(T nan) where T : struct, IComparable<T>
        {
            Assert.False(UnboundedRange<T>.Infinite.Includes(nan));
            _ = Assert.Throws<ArgumentOutOfRangeException>("start", () => new UnboundedRange<T>(nan, null));
            _ = Assert.Throws<ArgumentOutOfRangeException>("end", () => new UnboundedRange<T>(null, nan));
        }
    }

    [Fact]
    public void Factories_NameTheInvalidArgument()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("minimum", () => UnboundedRange.Between(2, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("minimum", () => UnboundedRange.GreaterThanOrEqual(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>("maximum", () => UnboundedRange.LessThanOrEqual(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>("maximum", () => UnboundedRange.Between(1.0, double.NaN));
    }

    [Fact]
    public void LessThanOrEqual_RejectsNaNBoundsAndExcludesNaNValues()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnboundedRange.LessThanOrEqual(double.NaN));
        Assert.False(UnboundedRange.LessThanOrEqual(10.0).Includes(double.NaN));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnboundedRange.LessThanOrEqual(BFloat16.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnboundedRange.GreaterThanOrEqual(BFloat16.NaN));
        Assert.False(UnboundedRange.LessThanOrEqual((BFloat16)10f).Includes(BFloat16.NaN));
        Assert.False(UnboundedRange<BFloat16>.Infinite.Includes(BFloat16.NaN));
    }
}
