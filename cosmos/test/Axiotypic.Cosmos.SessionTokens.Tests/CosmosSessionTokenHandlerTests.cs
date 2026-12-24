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
        var pipeline = new ScriptedPipeline { OwnerId = "first" };
        _ = await pipeline.ReadAsync(null, "0:-1#50,1:-1#60");

        var token = await pipeline.ReadAsync("malformed", "0:-1#55", carriedOwner: "first");

        Assert.Null(pipeline.SentToken);
        Assert.Equal("0:-1#55,1:-1#60", token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other")]
    public async Task ATokenWithoutTheContainersIdIsDroppedOnceTheIdIsKnown(string? carriedOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = "first" };
        _ = await pipeline.ReadAsync("0:-1#5", "0:-1#10", carriedOwner);
        Assert.Equal("0:-1#5", pipeline.SentToken);

        var token = await pipeline.ReadAsync("1:-1#5", "0:-1#11", carriedOwner);
        Assert.Null(pipeline.SentToken);
        Assert.Equal("0:-1#11", token);
    }

    [Fact]
    public async Task AContainerWithANewIdStartsAgain()
    {
        var pipeline = new ScriptedPipeline { OwnerId = "old" };
        _ = await pipeline.ReadAsync(null, "0:-1#100,1:-1#200");

        pipeline.OwnerId = "new";
        Assert.Equal("0:-1#1", await pipeline.ReadAsync(null, "0:-1#1"));

        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: "new");
        Assert.Equal("0:-1#1", pipeline.SentToken);

        _ = await pipeline.ReadAsync("0:-1#100", "0:-1#2", carriedOwner: "old");
        Assert.Null(pipeline.SentToken);

        // A late response from the old container changes nothing.
        pipeline.OwnerId = "old";
        Assert.Equal("0:-1#2", await pipeline.ReadAsync(null, "0:-1#101"));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#101", carriedOwner: "new");
        Assert.Equal("0:-1#2", pipeline.SentToken);
    }

    [Fact]
    public async Task ALateResponseFromAnOldContainerHasNoTokenIfTheNewOnesCannotBeRead()
    {
        var pipeline = new ScriptedPipeline { OwnerId = "old" };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        pipeline.OwnerId = "new";
        _ = await pipeline.ReadAsync(null, "future-token");

        pipeline.OwnerId = "old";
        Assert.Null(await pipeline.ReadAsync(null, "0:-1#101"));
    }

    [Fact]
    public async Task ProgressSeenBeforeTheIdWasKnownLeavesTheContainerToTheSdk()
    {
        var pipeline = new ScriptedPipeline();
        _ = await pipeline.ReadAsync(null, "0:-1#100");

        pipeline.OwnerId = "first";
        Assert.Equal("0:-1#1", await pipeline.ReadAsync(null, "0:-1#1"));

        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: "first");
        Assert.Null(pipeline.SentToken);
    }

    [Fact]
    public async Task ALateResponseWithoutAnIdIsNotTakenForTheFirstKnownContainer()
    {
        var pipeline = new ScriptedPipeline();
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        pipeline.OwnerId = "first";
        _ = await pipeline.ReadAsync(null, "0:-1#1");
        pending.SetResult(new Answer("0:-1#100", OwnerId: null));

        Assert.Null(await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: "first");
        Assert.Null(pipeline.SentToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ALateResponseWithoutAnIdBelongsToTheContainerThatWasKnownAtTheRequest(string? missingOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = "old" };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        pipeline.OwnerId = "new";
        _ = await pipeline.ReadAsync(null, "0:-1#1");
        pending.SetResult(new Answer("0:-1#101", missingOwner));

        Assert.Equal("0:-1#1", await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: "new");
        Assert.Equal("0:-1#1", pipeline.SentToken);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, null, "0:-1#101")]
    [InlineData(HttpStatusCode.Conflict, null, "0:-1#101")]
    [InlineData(HttpStatusCode.PreconditionFailed, null, "0:-1#101")]
    [InlineData(HttpStatusCode.NotFound, "1002", "0:-1#100")]
    [InlineData(HttpStatusCode.TooManyRequests, null, "0:-1#100")]
    public async Task AFailureCountsAsProgressOnlyIfTheReplicaAnswered(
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
        var pipeline = new ScriptedPipeline { OwnerId = "old" };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = CreatePending();
        var late = pipeline.ReadAsync(pending.Task);

        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer(null, "old", HttpStatusCode.NoContent)));

        Assert.Null(await pipeline.ReadAsync("0:-1#100", "0:-1#101", carriedOwner: "old"));
        Assert.Null(pipeline.SentToken);

        pipeline.OwnerId = "new";
        Assert.Equal("0:-1#1", await pipeline.ReadAsync(null, "0:-1#1"));
        pending.SetResult(new Answer("0:-1#150", "old"));

        Assert.Equal("0:-1#1", await late.WaitAsync(s_limit, TestContext.Current.CancellationToken));
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#2", carriedOwner: "new");
        Assert.Equal("0:-1#1", pipeline.SentToken);
    }

    [Fact]
    public async Task ATokenOfADeletedContainerIsNotReturnedWithAResponseThatHasNoId()
    {
        var pipeline = new ScriptedPipeline { OwnerId = "old" };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer(null, "old", HttpStatusCode.NoContent)));

        pipeline.OwnerId = null;
        Assert.Equal("0:-1#1", await pipeline.ReadAsync("0:-1#100", "0:-1#1", carriedOwner: "old"));
        Assert.Null(pipeline.SentToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("old")]
    public async Task ALateDeletionDoesNotForgetTheNewContainer(string? deletedOwner)
    {
        var pipeline = new ScriptedPipeline { OwnerId = "old" };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = CreatePending();
        var deletion = pipeline.DeleteContainerAsync(pending.Task);

        pipeline.OwnerId = "new";
        Assert.Equal("0:-1#5", await pipeline.ReadAsync(null, "0:-1#5"));
        pending.SetResult(new Answer(null, deletedOwner, HttpStatusCode.NoContent));
        await deletion.WaitAsync(s_limit, TestContext.Current.CancellationToken);

        Assert.Equal("0:-1#5,1:-1#2", await pipeline.ReadAsync("0:-1#1", "1:-1#2", carriedOwner: "new"));
        Assert.Equal("0:-1#5", pipeline.SentToken);
    }

    private static TaskCompletionSource<Answer> CreatePending()
    {
        return new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
