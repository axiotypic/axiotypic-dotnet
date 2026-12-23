// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed partial class ChangeFeedItemTests
{
    [Fact]
    public void DeserializesTheDocument()
    {
        var item = Item("""{ "id": "order-1", "total": 12.50 }""");

        Assert.Equal(new Order("order-1", 12.50m), item.Deserialize(OrderContext.Default.Order));
        Assert.Equal(new Order("order-1", 12.50m), item.Deserialize<Order>(JsonSerializerOptions.Web));
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "total": "many" }""")]
    [InlineData("""{ "id": 1, "total": 12.50 }""")]
    [InlineData("""{ "id": "\ud800", "total": 12.50 }""")]
    [InlineData("""{ "id": "order-1", "total": 12.50, "\ud800": 1 }""")]
    [InlineData("null")]
    public void TreatsADocumentThatDoesNotFitAsAPermanentFailure(string json)
    {
        var item = Item(json);

        AssertPermanent(() => item.Deserialize(OrderContext.Default.Order));
        AssertPermanent(() => item.Deserialize<Order>(JsonSerializerOptions.Web));
    }

    private static void AssertPermanent(Func<object> deserialize)
    {
        var exception = Assert.Throws<ChangeFeedItemException>(deserialize);

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, exception.Kind);
        Assert.StartsWith("The document cannot be read as Order: ", exception.Message, StringComparison.Ordinal);
    }

    private static ChangeFeedItem Item(string json)
    {
        return new ChangeFeedItem(JsonElement.Parse(json), new ChangeFeedItemProvenance
        {
            DatabaseName = "shop",
            ContainerName = "orders",
            Partition = "customer-1",
            Id = "order-1",
        });
    }

    internal sealed record Order(string Id, decimal Total);

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(Order))]
    internal sealed partial class OrderContext : JsonSerializerContext;
}
