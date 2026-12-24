// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The vector and scalar paths of <see cref="VectorKernels"/> must agree, so each test covers lengths on
/// both sides of <see cref="VectorKernels.MinimumLength"/> and positions in a vector body and its tail.
/// </summary>
public sealed class VectorKernelsTests
{
    private const int LongestLength = (2 * VectorKernels.MinimumLength) + 7;

    [Fact]
    public void AllFinite_AcceptsAnEmptySpan()
    {
        Assert.True(VectorKernels.AllFinite([]));
    }

    [Fact]
    public void AllFinite_AcceptsFiniteExtremes()
    {
        for (var length = 1; length <= LongestLength; length++)
        {
            var values = new double[length];
            for (var i = 0; i < length; i++)
            {
                values[i] = (i % 4) switch
                {
                    0 => double.MaxValue,
                    1 => -double.Epsilon,
                    2 => -0.0,
                    _ => i,
                };
            }

            Assert.True(VectorKernels.AllFinite(values), $"Length {length}.");
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AllFinite_FindsANonFiniteValueAtEveryPosition(double value)
    {
        for (var length = 1; length <= LongestLength; length++)
        {
            var values = new double[length];
            for (var position = 0; position < length; position++)
            {
                Array.Fill(values, 1.5);
                values[position] = value;
                Assert.False(VectorKernels.AllFinite(values), $"Length {length}, position {position}.");
            }
        }
    }

    [Fact]
    public void FusedMultiplyAdd_RoundsOnceOnEveryPath()
    {
        // 1 + 2⁻³⁰ squared is 1 + 2⁻²⁹ + 2⁻⁶⁰. An unfused product drops the last term.
        var x = 1 + Math.ScaleB(1, -30);
        var y = x;
        var addend = -(1 + Math.ScaleB(1, -29));
        Assert.NotEqual(Math.FusedMultiplyAdd(x, y, addend), (x * y) + addend);

        for (var length = 0; length <= LongestLength; length++)
        {
            // Scaling x and the addend together keeps every element exact only when fused.
            var xs = new double[length];
            var addends = new double[length];
            for (var i = 0; i < length; i++)
            {
                xs[i] = Math.ScaleB(x, i % 3);
                addends[i] = Math.ScaleB(addend, i % 3);
            }

            var destination = new double[length];
            VectorKernels.FusedMultiplyAdd(xs, y, addends, destination);
            for (var i = 0; i < length; i++)
            {
                Assert.Equal(Math.ScaleB(1, -60 + (i % 3)), destination[i]);
            }
        }
    }

    [Fact]
    public void MaxAbs_FindsTheLargestValueAtEveryPosition()
    {
        for (var length = 1; length <= LongestLength; length++)
        {
            for (var position = 0; position < length; position++)
            {
                foreach (var largest in (double[])[-7.5, 7.5, double.NegativeInfinity, double.MaxValue])
                {
                    var values = new double[length];
                    for (var i = 0; i < length; i++)
                    {
                        values[i] = i % 2 == 0 ? -3.25 : 2;
                    }

                    values[position] = largest;
                    Assert.Equal(Math.Abs(largest), VectorKernels.MaxAbs(values));
                }
            }
        }
    }

    [Fact]
    public void MaxAbs_ReturnsNaNForANaNAtEveryPosition()
    {
        for (var length = 1; length <= LongestLength; length++)
        {
            for (var position = 0; position < length; position++)
            {
                var values = new double[length];
                Array.Fill(values, double.PositiveInfinity);
                values[position] = double.NaN;
                Assert.True(double.IsNaN(VectorKernels.MaxAbs(values)), $"Length {length}, position {position}.");
            }
        }
    }

    [Fact]
    public void MaxAbs_KeepsSubnormalValuesAndReturnsPositiveZero()
    {
        for (var length = 0; length <= LongestLength; length++)
        {
            var values = new double[length];
            Array.Fill(values, -0.0);
            Assert.Equal(0L, BitConverter.DoubleToInt64Bits(VectorKernels.MaxAbs(values)));
            if (length > 0)
            {
                values[^1] = -double.Epsilon;
                Assert.Equal(double.Epsilon, VectorKernels.MaxAbs(values));
            }
        }
    }

    [Fact]
    public void GetRange_FindsBothEndsAtEveryPosition()
    {
        for (var length = 1; length <= LongestLength; length++)
        {
            for (var position = 0; position < length; position++)
            {
                var values = new double[length];
                for (var i = 0; i < length; i++)
                {
                    values[i] = i % 2 == 0 ? -3.25 : 2;
                }

                values[position] = double.NegativeInfinity;
                Assert.Equal(double.NegativeInfinity, VectorKernels.GetRange(values).Smallest);
                values[position] = double.MaxValue;
                Assert.Equal((length == 1 ? double.MaxValue : values.Min(), double.MaxValue), VectorKernels.GetRange(values));
                values[position] = double.NaN;
                Assert.Equal((double.NaN, double.NaN), VectorKernels.GetRange(values));
            }
        }
    }

    [Fact]
    public void GetRange_OrdersTheZeros()
    {
        for (var length = 2; length <= LongestLength; length++)
        {
            for (var position = 0; position < length; position++)
            {
                var values = new double[length];
                values[position] = -0.0;
                var (smallest, largest) = VectorKernels.GetRange(values);
                Assert.True(double.IsNegative(smallest), $"Length {length}, position {position}.");
                Assert.False(double.IsNegative(largest), $"Length {length}, position {position}.");
            }
        }
    }
}
