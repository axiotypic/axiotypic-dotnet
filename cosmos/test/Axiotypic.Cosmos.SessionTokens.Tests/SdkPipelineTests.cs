// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    [InlineData(true, "1:-1#5", "deleted", "0:-1#100", "0:-1#100")]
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

        var options = new ItemRequestOptions { SessionToken = carried };
        options.SetSessionTokenOwner(carriedOwner);
        using var second = await ReadAsync(container, options);

        Assert.Equal(expectedSent, gateway.SentToken);
        Assert.Equal(expectedReturned, second.Headers.Session);
        Assert.Equal(FakeGateway.OwnerId, second.Headers.GetSessionTokenOwner());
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

    private static async Task<ResponseMessage> ReadAsync(Container container, ItemRequestOptions? options)
    {
        // The SDK retries some failures for a long time.
        var response = await container
            .ReadItemStreamAsync(
                "order-1", new PartitionKey("order-1"), options, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken)
            .ConfigureAwait(false);

        Assert.True(response.IsSuccessStatusCode, response.ErrorMessage);
        return response;
    }
}
