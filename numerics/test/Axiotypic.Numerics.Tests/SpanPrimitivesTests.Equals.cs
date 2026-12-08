// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void Equals_X_Y_Dest()
    {
        Span<bool> dest = stackalloc bool[3];
        SpanPrimitives.Equals([1, 2, 3], [1, 2, 3], dest);
        Assert.True(dest[0]);
        Assert.True(dest[1]);
        Assert.True(dest[2]);
    }

    [Fact]
    public void Equals_X_Y_Dest_False()
    {
        Span<bool> dest = stackalloc bool[3];
        SpanPrimitives.Equals([1, 2, 3], [4, 5, 6], dest);
        Assert.False(dest[0]);
        Assert.False(dest[1]);
        Assert.False(dest[2]);
    }

    [Fact]
    public void Equals_X_Y_Scalar_Dest()
    {
        Span<bool> dest = stackalloc bool[3];
        SpanPrimitives.Equals([5, 5, 5], 5, dest);
        Assert.True(dest[0]);
        Assert.True(dest[1]);
        Assert.True(dest[2]);
    }

    [Fact]
    public void Equals_X_Y_Scalar_Dest_False()
    {
        Span<bool> dest = stackalloc bool[3];
        SpanPrimitives.Equals([7, 7, 7], 1, dest);
        Assert.False(dest[0]);
        Assert.False(dest[1]);
        Assert.False(dest[2]);
    }

    [Fact]
    public void EqualsAll_And_EqualsAny_RespectOperatorSemantics()
    {
        Assert.True(SpanPrimitives.EqualsAll<int>([1, 2, 3], [1, 2, 3]));
        Assert.False(SpanPrimitives.EqualsAll<int>([1, 2, 3], [1, 9, 3]));
        Assert.True(SpanPrimitives.EqualsAll<int>([5, 5, 5], 5));
        Assert.False(SpanPrimitives.EqualsAll<double>([double.NaN], [double.NaN]));

        Assert.True(SpanPrimitives.EqualsAny<int>([1, 2, 3], [0, 2, 0]));
        Assert.False(SpanPrimitives.EqualsAny<int>([1, 2, 3], [4, 5, 6]));
        Assert.True(SpanPrimitives.EqualsAny<int>([1, 2, 3], 3));
        Assert.False(SpanPrimitives.EqualsAny<double>([double.NaN], double.NaN));
    }
}
