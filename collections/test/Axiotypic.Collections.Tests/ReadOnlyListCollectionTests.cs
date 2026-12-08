// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class ReadOnlyListCollectionTests
{
    [Fact]
    public void CreateFromArray()
    {
        int[] items = [1, 2, 3, 4, 5, 6];
        var collection = new ReadOnlyListCollection<int>(items);
        Assert.Equal(6, collection.Count);
    }

    [Fact]
    public void CreateFromInitialiser()
    {
        ReadOnlyListCollection<int> collection = [1, 2, 3, 4, 5, 6];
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
    public void ToString_Int32()
    {
        ReadOnlyListCollection<int> collection = [1, 2, 3, 4, 5, 6, 7, 8];
        Assert.Equal("[1,2,3,4,5,6,7,8]", collection.ToString());
    }

    [Fact]
    public void ToString_Guid()
    {
        ReadOnlyListCollection<Guid> collection = [.. Enumerable.Range(1, 100).Select(i => Guid.NewGuid())];
        var expected = $"[\"{string.Join("\",\"", collection.Select(i => i.ToString()))}\"]";
        Assert.Equal(expected, collection.ToString());
    }
}
