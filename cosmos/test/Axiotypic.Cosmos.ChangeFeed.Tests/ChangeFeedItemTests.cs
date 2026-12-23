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

    // System.Text.Json does not report this as a JsonException.
    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "id": "order-1" }""")]
    [InlineData("""{ "id": "order-1", "\ud800": 1 }""")]
    public void TreatsADocumentWithoutATypeDiscriminatorAsAPermanentFailure(string json)
    {
        var item = Item(json);

        AssertPermanent(() => item.Deserialize(OrderContext.Default.OrderEvent), nameof(OrderEvent));
        AssertPermanent(() => item.Deserialize<OrderEvent>(JsonSerializerOptions.Web), nameof(OrderEvent));
    }

    // Each would fail for every document, so they must not all be quarantined.
    [Fact]
    public void DoesNotBlameTheDocumentForATypeThatIsSetUpWrongly()
    {
        var item = Item("""{ "id": "order-1", "kind": "x" }""");

        _ = Assert.Throws<InvalidOperationException>(() => item.Deserialize<TwoOfOneName>(options: null));
        _ = Assert.Throws<InvalidOperationException>(() => item.Deserialize<TwoOfOneName>(new JsonSerializerOptions()));

        // The parameter does not have the name of a property.
        _ = Assert.Throws<InvalidOperationException>(() => item.Deserialize<Unbound>(JsonSerializerOptions.Web));
        _ = Assert.Throws<InvalidOperationException>(() => item.Deserialize(OrderContext.Default.Unbound));

        _ = Assert.Throws<NotSupportedException>(() => item.Deserialize<NoDerivedType>(JsonSerializerOptions.Web));
        _ = Assert.Throws<NotSupportedException>(() => item.Deserialize(OrderContext.Default.NoDerivedType));
        _ = Assert.Throws<NotSupportedException>(() => item.Deserialize<NoDiscriminator>(JsonSerializerOptions.Web));

        // It can be read without a discriminator, but not with a property of this type.
        _ = Assert.Throws<NotSupportedException>(() => item.Deserialize<UnsupportedProperty>(JsonSerializerOptions.Web));
    }

    // The serializer throws the same exception as for a document without a discriminator. This document has one, and
    // AllowOutOfOrderMetadataProperties lets the serializer find it.
    [Fact]
    public void DoesNotBlameTheDocumentForADiscriminatorThatIsNotFirst()
    {
        var item = Item("""{ "id": "order-1", "_t": "placed", "total": 12.50 }""");

        _ = Assert.Throws<NotSupportedException>(() => item.Deserialize<OrderEvent>(JsonSerializerOptions.Web));
        _ = Assert.Throws<NotSupportedException>(() => item.Deserialize(OrderContext.Default.OrderEvent));

        var options = new JsonSerializerOptions(JsonSerializerOptions.Web) { AllowOutOfOrderMetadataProperties = true };
        Assert.Equal(new OrderPlaced(12.50m), item.Deserialize<OrderEvent>(options));
    }

    [Fact]
    public void LeavesWhatAConstructorThrowsToTheClassifier()
    {
        var item = Item("""{ "_t": "placed", "total": -1 }""");

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => item.Deserialize<OrderEvent>(JsonSerializerOptions.Web));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => item.Deserialize(OrderContext.Default.OrderEvent));
    }

    [Fact]
    public void KeepsTheClassificationThatTheTypeThrows()
    {
        var item = Item("""{ "_t": "placed", "total": 0 }""");

        var exception = Assert.Throws<ChangeFeedItemException>(
            () => item.Deserialize(OrderContext.Default.OrderEvent));

        Assert.Equal(ChangeFeedItemFailureKind.Transient, exception.Kind);
    }

    private static void AssertPermanent(Func<object> deserialize, string typeName = nameof(Order))
    {
        var exception = Assert.Throws<ChangeFeedItemException>(deserialize);

        Assert.Equal(ChangeFeedItemFailureKind.Permanent, exception.Kind);
        Assert.StartsWith(
            $"The document cannot be read as {typeName}: ", exception.Message, StringComparison.Ordinal);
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

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "_t")]
    [JsonDerivedType(typeof(OrderPlaced), "placed")]
    internal abstract record OrderEvent;

    internal sealed record OrderPlaced : OrderEvent
    {
        public OrderPlaced(decimal total)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(total);
            Total = total is not 0 ? total : throw ChangeFeedItemException.Transient("The price is not known yet.");
        }

        public decimal Total { get; }
    }

    internal abstract record NoDerivedType;

    [JsonDerivedType(typeof(WithoutDiscriminator))]
    internal abstract record NoDiscriminator;

    internal sealed record WithoutDiscriminator : NoDiscriminator;

    [JsonDerivedType(typeof(WithDiscriminator), "x")]
    internal record UnsupportedProperty
    {
        public Type? Kind { get; init; }
    }

    internal sealed record WithDiscriminator : UnsupportedProperty;

    internal sealed class Unbound(string identifier)
    {
        public string Id { get; } = identifier;
    }

    internal sealed class TwoOfOneName
    {
        [JsonPropertyName("total")]
        public decimal Net { get; init; }

        [JsonPropertyName("total")]
        public decimal Gross { get; init; }
    }

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(Order))]
    [JsonSerializable(typeof(OrderEvent))]
    [JsonSerializable(typeof(NoDerivedType))]
    [JsonSerializable(typeof(Unbound))]
    internal sealed partial class OrderContext : JsonSerializerContext;
}
