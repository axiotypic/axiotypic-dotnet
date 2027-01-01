// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Cosmos.Fluent;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// Runs the handler inside the real SDK.
/// </summary>
public sealed class SdkPipelineTests
{
    [Theory]
    [InlineData(false, "1:-1#5", FakeGateway.OwnerId, "1:-1#5", "0:-1#100")]
    [InlineData(false, "0:-1#90", FakeGateway.OwnerId, "0:-1#90", "0:-1#100")]
    [InlineData(true, "1:-1#5", FakeGateway.OwnerId, "0:-1#100,1:-1#5", "0:-1#100,1:-1#5")]
    [InlineData(true, "0:-1#90", FakeGateway.OwnerId, "0:-1#100", "0:-1#100")]
    [InlineData(true, "1:-1#5", ResourceIds.Old, "0:-1#100", "0:-1#100")]
    [InlineData(true, "0:-1#999", ResourceIds.Old, "0:-1#100", "0:-1#100")]
    [InlineData(true, "1:-1#5", null, "0:-1#100", "0:-1#100")]
    public async Task ACarriedTokenAddsToTheSdksSessionOnlyWithTheHandler(
        bool merges,
        string carried,
        string? carriedOwner,
        string expectedSent,
        string expectedReturned)
    {
        using var gateway = new FakeGateway();
        var clientOptions = FakeGateway.CreateOptions(gateway);

        if (merges)
        {
            _ = clientOptions.AddSessionTokenMerging();
        }

        using var client = FakeGateway.CreateClient(clientOptions);
        var container = client.GetContainer("shop", "orders");
        using var first = await ReadAsync(container, options: null);
        Assert.Equal(FakeGateway.OwnerId, first.Headers.GetSessionTokenOwner());

        var options = new ItemRequestOptions { SessionToken = carried };
        options.SetSessionTokenOwner(carriedOwner);
        using var second = await ReadAsync(container, options);

        Assert.Equal(expectedSent, gateway.SentToken);
        Assert.Equal(expectedReturned, second.Headers.Session);
        Assert.Equal(FakeGateway.OwnerId, second.Headers.GetSessionTokenOwner());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProgressThatAnotherProcessSavedIsAMinimumForTheNextRead(bool hasSeenContainer)
    {
        using var firstGateway = new FakeGateway { Lsn = 120 };
        using var firstClient = FakeGateway.CreateClient(
            FakeGateway.CreateOptions(firstGateway).AddSessionTokenMerging());
        using var written = await ReadAsync(firstClient.GetContainer("shop", "orders"), options: null);
        var saved = JsonSerializer.Serialize(CosmosSessionProgress.FromHeaders(written.Headers));

        using var gateway = new FakeGateway { Lsn = 100 };
        var (sent, next) = await CarryAsync(
            gateway, JsonSerializer.Deserialize<CosmosSessionProgress>(saved), hasSeenContainer);

        Assert.Equal("0:-1#120", sent);
        Assert.Equal(new CosmosSessionProgress("0:-1#120", FakeGateway.OwnerId), next);
    }

    [Theory]
    [InlineData("0:-1#999", ResourceIds.Old)]
    [InlineData("0:-1#999", null)]
    [InlineData(null, FakeGateway.OwnerId)]
    [InlineData(null, null)]
    public async Task ProgressThatDoesNotApplyLeavesTheRequestToTheSdksSession(string? token, string? owner)
    {
        using var gateway = new FakeGateway { Lsn = 100 };

        var (sent, next) = await CarryAsync(gateway, new CosmosSessionProgress(token, owner), hasSeenContainer: true);

        Assert.Equal("0:-1#100", sent);
        Assert.Equal(new CosmosSessionProgress("0:-1#100", FakeGateway.OwnerId), next);
    }

    // The README says to discard the progress of a container that was deleted, because of this.
    [Fact]
    public async Task AClientThatHasNotSeenTheNewContainerSendsTheOldToken()
    {
        using var gateway = new FakeGateway { Lsn = 100 };

        var (sent, next) = await CarryAsync(
            gateway, new CosmosSessionProgress("0:-1#999", ResourceIds.Old), hasSeenContainer: false);

        Assert.Equal("0:-1#999", sent);
        Assert.Equal(new CosmosSessionProgress("0:-1#100", FakeGateway.OwnerId), next);
    }

    // The SDK copies the properties to the request, and the copy compares names exactly.
    [Fact]
    public async Task ANameInAnotherCaseIsNotAnOwnerInARequest()
    {
        using var gateway = new FakeGateway();
        using var client = FakeGateway.CreateClient(FakeGateway.CreateOptions(gateway).AddSessionTokenMerging());
        var container = client.GetContainer("shop", "orders");
        using var first = await ReadAsync(container, options: null);

        using var second = await ReadAsync(container, new ItemRequestOptions
        {
            SessionToken = "0:-1#999",
            Properties = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                [CosmosSessionTokenHandler.OwnerPropertyName.ToUpperInvariant()] = FakeGateway.OwnerId,
            },
        });

        Assert.Equal("0:-1#100", gateway.SentToken);
    }

    [Theory]
    [InlineData(null, "0:-1#200")]
    [InlineData("0:-1#90", "0:-1#200")]
    [InlineData("0:-1#250", "0:-1#250")]
    public async Task AnItemThatHasNotChangedStillShowsProgress(string? carried, string expectedSent)
    {
        using var gateway = new FakeGateway();
        using var client = FakeGateway.CreateClient(FakeGateway.CreateOptions(gateway).AddSessionTokenMerging());
        var container = client.GetContainer("shop", "orders");
        using var first = await ReadAsync(container, options: null);

        gateway.Lsn = 200;
        using var unchanged = await ReadAsync(container, new ItemRequestOptions { IfNoneMatchEtag = "\"1\"" });
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);

        var options = new ItemRequestOptions { SessionToken = carried };
        options.SetSessionTokenOwner(FakeGateway.OwnerId);
        using var next = await ReadAsync(container, options);

        Assert.Equal(expectedSent, gateway.SentToken);
    }

    [Fact]
    public async Task AMissingItemBeforeTheFirstIdDoesNotStopMerging()
    {
        using var gateway = new FakeGateway();
        using var client = FakeGateway.CreateClient(FakeGateway.CreateOptions(gateway).AddSessionTokenMerging());
        var container = client.GetContainer("shop", "orders");

        using var missing = await container.ReadItemStreamAsync(
            "missing", new PartitionKey("missing"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Null(missing.Headers.GetSessionTokenOwner());
        using var found = await ReadAsync(container, options: null);

        var options = new ItemRequestOptions { SessionToken = "0:-1#150" };
        options.SetSessionTokenOwner(FakeGateway.OwnerId);
        using var next = await ReadAsync(container, options);

        Assert.Equal("0:-1#150", gateway.SentToken);
    }

    [Fact]
    public async Task ReadingOrReplacingTheContainerLeavesItemProgressAlone()
    {
        using var gateway = new FakeGateway();
        using var client = FakeGateway.CreateClient(FakeGateway.CreateOptions(gateway).AddSessionTokenMerging());
        var container = client.GetContainer("shop", "orders");
        using var first = await ReadAsync(container, options: null);

        using var read = await container.ReadContainerStreamAsync(
            cancellationToken: TestContext.Current.CancellationToken);
        using var replaced = await container.ReplaceContainerStreamAsync(
            new ContainerProperties("orders", "/id"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("M:7903", replaced.Headers.Session);

        var options = new ItemRequestOptions { SessionToken = "0:-1#150" };
        options.SetSessionTokenOwner(FakeGateway.OwnerId);
        using var next = await ReadAsync(container, options);

        Assert.Equal("0:-1#150", gateway.SentToken);
    }

    // The SDK's names for these headers are internal. With a wrong one, the handler would quietly do less.
    [Theory]
    [InlineData("HttpConstants+HttpHeaders", "OwnerId", CosmosSessionTokenHandler.OwnerHeader)]
    [InlineData("HttpConstants+HttpHeaders", "SessionToken", CosmosSessionTokenHandler.SessionHeader)]
    [InlineData("WFConstants+BackendHeaders", "SubStatus", CosmosSessionTokenHandler.SubstatusHeader)]
    public void HeaderNamesAreTheSdksOwn(string type, string field, string name)
    {
        var constants = SdkInternals.Direct.GetType($"Microsoft.Azure.Documents.{type}", throwOnError: true)!;

        Assert.Equal(constants.GetField(field)!.GetRawConstantValue(), name);
    }

    [Fact]
    public void TwoClientsCannotShareAHandler()
    {
        using var gateway = new FakeGateway();
        var options = FakeGateway.CreateOptions(gateway).AddSessionTokenMerging();
        using var client = FakeGateway.CreateClient(options);

        _ = Assert.ThrowsAny<ArgumentException>(() => FakeGateway.CreateClient(options));
    }

    [Fact]
    public void AClientBuilderTakesTheHandler()
    {
        using var client = new CosmosClientBuilder("https://cosmos.test/", Convert.ToBase64String("not a real key"u8))
            .AddCustomHandlers(new CosmosSessionTokenHandler())
            .Build();

        _ = Assert.IsType<CosmosSessionTokenHandler>(Assert.Single(client.ClientOptions.CustomHandlers));
    }

    // The README says that bulk operations cannot carry a token.
    [Fact]
    public async Task ABulkOperationCannotCarryAToken()
    {
        using var gateway = new FakeGateway();
        var options = FakeGateway.CreateOptions(gateway).AddSessionTokenMerging();
        options.AllowBulkExecution = true;
        using var client = FakeGateway.CreateClient(options);

        var container = client.GetContainer("shop", "orders");
        var withOwner = new ItemRequestOptions();
        withOwner.SetSessionTokenOwner(FakeGateway.OwnerId);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(container, withOwner));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ReadAsync(container, new ItemRequestOptions { SessionToken = "0:-1#1" }));
    }

    [Fact]
    public async Task ABulkOperationAcceptsOptionsWhoseOwnerWasCleared()
    {
        using var gateway = new FakeGateway();
        var clientOptions = FakeGateway.CreateOptions(gateway).AddSessionTokenMerging();
        clientOptions.AllowBulkExecution = true;
        using var client = FakeGateway.CreateClient(clientOptions);
        var container = client.GetContainer("shop", "orders");

        var cleared = new ItemRequestOptions();
        cleared.SetSessionTokenOwner(null);
        var setThenCleared = new ItemRequestOptions();
        setThenCleared.SetSessionTokenOwner(FakeGateway.OwnerId);
        setThenCleared.SetSessionTokenOwner(string.Empty);

        // The SDK checks the options before it sends a batch. The gateway refuses every batch, so an operation whose
        // options pass the check gets that answer.
        foreach (var options in new[] { new ItemRequestOptions(), cleared, setThenCleared })
        {
            var before = gateway.Batches;
            using var response = await container
                .ReadItemStreamAsync(
                    "order-1", new PartitionKey("order-1"), options, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(before + 1, gateway.Batches);
        }
    }

    // The README says to use new options in this case.
    [Fact]
    public async Task ABulkOperationRefusesAnyOtherProperties()
    {
        using var gateway = new FakeGateway();
        var clientOptions = FakeGateway.CreateOptions(gateway);
        clientOptions.AllowBulkExecution = true;
        using var client = FakeGateway.CreateClient(clientOptions);

        foreach (var properties in new[] { [], new Dictionary<string, object> { ["mine"] = 1 } })
        {
            var options = new ItemRequestOptions { Properties = properties };
            options.SetSessionTokenOwner(null);

            _ = await Assert.ThrowsAsync<InvalidOperationException>(
                () => ReadAsync(client.GetContainer("shop", "orders"), options));
            Assert.Equal(0, gateway.Batches);
        }
    }

    private static async Task<(string? Sent, CosmosSessionProgress Next)> CarryAsync(
        FakeGateway gateway, CosmosSessionProgress progress, bool hasSeenContainer)
    {
        using var client = FakeGateway.CreateClient(FakeGateway.CreateOptions(gateway).AddSessionTokenMerging());
        var container = client.GetContainer("shop", "orders");

        if (hasSeenContainer)
        {
            using var first = await ReadAsync(container, options: null).ConfigureAwait(false);
        }

        var options = new ItemRequestOptions();
        options.SetSessionProgress(progress);
        using var response = await ReadAsync(container, options).ConfigureAwait(false);

        return (gateway.SentToken, progress.Advance(response.Headers));
    }

    private static async Task<ResponseMessage> ReadAsync(Container container, ItemRequestOptions? options)
    {
        // The SDK retries some failures for a long time.
        var response = await container
            .ReadItemStreamAsync(
                "order-1", new PartitionKey("order-1"), options, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken)
            .ConfigureAwait(false);

        Assert.True(
            response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotModified, response.ErrorMessage);

        return response;
    }
}
