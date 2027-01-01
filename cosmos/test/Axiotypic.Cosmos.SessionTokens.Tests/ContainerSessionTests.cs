// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class ContainerSessionTests
{
    [Fact]
    public void ARemovedSessionCannotBeUsedAgain()
    {
        // Another thread can still hold a session that was removed. What it records there would be lost.
        var session = new ContainerSession();
        var progress = new SessionProgress("0:-1#100", ResourceIds.Old);
        Assert.True(session.TryRecord(default, progress, default, out _));
        Assert.True(session.TryBegin(default, out var request));
        session.End();
        Assert.True(session.Retire(request, ResourceIds.Old));
        Assert.True(session.TryRemove());

        Assert.False(session.TryBegin(progress, out _));
        Assert.False(session.TryRecord(default, progress, default, out _));
        Assert.False(session.Retire(request, ResourceIds.Old));
    }

    // The SDK's session can hold progress from such a response that this one cannot. A carried token would replace it.
    [Fact]
    public void AResponseWithAHiddenConflictLeavesRequestsToTheSdk()
    {
        var session = new ContainerSession();
        var carried = new SessionProgress("0:2#30#1=1#2=2", ResourceIds.First);

        Assert.True(session.TryRecord(default, new("0:2#20#1=1#2=2", ResourceIds.First), default, out _));
        Assert.True(session.TryBegin(carried, out var before));
        Assert.Equal("0:2#30#1=1#2=2", before.Token);

        Assert.True(session.TryRecord(before, new("0:1#10#1=1,0:1#10#2=2", ResourceIds.First), default, out _));
        Assert.True(session.TryBegin(carried, out var after));
        Assert.Null(after.Token);

        // A new container with the same name starts again.
        Assert.True(session.TryRecord(after, new("0:2#5#1=1#2=2", ResourceIds.New), default, out _));
        Assert.True(session.TryBegin(carried with { OwnerId = ResourceIds.New }, out var renewed));
        Assert.Equal("0:2#30#1=1#2=2", renewed.Token);
    }
}
