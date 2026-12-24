// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class DeletedContainerTests
{
    private static readonly Task<Answer> Deleted =
        Task.FromResult(new Answer(null, ResourceIds.Old, HttpStatusCode.NoContent));

    [Fact]
    public async Task OnlyTheLastDeletedContainersAreRemembered()
    {
        var pipeline = new ScriptedPipeline(maxDeletedContainers: 2) { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100", container: "kept");

        foreach (var container in new[] { "a", "b", "c", "d" })
        {
            _ = await pipeline.ReadAsync(null, "0:-1#100", container: container);
            await pipeline.DeleteContainerAsync(Deleted, container);
        }

        Assert.Equal(3, pipeline.ContainerCount);

        // The container that was not deleted still has its progress.
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#100", ResourceIds.Old, "kept");
        Assert.Equal("0:-1#100", pipeline.SentToken);

        // A token from one that is remembered is still recognized.
        _ = await pipeline.ReadAsync("0:-1#100", "0:-1#1", ResourceIds.Old, "d");
        Assert.Null(pipeline.SentToken);
    }

    [Fact]
    public async Task AContainerThatWasCreatedAgainIsKept()
    {
        var pipeline = new ScriptedPipeline(maxDeletedContainers: 1) { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        await pipeline.DeleteContainerAsync(Deleted);

        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync(null, "0:-1#5");

        pipeline.OwnerId = ResourceIds.Old;
        _ = await pipeline.ReadAsync(null, "0:-1#100", container: "other");
        await pipeline.DeleteContainerAsync(Deleted, "other");
        Assert.Equal(2, pipeline.ContainerCount);

        pipeline.OwnerId = ResourceIds.New;
        _ = await pipeline.ReadAsync("0:-1#1", "0:-1#5", ResourceIds.New);
        Assert.Equal("0:-1#5", pipeline.SentToken);

        // It can be removed after a second deletion.
        await pipeline.DeleteContainerAsync(
            Task.FromResult(new Answer(null, ResourceIds.New, HttpStatusCode.NoContent)));
        Assert.Equal(1, pipeline.ContainerCount);
    }

    [Fact]
    public async Task ADeletedContainerIsKeptUntilItsRequestsEnd()
    {
        var pipeline = new ScriptedPipeline(maxDeletedContainers: 1) { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        var pending = new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = pipeline.ReadAsync(pending.Task);
        await pipeline.DeleteContainerAsync(Deleted);

        await ReadAndDeleteAsync(pipeline, "a");
        Assert.Equal(2, pipeline.ContainerCount);

        // The late response is from the deleted container, so it must not count as progress.
        pending.SetResult(new Answer("0:-1#100", ResourceIds.Old));
        _ = await late.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        _ = await pipeline.ReadAsync("0:-1#100", "0:-1#1", ResourceIds.Old);
        Assert.Null(pipeline.SentToken);

        await ReadAndDeleteAsync(pipeline, "b");
        await ReadAndDeleteAsync(pipeline, "c");
        Assert.Equal(1, pipeline.ContainerCount);
    }

    [Fact]
    public async Task ARequestThatFailsDoesNotKeepADeletedContainer()
    {
        var pipeline = new ScriptedPipeline(maxDeletedContainers: 1) { OwnerId = ResourceIds.Old };
        _ = await pipeline.ReadAsync(null, "0:-1#100");
        _ = await Assert.ThrowsAsync<HttpRequestException>(
            () => pipeline.ReadAsync(Task.FromException<Answer>(new HttpRequestException())));
        await pipeline.DeleteContainerAsync(Deleted);

        _ = await pipeline.ReadAsync(null, "0:-1#100", container: "other");
        await pipeline.DeleteContainerAsync(Deleted, "other");
        Assert.Equal(1, pipeline.ContainerCount);
    }

    [Fact]
    public async Task RequestsAndDeletionsCanOverlap()
    {
        var token = TestContext.Current.CancellationToken;
        var handler = new CosmosSessionTokenHandler
        {
            InnerHandler = new OverlappingTerminal(),
            MaxDeletedContainers = 2,
        };

        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(
            async () =>
            {
                for (var i = 0; i < 5_000; i++)
                {
                    var method = (i + worker) % 3 == 0 ? HttpMethod.Delete : HttpMethod.Get;
                    var path = $"dbs/shop/colls/c{(i * 7 + worker) % 10}" + (method == HttpMethod.Get ? "/docs/x" : "");
                    using var request = new RequestMessage(method, new Uri(path, UriKind.Relative));
                    using var response = await handler.SendAsync(request, token).ConfigureAwait(false);
                }
            },
            token))).WaitAsync(TimeSpan.FromSeconds(30), token);

        // With no requests left, deletions bring the number down to the limit.
        for (var i = 0; i < 10; i++)
        {
            using var read = new RequestMessage(
                HttpMethod.Get, new Uri($"dbs/shop/colls/c{i}/docs/x", UriKind.Relative));
            using var readResponse = await handler.SendAsync(read, token);
            using var delete = new RequestMessage(
                HttpMethod.Delete, new Uri($"dbs/shop/colls/c{i}", UriKind.Relative));
            using var deleteResponse = await handler.SendAsync(delete, token);
        }

        Assert.InRange(handler.ContainerCount, 1, 3);
    }

    private static async Task ReadAndDeleteAsync(ScriptedPipeline pipeline, string container)
    {
        _ = await pipeline.ReadAsync(null, "0:-1#100", container: container).ConfigureAwait(false);
        await pipeline.DeleteContainerAsync(Deleted, container).ConfigureAwait(false);
    }

    private sealed class OverlappingTerminal : RequestHandler
    {
        private int _next;

        public override async Task<ResponseMessage> SendAsync(
            RequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Yield();
            var id = Interlocked.Increment(ref _next);

            // Each response has a new container ID, so none is ignored as a late one from a deleted container.
            byte[] bytes = [1, 0, 0, 1, 0x80, (byte)(id >> 16), (byte)(id >> 8), (byte)id];

            return new Answer("0:-1#1", Convert.ToBase64String(bytes).Replace('/', '-')).ToResponse();
        }
    }
}
