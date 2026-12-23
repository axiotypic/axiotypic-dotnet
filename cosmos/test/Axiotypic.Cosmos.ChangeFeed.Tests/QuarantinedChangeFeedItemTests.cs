// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class QuarantinedChangeFeedItemTests
{
    [Fact]
    public void AnIdStaysTheSameBetweenReleases()
    {
        // Stored records depend on this. An id made another way would store an item twice.
        Assert.Equal(
            "orders-search-83d34f5108693e8375c17ddd0b957de923425b4a14ccce55061c0448c9cdcfff",
            QuarantinedChangeFeedItem.CreateId("orders-search", Provenance("order-1", "\"etag-1\"")));
    }

    [Theory]
    [InlineData("""{"id":"order-1","_ts":1,"_lsn":7}""", """{"id":"order-1","_ts":1}""")]
    [InlineData("""{"id":"order-1","_lsn":"7","_ts":1}""", """{"id":"order-1","_ts":1}""")]
    [InlineData("""{ "id": "order-1", "_lsn": 7 }""", """{ "id": "order-1" }""")]
    [InlineData("""{"_lsn":7,"id":"order-1"}""", """{"id":"order-1"}""")]
    [InlineData("""{ "_lsn": 7, "id": "order-1", "_ts": 1 }""", """{ "id": "order-1", "_ts": 1 }""")]
    [InlineData("""{"_lsn":7,"_lsn":8,"id":"order-1"}""", """{"id":"order-1"}""")]
    [InlineData("""{"_lsn":7,"id":"order-1","_lsn":8,"_lsn":9,"_ts":1,"_lsn":10}""", """{"id":"order-1","_ts":1}""")]
    [InlineData("""{"_lsn":7,"":1,"id":"order-1"}""", """{"":1,"id":"order-1"}""")]
    [InlineData("""{"":1,"_lsn":7,"id":"order-1"}""", """{"":1,"id":"order-1"}""")]
    [InlineData("""{"_lsn":7}""", "{}")]
    [InlineData("""{"_lsn":7,"_lsn":8}""", "{}")]
    [InlineData("""{"id":"order-1","note":{"_lsn":7}}""", """{"id":"order-1","note":{"_lsn":7}}""")]
    [InlineData("""{"id":"\ud800","\ud800":1,"_lsn":7}""", """{"id":"\ud800","\ud800":1}""")]
    [InlineData("{}", "{}")]
    [InlineData("[7]", "[7]")]
    [InlineData("null", "null")]
    public void ADocumentHashIsOfTheTextWithoutTheSequenceNumber(string json, string hashed)
    {
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(hashed))),
            QuarantinedChangeFeedItem.ComputeDocumentHash(JsonElement.Parse(json)));
    }

    [Fact]
    public void AnIdDependsOnTheProcessorTheSourceIdAndTheETag()
    {
        var id = QuarantinedChangeFeedItem.CreateId("orders-search", Provenance("order-1", "a"));

        Assert.Equal(id, QuarantinedChangeFeedItem.CreateId("orders-search", Provenance("order-1", "a")));
        Assert.NotEqual(id, QuarantinedChangeFeedItem.CreateId("orders-search", Provenance("order-1", "b")));
        Assert.NotEqual(id, QuarantinedChangeFeedItem.CreateId("orders-search", Provenance("order-2", "a")));
        Assert.NotEqual(id, QuarantinedChangeFeedItem.CreateId("orders-report", Provenance("order-1", "a")));
    }

    [Theory]
    [InlineData("\"0000-1111\"")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a?b")]
    [InlineData("a#b")]
    public void AnIdHasNoCharacterThatCosmosRefuses(string text)
    {
        var id = QuarantinedChangeFeedItem.CreateId(text, Provenance(text, text));

        Assert.Equal(-1, id.AsSpan().IndexOfAny(['"', '/', '\\', '?', '#']));
    }

    [Fact]
    public void ALongSourceIdDoesNotPushTheETagOutOfTheId()
    {
        var longId = new string('x', 1024);
        var id = QuarantinedChangeFeedItem.CreateId("orders-search", Provenance(longId, "a"));

        Assert.True(id.Length <= 255, $"The id has {id.Length} characters.");
        Assert.NotEqual(id, QuarantinedChangeFeedItem.CreateId("orders-search", Provenance(longId, "b")));
    }

    [Fact]
    public void ForbiddenCharactersStillTellIdsApart()
    {
        Assert.NotEqual(
            QuarantinedChangeFeedItem.CreateId("p", Provenance("a/b", "e")),
            QuarantinedChangeFeedItem.CreateId("p", Provenance("ab", "e")));
    }

    [Fact]
    public void TextCannotMoveBetweenThePartsOfAnId()
    {
        Assert.NotEqual(
            QuarantinedChangeFeedItem.CreateId("p", Provenance("ab", "c")),
            QuarantinedChangeFeedItem.CreateId("p", Provenance("a", "bc")));
    }

    [Fact]
    public void AnIdStartsWithTheProcessorName()
    {
        Assert.StartsWith(
            "orders-search-",
            QuarantinedChangeFeedItem.CreateId("orders-search", Provenance("order-1", "a")),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(63, false)]
    [InlineData(62, true)]
    public void AShortenedProcessorNameKeepsSurrogatePairsWhole(int prefixLength, bool keepsCharacter)
    {
        var prefix = new string('a', prefixLength);
        var expected = prefix + (keepsCharacter ? "😀" : string.Empty) + "-";

        var id = QuarantinedChangeFeedItem.CreateId(prefix + "😀tail", Provenance("order-1", "a"));

        Assert.StartsWith(expected, id, StringComparison.Ordinal);
        Assert.Equal(id, JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(id)));
    }

    private static ChangeFeedItemProvenance Provenance(string id, string? etag)
    {
        return new ChangeFeedItemProvenance
        {
            DatabaseName = "shop",
            ContainerName = "orders",
            Partition = "customer-1",
            Id = id,
            ETag = etag,
        };
    }
}
