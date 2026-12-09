// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Memory;

#pragma warning disable AXIOTYPIC001 // ArrayBuilder ref struct warning

public class ArrayBuilderTests
{
    [Fact]
    public void InitialiseOwned()
    {
        using var builder = new ArrayBuilder<int>();
        Assert.Equal(0, builder.Count);
        Assert.Equal(256, builder.Capacity);
    }

    [Fact]
    public void InitialiseWithBuffer()
    {
        Span<int> buffer = stackalloc int[6];

        using var builder = new ArrayBuilder<int>(buffer);

        Assert.Equal(0, builder.Count);
        Assert.Equal(6, builder.Capacity);
    }

    [Fact]
    public void EnsureCapacityGrowsPooledBufferToAccommodateItems()
    {
        using var builder = new ArrayBuilder<int>(capacity: 4, rentFromPool: true);

        const int ItemCount = 2048;

        for (var i = 0; i < ItemCount; i++)
        {
            builder.Add(i);
        }

        Assert.Equal(ItemCount, builder.Count);
        Assert.True(builder.Capacity >= ItemCount);

        var result = builder.ToArray();
        for (var i = 0; i < ItemCount; i++)
        {
            Assert.Equal(i, result[i]);
        }
    }

    [Fact]
    public void EnsureCapacityGrowsOwnedBufferToAccommodateItems()
    {
        using var builder = new ArrayBuilder<int>(capacity: 4, rentFromPool: false);

        const int ItemCount = 2048;

        for (var i = 0; i < ItemCount; i++)
        {
            builder.Add(i);
        }

        Assert.Equal(ItemCount, builder.Count);
        Assert.True(builder.Capacity >= ItemCount);
    }

    [Fact]
    public void ArrayBuilder_ZeroCapacityAllocatesEmptyBackingAndToArrayCopies()
    {
        using var zeroOwned = new ArrayBuilder<int>(0);
        Assert.True(zeroOwned.BufferAllocated);

        using var builder = new ArrayBuilder<int>(capacity: 2, rentFromPool: false);
        builder.Add(10);
        builder.Add(20);

        var first = builder.ToArray();
        first[0] = 999;

        Assert.Equal(10, builder[0]);
        Assert.Equal([10, 20], builder.ToArray());
    }
}
