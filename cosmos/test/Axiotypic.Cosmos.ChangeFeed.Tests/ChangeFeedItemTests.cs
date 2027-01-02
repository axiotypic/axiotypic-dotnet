// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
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

    // The expected values come from the serializer with its own defaults.
    [Theory]
    [InlineData("""{ "Id": "order-1", "Total": 12.50 }""", "order-1")]
    [InlineData("""{ "Id": "order-1", "Total": 12.50, "id": "another", "_etag": "e" }""", "order-1")]
    [InlineData("""{ "id": "order-1", "total": 12.50 }""", null)] // The names differ in case, so they are ignored.
    [InlineData("{}", null)]
    public void WithoutSettingsItReadsWhatTheDefaultsRead(string json, string? id)
    {
        var item = Item(json);
        var expected = JsonSerializer.Deserialize<Order>(json, JsonSerializerOptions.Default);

        Assert.Equal(id, expected!.Id);
        Assert.Equal(expected, item.Deserialize<Order>());
        Assert.Equal(expected, item.Deserialize<Order>(options: null));
        Assert.Equal(expected, item.Deserialize<Order>(JsonSerializerOptions.Default));
    }

    [Theory]
    [InlineData("""{ "Id": "order-1", "Total": "many" }""")]
    [InlineData("""{ "Id": "order-1", "Total": "12.50" }""")] // The web settings read this as a number.
    [InlineData("""{ "Id": 1, "Total": 12.50 }""")]
    [InlineData("""{ "Id": "\ud800", "Total": 12.50 }""")]
    [InlineData("[]")]
    [InlineData("null")]
    public void WithoutSettingsADocumentThatDoesNotFitIsAPermanentFailure(string json)
    {
        var item = Item(json);

        AssertSamePermanentFailure(() => item.Deserialize<Order>(), () => item.Deserialize<Order>(options: null));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "Id": "order-1" }""")]
    public void WithoutSettingsAMissingTypeDiscriminatorIsAPermanentFailure(string json)
    {
        var item = Item(json);

        AssertSamePermanentFailure(
            () => item.Deserialize<OrderEvent>(), () => item.Deserialize<OrderEvent>(options: null), nameof(OrderEvent));
    }

    [Fact]
    public void WithoutSettingsOtherFailuresAreNotBlamedOnTheDocument()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => Item("""{ "_t": "placed", "Total": -1 }""").Deserialize<OrderEvent>());
        _ = Assert.Throws<NotSupportedException>(
            () => Item("""{ "Total": 1, "_t": "placed" }""").Deserialize<OrderEvent>());
        _ = Assert.Throws<InvalidOperationException>(() => Item("{}").Deserialize<TwoOfOneName>());
        _ = Assert.Throws<TimeoutException>(() => Item("""{ "Value": 1 }""").Deserialize<WithConverter>());

        var transient = Assert.Throws<ChangeFeedItemException>(
            () => Item("""{ "_t": "placed", "Total": 0 }""").Deserialize<OrderEvent>());
        Assert.Equal(ChangeFeedItemFailureKind.Transient, transient.Kind);
    }

    // The compiler warns callers that trim or compile ahead of time only if the overload has these.
    [Fact]
    public void WithoutSettingsItHasTheWarningsOfTheOverloadWithOptions()
    {
        var overloads = typeof(ChangeFeedItem).GetMethods().Where(method => method.Name == nameof(ChangeFeedItem.Deserialize));
        var standard = Assert.Single(overloads, method => method.GetParameters().Length == 0);
        var options = Assert.Single(
            overloads, method => method.GetParameters() is [{ ParameterType: var type }] && type == typeof(JsonSerializerOptions));

        Assert.Equal(
            options.GetCustomAttribute<RequiresUnreferencedCodeAttribute>()!.Message,
            standard.GetCustomAttribute<RequiresUnreferencedCodeAttribute>()!.Message);
        Assert.Equal(
            options.GetCustomAttribute<RequiresDynamicCodeAttribute>()!.Message,
            standard.GetCustomAttribute<RequiresDynamicCodeAttribute>()!.Message);
    }

    // Each of these chooses the same overload as before there was one without parameters.
    [Fact]
    public void TheOtherOverloadsKeepTheirMeaning()
    {
        var item = Item("""{ "id": "order-1", "total": 12.50 }""");
        var web = new Order("order-1", 12.50m);

        Assert.Equal(web, item.Deserialize<Order>(options: JsonSerializerOptions.Web));
        Assert.Equal(web, item.Deserialize<Order>(jsonTypeInfo: OrderContext.Default.Order));
        Assert.Equal(web, item.Deserialize(jsonTypeInfo: OrderContext.Default.Order));
        Assert.Null(item.Deserialize<Order>((JsonSerializerOptions?)null).Id);
        Assert.Throws<ArgumentNullException>("jsonTypeInfo", () => item.Deserialize<Order>(jsonTypeInfo: null!));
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

    private static void AssertSamePermanentFailure(
        Func<object> deserialize, Func<object> withNullOptions, string typeName = nameof(Order))
    {
        AssertPermanent(deserialize, typeName);

        var expected = Assert.Throws<ChangeFeedItemException>(withNullOptions);
        var actual = Assert.Throws<ChangeFeedItemException>(deserialize);
        Assert.Equal(expected.Message, actual.Message);
        Assert.Equal(expected.InnerException?.GetType(), actual.InnerException?.GetType());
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
            Total = total is not 0 ? total : throw ChangeFeedItemException.CreateTransient("The price is not known yet.");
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

    [JsonConverter(typeof(TimesOut))]
    internal sealed class WithConverter;

    private sealed class TimesOut : JsonConverter<WithConverter>
    {
        public override WithConverter Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new TimeoutException("The lookup timed out.");
        }

        public override void Write(Utf8JsonWriter writer, WithConverter value, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }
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
