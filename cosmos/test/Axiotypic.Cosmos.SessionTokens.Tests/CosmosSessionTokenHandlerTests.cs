// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class CosmosSessionTokenHandlerTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task ACarriedTokenAddsToWhatTheClientHasSeen()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:1#100#1=100");
        _ = await pipeline.ReadAsync(null, "1:1#50#1=50");

        _ = await pipeline.ReadAsync("1:1#10#1=10", "0:1#90#1=90");
        Assert.Equal("0:1#100#1=100,1:1#50#1=50", pipeline.SentToken);

        _ = await pipeline.ReadAsync("0:1#20#1=20,2:1#70#1=70", "2:1#75#1=75");
        Assert.Equal("0:1#100#1=100,1:1#50#1=50,2:1#70#1=70", pipeline.SentToken);
    }

    [Fact]
    public async Task TheCallerGetsCarriedAndSeenRanges()
    {
        var pipeline = new ScriptedPipeline();

        var token = await pipeline.ReadAsync("1:-1#10", "0:-1#20");
        Assert.Equal("0:-1#20,1:-1#10", token);

        token = await pipeline.ReadAsync(token, "2:-1#30");
        Assert.Equal("0:-1#20,1:-1#10,2:-1#30", token);
    }

    [Fact]
    public async Task ARequestWithoutATokenIsLeftToTheSdk()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        _ = await pipeline.ReadAsync(null, "0:-1#101");

        Assert.Null(pipeline.SentToken);
    }

    [Fact]
    public async Task ACarriedTokenDoesNotBecomeTheClientsOwnProgress()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync("0:-1#999", "0:-1#5");
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#5");

        Assert.Equal("0:-1#5", pipeline.SentToken);
    }

    [Fact]
    public async Task ContainersAndClientsHaveSeparateProgress()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100");

        _ = await pipeline.ReadAsync("0:-1#10", "0:-1#11", container: "returns");
        Assert.Equal("0:-1#10", pipeline.SentToken);

        pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync("0:-1#10", "0:-1#11");
        Assert.Equal("0:-1#10", pipeline.SentToken);
    }

    [Fact]
    public async Task AContainerThatDoesNotExistLeavesNothingBehind()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync("0:-1#10", null, container: "missing", status: HttpStatusCode.NotFound);
        Assert.Equal(0, pipeline.ContainerCount);

        _ = await pipeline.ReadAsync("0:-1#10", "0:-1#10");
        Assert.Equal(1, pipeline.ContainerCount);
    }

    [Fact]
    public async Task ATokenThatCannotBeReadIsLeftToTheSdk()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync("unknown", "0:-1#100");
        Assert.Null(pipeline.SentToken);

        // After a response in an unknown format, the SDK's session may know more than any token can say.
        _ = await pipeline.ReadAsync(null, "future-token");
        _ = await pipeline.ReadAsync("0:-1#10", "0:-1#101");
        Assert.Null(pipeline.SentToken);
    }

    [Fact]
    public async Task ACarriedTokenThatCannotBeReadDoesNotHideWhatTheClientHasSeen()
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.First };
        _ = await pipeline.ReadAsync(null, "0:-1#50,1:-1#60");

        var token = await pipeline.ReadAsync("malformed", "0:-1#55", carriedOwner: ResourceIds.First);

        Assert.Null(pipeline.SentToken);
        Assert.Equal("0:-1#55,1:-1#60", token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ResourceIds.Old)]
    public async Task ATokenWithoutTheContainersIdIsDroppedOnceTheIdIsKnown(string? carriedOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.First };
        _ = await pipeline.ReadAsync("0:-1#5", "0:-1#10", carriedOwner);
        Assert.Equal("0:-1#5", pipeline.SentToken);

        var token = await pipeline.ReadAsync("1:-1#5", "0:-1#11", carriedOwner);
        Assert.Null(pipeline.SentToken);
        Assert.Equal("0:-1#11", token);
    }

    [Fact]
    public async Task AContainerWithANewIdStartsAgain()
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100,1:-1#200");

        pipeline.OwnerId = ResourceIds.New;
        Assert.Equal("0:-1#1", await pipeline.ReadAsync(null, "0:-1#1"));

        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: ResourceIds.New);
        Assert.Equal("0:-1#1", pipeline.SentToken);

        _ = await pipeline.ReadAsync("0:-1#100", "0:-1#2", carriedOwner: ResourceIds.Old);
        Assert.Null(pipeline.SentToken);

        // A late response from the old container changes nothing.
        pipeline.OwnerId = ResourceIds.Old;
        Assert.Equal("0:-1#2", await pipeline.ReadAsync(null, "0:-1#101"));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#101", carriedOwner: ResourceIds.New);
        Assert.Equal("0:-1#2", pipeline.SentToken);
    }

    [Fact]
    public async Task ALateResponseFromAnOldContainerHasNoTokenIfTheNewOnesCannotBeRead()
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync(null, "future-token");

        pipeline.OwnerId = ResourceIds.Old;
        Assert.Null(await pipeline.ReadAsync(null, "0:-1#101"));
    }

    [Fact]
    public async Task ProgressSeenBeforeTheIdWasKnownLeavesTheContainerToTheSdkUntilItCatchesUp()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100");

        pipeline.OwnerId = ResourceIds.First;
        Assert.Equal("0:-1#1", await pipeline.ReadAsync(null, "0:-1#1"));

        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: ResourceIds.First);
        Assert.Null(pipeline.SentToken);
    }

    // Cosmos does not name the container when an item is not found, so a cache that starts empty begins this way.
    [Theory]
    [InlineData("0:-1#100")]
    [InlineData("0:-1#101")]
    public async Task ACarriedTokenIsUsedAgainOnceTheContainerHasCaughtUp(string found)
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100", status: HttpStatusCode.NotFound);

        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, found);

        _ = await pipeline.ReadAsync("0:-1#150", "0:-1#150", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#150", pipeline.SentToken);
        _ = await pipeline.ReadAsync("1:-1#5", "0:-1#150", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#150,1:-1#5", pipeline.SentToken);
    }

    [Fact]
    public async Task ACarriedTokenWaitsUntilEveryRangeHasCaughtUp()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100", status: HttpStatusCode.NotFound);
        _ = await pipeline.ReadAsync(null, "1:-1#200", status: HttpStatusCode.NotFound);

        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        _ = await pipeline.ReadAsync("0:-1#1", "1:-1#199", carriedOwner: ResourceIds.First);
        Assert.Null(pipeline.SentToken);
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#100", carriedOwner: ResourceIds.First);
        Assert.Null(pipeline.SentToken);

        // By now the container is known, so a response without its ID counts for it.
        pipeline.OwnerId = null;
        _ = await pipeline.ReadAsync(null, "1:-1#200", status: HttpStatusCode.NotFound);

        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#100", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#100,1:-1#200", pipeline.SentToken);
    }

    [Theory]
    [InlineData("0:1#100#1=100#2=80", "0:1#100#1=100#2=90")]
    [InlineData("0:1#99#1=100#2=90", "0:2#5#1=100#2=90")]
    public async Task ACarriedTokenWaitsForEachRegionAndFollowsANewVersion(string behind, string caughtUp)
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:1#100#1=100#2=90", status: HttpStatusCode.NotFound);

        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, behind);
        _ = await pipeline.ReadAsync(behind, behind, carriedOwner: ResourceIds.First);
        Assert.Null(pipeline.SentToken);

        _ = await pipeline.ReadAsync(null, caughtUp);
        _ = await pipeline.ReadAsync(behind, caughtUp, carriedOwner: ResourceIds.First);
        Assert.Equal(caughtUp, pipeline.SentToken);
    }

    [Theory]
    [InlineData("0:-1#100", "0:-1#150")]
    [InlineData("0:-1#101", null)]
    public async Task ALateResponseWithoutAnIdMattersOnlyIfItIsAhead(string late, string? expectedSent)
    {
        var pipeline = new ScriptedPipeline();
        var pending = CreatePending();
        var missing = pipeline.ReadAsync(pending.Task);

        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        pending.SetResult(new Answer(late, OwnerId: null, HttpStatusCode.NotFound));
        _ = await missing.WaitAsync(s_limit, TestContext.Current.CancellationToken);

        _ = await pipeline.ReadAsync("0:-1#150", "0:-1#100", carriedOwner: ResourceIds.First);
        Assert.Equal(expectedSent, pipeline.SentToken);
    }

    [Fact]
    public async Task ANewContainerDoesNotWaitForProgressSeenBeforeTheFirstId()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100", status: HttpStatusCode.NotFound);
        pipeline.OwnerId = ResourceIds.Old;
        _ = await pipeline.ReadAsync(null, "0:-1#50");

        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync(null, "0:-1#1");

        _ = await pipeline.ReadAsync("0:-1#2", "0:-1#2", carriedOwner: ResourceIds.New);
        Assert.Equal("0:-1#2", pipeline.SentToken);
    }

    [Fact]
    public async Task ALateResponseWithoutAnIdIsNotTakenForTheFirstKnownContainer()
    {
        var pipeline = new ScriptedPipeline();
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, "0:-1#1");
        pending.SetResult(new Answer("0:-1#100", OwnerId: null));

        // The caller gets the known container's progress, without the token that may be another's.
        Assert.Equal("0:-1#1", await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: ResourceIds.First);
        Assert.Null(pipeline.SentToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ALateResponseWithoutAnIdBelongsToTheContainerThatWasKnownAtTheRequest(string? missingOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync(null, "0:-1#1");
        pending.SetResult(new Answer("0:-1#101", missingOwner));

        Assert.Equal("0:-1#1", await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: ResourceIds.New);
        Assert.Equal("0:-1#1", pipeline.SentToken);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotModified, null, "0:-1#101")]
    [InlineData(HttpStatusCode.NotFound, null, "0:-1#101")]
    [InlineData(HttpStatusCode.Conflict, null, "0:-1#101")]
    [InlineData(HttpStatusCode.PreconditionFailed, null, "0:-1#101")]
    [InlineData(HttpStatusCode.NotFound, "1002", "0:-1#100")]
    [InlineData(HttpStatusCode.TooManyRequests, null, "0:-1#100")]
    public async Task AResponseWithoutAnItemCountsAsProgressOnlyIfTheReplicaAnswered(
        HttpStatusCode status,
        string? substatus,
        string expected)
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        _ = await pipeline.ReadAsync(null, "0:-1#101", status: status, substatus: substatus);
        _ = await pipeline.ReadAsync(null, string.Empty, status: status, substatus: substatus);

        _ = await pipeline.ReadAsync("0:-1#10", "0:-1#100");

        Assert.Equal(expected, pipeline.SentToken);
    }

    [Fact]
    public async Task DeletingAContainerForgetsItsProgress()
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer(null, ResourceIds.Old, HttpStatusCode.NoContent)));

        Assert.Null(await pipeline.ReadAsync("0:-1#100", "0:-1#101", carriedOwner: ResourceIds.Old));
        Assert.Null(pipeline.SentToken);

        pipeline.OwnerId = ResourceIds.New;
        Assert.Equal("0:-1#1", await pipeline.ReadAsync(null, "0:-1#1"));
        pending.SetResult(new Answer("0:-1#150", ResourceIds.Old));

        Assert.Equal("0:-1#1", await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: ResourceIds.New);
        Assert.Equal("0:-1#1", pipeline.SentToken);
    }

    [Fact]
    public async Task ATokenOfADeletedContainerIsNotReturnedWithAResponseThatHasNoId()
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer(null, ResourceIds.Old, HttpStatusCode.NoContent)));

        pipeline.OwnerId = null;
        Assert.Equal("0:-1#1", await pipeline.ReadAsync("0:-1#100", "0:-1#1", carriedOwner: ResourceIds.Old));
        Assert.Null(pipeline.SentToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ResourceIds.Old)]
    public async Task ATokenThatMayBeFromADeletedContainerIsLeftToTheSdk(string? carriedOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer(null, ResourceIds.Old, HttpStatusCode.NoContent)));

        // The container is created again. This client has not seen its ID yet, but another process has.
        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync("0:-1#100", "0:-1#1", carriedOwner);
        Assert.Null(pipeline.SentToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ResourceIds.Old)]
    public async Task ALateDeletionDoesNotForgetTheNewContainer(string? deletedOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = CreatePending();
        var deletion = pipeline.DeleteContainerAsync(pending.Task);

        pipeline.OwnerId = ResourceIds.New;
        Assert.Equal("0:-1#5", await pipeline.ReadAsync(null, "0:-1#5"));
        pending.SetResult(new Answer(null, deletedOwner, HttpStatusCode.NoContent));
        await deletion.WaitAsync(s_limit, TestContext.Current.CancellationToken);

        Assert.Equal("0:-1#5,1:-1#2", await pipeline.ReadAsync("0:-1#1", "1:-1#2", carriedOwner: ResourceIds.New));
        Assert.Equal("0:-1#5", pipeline.SentToken);
    }

    [Fact]
    public async Task ALateFirstResponseDoesNotRetireTheContainerThatAnsweredBeforeIt()
    {
        var pipeline = new ScriptedPipeline();
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        // The container is created again before the first response arrives.
        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync(null, "0:-1#5");
        pending.SetResult(new Answer("0:-1#100", ResourceIds.Old));
        Assert.Equal("0:-1#5", await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));

        Assert.Equal("0:-1#8", await pipeline.ReadAsync("0:-1#7", "0:-1#8", carriedOwner: ResourceIds.New));
        Assert.Equal("0:-1#7", pipeline.SentToken);
    }

    [Fact]
    public async Task ANewRequestSettlesWhichContainerIsCurrent()
    {
        var pipeline = new ScriptedPipeline();
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        // Here the first response to arrive is the one from the container that was replaced.
        pipeline.OwnerId = ResourceIds.Old;
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        pending.SetResult(new Answer("0:-1#5", ResourceIds.New));
        _ = await late.WaitAsync(s_limit, TestContext.Current.CancellationToken);

        pipeline.OwnerId = ResourceIds.New;
        Assert.Equal("0:-1#6", await pipeline.ReadAsync(null, "0:-1#6"));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#6", carriedOwner: ResourceIds.New);
        Assert.Equal("0:-1#6", pipeline.SentToken);
    }

    [Fact]
    public async Task ALateResponseWithNeitherTokenNorIdChangesNothing()
    {
        var pipeline = new ScriptedPipeline();
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, "0:-1#5");
        pending.SetResult(new Answer(null, OwnerId: null, HttpStatusCode.NotFound));
        _ = await late.WaitAsync(s_limit, TestContext.Current.CancellationToken);

        _ = await pipeline.ReadAsync("0:-1#7", "0:-1#7", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#7", pipeline.SentToken);
    }

    [Theory]
    [InlineData(ResourceIds.First)]
    [InlineData(null)]
    public async Task TheCarriedRangesAreReturnedWithAResponseThatHasNoToken(string? responseOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = responseOwner };

        using var response = await pipeline.SendReadAsync(
            "1:-1#55", ResourceIds.First, new Answer(null, responseOwner, HttpStatusCode.NotFound));
        Assert.Equal("1:-1#55", response.Headers.Session);
        Assert.Equal(ResourceIds.First, response.Headers.GetSessionTokenOwner());

        // They are still not the client's own progress.
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#1", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#1", pipeline.SentToken);
    }

    [Fact]
    public async Task TheCarriedRangesAreReturnedWhenTheSdkIsInControl()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        pipeline.OwnerId = ResourceIds.First;
        _ = await pipeline.ReadAsync(null, "0:-1#50");

        var token = await pipeline.ReadAsync("1:-1#55", "0:-1#51", carriedOwner: ResourceIds.First);

        Assert.Null(pipeline.SentToken);
        Assert.Equal("0:-1#51,1:-1#55", token);
    }

    [Theory]
    [InlineData("M:7903", ResourceIds.Database)]
    [InlineData("M:7903", ResourceIds.First)]
    [InlineData("M:7903", null)]
    [InlineData("0:-1#7903", ResourceIds.Database)]
    public async Task AResponseAboutTheContainerItselfIsNotItemProgress(string token, string? responseOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.First };
        _ = await pipeline.ReadAsync(null, "0:-1#100");

        using (var response = await pipeline.SendAsync(
            HttpMethod.Get, ScriptedPipeline.ContainerPath, null, null, Task.FromResult(new Answer(token, responseOwner))))
        {
            Assert.Equal(token, response.Headers.Session);
        }

        _ = await pipeline.ReadAsync("0:-1#150", "0:-1#150", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#150", pipeline.SentToken);
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#150", carriedOwner: ResourceIds.First);
        Assert.Equal("0:-1#150", pipeline.SentToken);
    }

    [Fact]
    public async Task ADeletionThatNamesOnlyTheDatabaseForgetsTheContainer()
    {
        var pipeline = new ScriptedPipeline { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer("M:7851", ResourceIds.Database, HttpStatusCode.NoContent)));

        Assert.Null(await pipeline.ReadAsync("0:-1#100", "0:-1#101", carriedOwner: ResourceIds.Old));
        Assert.Null(pipeline.SentToken);
    }

    private static TaskCompletionSource<Answer> CreatePending()
    {
        return new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
