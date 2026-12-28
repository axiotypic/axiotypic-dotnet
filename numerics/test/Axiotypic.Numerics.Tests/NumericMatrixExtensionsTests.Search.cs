// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public class NumericMatrixExtensionsTests
{
    [Fact]
    public void Contains()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);
        Assert.True(m.Contains(4));
        Assert.True(m.Contains(5));
        Assert.False(m.Contains(7));
        Assert.False(m.Contains(8));
    }

    [Fact]
    public void ContainsAny()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);
        Assert.True(m.ContainsAny([7, 4]));
    }

    [Fact]
    public void ContainsAnyAcceptsSearchValues()
    {
        var m = new NumericMatrix<byte>([[1, 2], [3, 4], [5, 6]]);
        Assert.True(m.ContainsAny(SearchValues.Create((byte)7, (byte)4)));
        Assert.False(m.ContainsAny(SearchValues.Create((byte)7, (byte)8)));
        Assert.False(NumericMatrix<byte>.Empty.ContainsAny(SearchValues.Create((byte)1)));

        // The values outside a padded view do not count.
        var column = new NumericMatrix<byte>(new Memory2D<byte>([1, 2, 3, 4, 5, 6], 0, 3, 1, 1));
        Assert.True(column.ContainsAny(SearchValues.Create((byte)3, (byte)9)));
        Assert.False(column.ContainsAny(SearchValues.Create((byte)2, (byte)4, (byte)6)));
    }

    [Fact]
    public void IndexOf()
    {
        var m = new NumericMatrix<int>([[1, 2], [3, 4], [5, 6]]);
        var l = m.IndexOf(4);
        Assert.Equal(new(1, 1), l);
    }

}
