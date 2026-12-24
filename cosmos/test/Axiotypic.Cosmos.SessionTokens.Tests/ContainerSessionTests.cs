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
}
