// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class RecentIdsTests
{
    [Fact]
    public void TheOldestIdIsDroppedWhenTheSetIsFull()
    {
        var ids = new RecentIds(capacity: 2);
        ids.Add("a");
        ids.Add("b");
        ids.Add("a");
        Assert.Equal(2, ids.Count);

        ids.Add("c");
        Assert.Equal(2, ids.Count);
        Assert.False(ids.Contains("a"));
        Assert.True(ids.Contains("b"));
        Assert.True(ids.Contains("c"));
    }
}
