// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.


// Copyright (c) Down Syndrome Education International and Contributors. All Rights Reserved.
// Down Syndrome Education International and Contributors licence this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class ListCollectionTests
{
    [Fact]
    public void CreateFromArray()
    {
        int[] items = [1, 2, 3, 4, 5, 6];
        var collection = new ListCollection<int>(items);
        Assert.Equal(6, collection.Count);
    }

    [Fact]
    public void CreateFromInitialiser()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5, 6];
        Assert.Equal(6, collection.Count);
    }

    [Fact]
    public void IndexerGet()
    {
        ReadOnlyListCollection<int> collection = [1, 2, 3, 4, 5, 6];
        Assert.Equal(1, collection[0]);
        Assert.Equal(2, collection[1]);
        Assert.Equal(3, collection[2]);
        Assert.Equal(4, collection[3]);
        Assert.Equal(5, collection[4]);
        Assert.Equal(6, collection[5]);
    }

    [Fact]
    public void RemoveRange_RemovesAllItemsInRange()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5];

        collection.RemoveRange(1, 3);

        Assert.Equal([1, 5], collection);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RemoveRange_EmptyRangeDoesNotChangeCollection(int index)
    {
        ListCollection<int> collection = [1, 2, 3];

        collection.RemoveRange(index, 0);

        Assert.Equal([1, 2, 3], collection);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(2, 2)]
    public void RemoveRange_InvalidRangeDoesNotChangeCollection(int index, int count)
    {
        ListCollection<int> collection = [1, 2, 3];

        _ = Assert.ThrowsAny<ArgumentException>(() => collection.RemoveRange(index, count));

        Assert.Equal([1, 2, 3], collection);
    }

    [Fact]
    public void ToString_Int32()
    {
        ListCollection<int> collection = [1, 2, 3, 4, 5, 6, 7, 8];
        Assert.Equal("[1,2,3,4,5,6,7,8]", collection.ToString());
    }

    [Fact]
    public void ToString_Guid()
    {
        ListCollection<Guid> collection = [.. Enumerable.Range(1, 100).Select(i => Guid.NewGuid())];
        var expected = $"[\"{string.Join("\",\"", collection.Select(i => i.ToString()))}\"]";
        Assert.Equal(expected, collection.ToString());
    }
}
