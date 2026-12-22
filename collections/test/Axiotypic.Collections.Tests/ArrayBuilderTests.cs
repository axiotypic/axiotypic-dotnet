// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Memory;

#pragma warning disable AXIOTYPIC001 // ArrayBuilder ref struct warning

public class ArrayBuilderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Buffer_OnlyExposesWrittenItemsBeforeAndAfterGrowth(bool rentFromPool)
    {
        Span<int> initial = stackalloc int[] { 41, 42 };
        using var builder = new ArrayBuilder<int>(initial, rentFromPool);
        Assert.True(builder.Buffer.IsEmpty);
        builder.Add(1);
        Assert.Equal([1], builder.Buffer.ToArray());

        builder.Add(2);
        builder.Add(3);
        Assert.True(builder.Capacity > builder.Count);
        Assert.Equal([1, 2, 3], builder.Buffer.ToArray());
    }

    [Fact]
    public void RentedBuffer_MemoryCopiesRemainIndependent()
    {
        using var builder = new ArrayBuilder<int>(rentFromPool: true);
        Assert.True(builder.Buffer.IsEmpty);
        builder.Add(1);
        var memory = builder.ToMemory();
        var readOnly = builder.ToReadOnlyMemory();
        memory.Span[0] = 2;
        Assert.Equal(1, builder[0]);
        Assert.Equal([1], readOnly.ToArray());
    }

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
        Assert.Equal(Enumerable.Range(0, ItemCount), builder.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddRange_AddsEachItem(bool rentFromPool)
    {
        using var builder = new ArrayBuilder<int>(capacity: 2, rentFromPool);

        builder.AddRange([]);
        builder.AddRange(Enumerable.Range(0, 1000));
        builder.AddRange([1000, 1001]);

        Assert.Equal(Enumerable.Range(0, 1002), builder.ToArray());
    }

    [Fact]
    public void AddRange_RejectsNull()
    {
        // A lambda cannot capture a ref struct.
        static void Act()
        {
            using var builder = new ArrayBuilder<int>();
            builder.AddRange(null!);
        }

        _ = Assert.Throws<ArgumentNullException>("items", Act);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dispose_LeavesAnEmptyBuilderThatCanBeUsedAgain(bool rentFromPool)
    {
        var builder = new ArrayBuilder<string>(capacity: 4, rentFromPool);
        builder.Add("a");

        builder.Dispose();
        builder.Dispose();

        Assert.Equal(0, builder.Count);
        Assert.Equal(0, builder.Capacity);
        Assert.False(builder.BufferAllocated);
        Assert.Empty(builder.ToArray());

        builder.Add("b");
        Assert.Equal(["b"], builder.ToArray());
        builder.Dispose();
    }

    [Fact]
    public void ZeroCapacityPooledBuffer_GrowsOnTheFirstItem()
    {
        using var builder = new ArrayBuilder<int>(capacity: 0, rentFromPool: true);
        Assert.Equal(0, builder.Capacity);

        builder.Add(1);

        Assert.Equal([1], builder.ToArray());
    }

    [Fact]
    public void OwnedBuffer_MemorySharesTheWrittenItems()
    {
        using var builder = new ArrayBuilder<int>(capacity: 4);
        builder.Add(1);
        builder.Add(2);

        var memory = builder.ToMemory();
        memory.Span[0] = 9;

        Assert.Equal(2, memory.Length);
        Assert.Equal(9, builder[0]);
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
