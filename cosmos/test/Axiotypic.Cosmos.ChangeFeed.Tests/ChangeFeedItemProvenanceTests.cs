// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedItemProvenanceTests
{
    [Theory]
    [InlineData("""{ "partition": "p" }""")]
    [InlineData("""{ "id": 17, "partition": "p" }""")]
    [InlineData("""{ "id": "", "partition": "p" }""")]
    [InlineData("""{ "id": "\uD800", "partition": "p" }""")]
    [InlineData("""[ { "id": "order-1" } ]""")]
    public void ReturnsNullWithoutAUsableId(string json)
    {
        Assert.Null(Read(json));
    }

    [Theory]
    [InlineData("""{ "id": "order-1" }""")]
    [InlineData("""{ "id": "order-1", "partition": "" }""")]
    [InlineData("""{ "id": "order-1", "partition": 42 }""")]
    [InlineData("""{ "id": "order-1", "partition": "\uD800" }""")]
    public void ReadsAnUnusablePartitionAsUnknown(string json)
    {
        var provenance = Read(json);

        Assert.NotNull(provenance);
        Assert.Equal(ChangeFeedItemProvenance.UnknownPartition, provenance.Partition);
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "partition": "p", "_etag": "\uD800", "_t": "t" }""", null, "t")]
    [InlineData("""{ "id": "order-1", "partition": "p", "_etag": "e", "_t": "\uD800" }""", "e", null)]
    public void ReadsAnUnusableOptionalStringAsNull(string json, string? expectedETag, string? expectedType)
    {
        var provenance = Read(json);

        Assert.NotNull(provenance);
        Assert.Equal(expectedETag, provenance.ETag);
        Assert.Equal(expectedType, provenance.DocumentType);
    }

    [Theory]
    [InlineData("/customer-id")]
    [InlineData("/\"customer-id\"")]
    [InlineData("/'customer-id'")]
    [InlineData("/details/\"customer-id\"")]
    [InlineData("/\"details\"/customer-id")]
    public void ReadsThePartitionAtAPathWithQuotes(string path)
    {
        var provenance = Read(
            """{ "id": "order-1", "customer-id": "p", "details": { "customer-id": "p" } }""", path);

        Assert.NotNull(provenance);
        Assert.Equal("p", provenance.Partition);
    }

    [Theory]
    [InlineData("/\"customer/id\"")]
    [InlineData("/'customer/id'")]
    [InlineData("/\"de/tails\"/\"customer/id\"")]
    [InlineData("/\"de/tails\"/id")]
    [InlineData("/\"cust'omer/id\"")]
    public void ReadsThePartitionAtAPathWithASeparatorInQuotes(string path)
    {
        var provenance = Read(
            """
            {
              "id": "order-1",
              "customer/id": "p",
              "cust'omer/id": "p",
              "de/tails": { "customer/id": "p", "id": "p" }
            }
            """,
            path);

        Assert.NotNull(provenance);
        Assert.Equal("p", provenance.Partition);
    }

    // Cosmos refuses such a path, so no container has one.
    [Theory]
    [InlineData("/\"")]
    [InlineData("/\"partition")]
    [InlineData("/partition\"")]
    public void DoesNotFindAPartitionAtAPathWithAQuoteThatIsNotClosed(string path)
    {
        Assert.Equal(
            ChangeFeedItemProvenance.UnknownPartition, Read("""{ "id": "order-1", "partition": "p" }""", path)?.Partition);
    }

    // Finding a property by name decodes the names it passes, and an escaped surrogate without its pair cannot be
    // decoded.
    [Theory]
    [InlineData("""{ "id": "order-1", "customer": { "region": "north" }, "_etag": "e", "_t": "t", "v": 2, "_ts": 1, "\uD800": 0 }""")]
    [InlineData("""{ "id": "order-1", "customer": { "region": "north", "\uD800-----": 0 }, "_etag": "e", "_t": "t", "v": 2, "_ts": 1 }""")]
    public void ReadsADocumentWithAPropertyNameThatCannotBeDecoded(string json)
    {
        var provenance = Read(json, "/customer/region");

        Assert.NotNull(provenance);
        Assert.Equal("order-1", provenance.Id);
        Assert.Equal("north", provenance.Partition);
        Assert.Equal("e", provenance.ETag);
        Assert.Equal("t", provenance.DocumentType);
        Assert.Equal(2, provenance.DocumentVersion);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1), provenance.Timestamp);
    }

    [Theory]
    [InlineData("""{ "id": "first", "id": "last" }""")]
    [InlineData("""{ "id": "first", "id": "last", "\uD800": 0 }""")]
    [InlineData("""{ "id": "first", "i\u0064": "last", "\uD800": 0 }""")]
    [InlineData("""{ "i\u0064": "first", "id": "last", "\uD800": 0 }""")]
    public void ReadsTheLastOfTwoPropertiesWithOneName(string json)
    {
        Assert.Equal("last", Read(json)?.Id);
    }

    [Theory]
    [InlineData("\\uD800")]
    [InlineData("\\uDC00")]
    [InlineData("\\uD800-")]
    [InlineData("\\uD800\\n")]
    [InlineData("\\uD800\\uD800")]
    [InlineData("\\uD800\\uD83D\\uDE00")]
    [InlineData("\\uD83D\\uDE00\\uDE00")]
    [InlineData("\\\\\\ud800")]
    public void FindsAnEscapedNameBesideOneThatCannotBeDecoded(string name)
    {
        var json = $$"""
            { "{{name}}": 0, "i\u0064": "order-1", "\uD83D\uDE00": { "\\ud800\/\t": "p", "{{name}}": 0 }, "{{name}}": 0 }
            """;

        var provenance = Read(json, "/\U0001F600/\"\\ud800/\t\"");

        Assert.NotNull(provenance);
        Assert.Equal("order-1", provenance.Id);
        Assert.Equal("p", provenance.Partition);
    }

    [Fact]
    public void ReturnsNullWithoutAnIdWhenAPropertyNameCannotBeDecoded()
    {
        Assert.Null(Read("""{ "partition": "p", "\uD800": 0 }"""));
    }

    [Fact]
    public void FollowsANestedPartitionKeyPath()
    {
        var provenance = Read("""{ "id": "order-1", "customer": { "region": "north" } }""", "/customer/region");

        Assert.NotNull(provenance);
        Assert.Equal("north", provenance.Partition);
    }

    [Fact]
    public void DoesNotNeedATypeVersionOrTimestamp()
    {
        var provenance = Read("""{ "id": "order-1", "partition": "p", "_etag": "\"x\"" }""");

        Assert.NotNull(provenance);
        Assert.Null(provenance.DocumentType);
        Assert.Null(provenance.DocumentVersion);
        Assert.Null(provenance.Timestamp);
    }

    [Fact]
    public void ReadsTheTimestampAsUnixSeconds()
    {
        var provenance = Read("""{ "id": "order-1", "partition": "p", "_ts": 1700000000 }""");

        Assert.NotNull(provenance);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), provenance.Timestamp);
    }

    [Theory]
    [InlineData("253402300800")]
    [InlineData("-62135596801")]
    [InlineData("9223372036854775808")]
    public void ReadsATimestampOutOfRangeAsNull(string timestamp)
    {
        var provenance = Read($$"""{ "id": "order-1", "partition": "p", "_ts": {{timestamp}} }""");

        Assert.NotNull(provenance);
        Assert.Null(provenance.Timestamp);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"order-1\"")]
    [InlineData("""{ "partition": "p" }""")]
    [InlineData("""{ "id": null, "partition": "p" }""")]
    [InlineData("""{ "id": 17, "partition": "p" }""")]
    [InlineData("""{ "id": "", "partition": "p" }""")]
    public void ReturnsFalseWithoutAUsableId(string json)
    {
        var found = ChangeFeedItemProvenance.TryRead(
            JsonElement.Parse(json), "shop", "orders", "/partition", "0", out var provenance);

        Assert.False(found);
        Assert.Null(provenance);
        Assert.Null(Read(json));
    }

    [Fact]
    public void ReturnsTrueWithEveryDetailOfACompleteDocument()
    {
        const string Json =
            """{ "id": "order-1", "partition": "p", "_etag": "e", "_ts": 1700000000, "_t": "order", "v": 2 }""";

        // The build fails here if the compiler cannot tell that the provenance is present when the method returns true.
        if (!ChangeFeedItemProvenance.TryRead(
            JsonElement.Parse(Json), "shop", "orders", "/partition", "0", out var provenance))
        {
            Assert.Fail("The document has an id.");
            return;
        }

        Assert.Equal("order-1", provenance.Id);
        Assert.Equal("shop", provenance.DatabaseName);
        Assert.Equal("orders", provenance.ContainerName);
        Assert.Equal("p", provenance.Partition);
        Assert.Equal("e", provenance.ETag);
        Assert.Equal(new DateTimeOffset(2023, 11, 14, 22, 13, 20, TimeSpan.Zero), provenance.Timestamp);
        Assert.Equal("order", provenance.DocumentType);
        Assert.Equal(2, provenance.DocumentVersion);
        Assert.Equal("0", provenance.LeaseToken);
        Assert.Equal(provenance, Read(Json));
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "_etag": 1, "_ts": "1700000000", "_t": {}, "v": "2" }""")]
    [InlineData("""{ "id": "order-1", "partition": 42, "_etag": "", "_ts": 1.5, "_t": "", "v": 1.5 }""")]
    [InlineData("""{ "id": "order-1", "partition": {}, "_etag": null, "_ts": null, "_t": null, "v": 2147483648 }""")]
    public void ReturnsTrueWhenOnlyTheIdCanBeRead(string json)
    {
        var found = ChangeFeedItemProvenance.TryRead(
            JsonElement.Parse(json), "shop", "orders", "/partition", leaseToken: null, out var provenance);

        Assert.True(found);
        Assert.Equal(
            new ChangeFeedItemProvenance
            {
                DatabaseName = "shop",
                ContainerName = "orders",
                Partition = ChangeFeedItemProvenance.UnknownPartition,
                Id = "order-1",
            },
            provenance);
        Assert.NotNull(Read(json));
    }

    // The document has no id either, so the arguments must be checked first.
    [Theory]
    [InlineData(null, "orders", "/partition", "databaseName")]
    [InlineData("shop", null, "/partition", "containerName")]
    [InlineData("shop", "orders", null, "partitionKeyPath")]
    public void ThrowsForAMissingArgument(string? database, string? container, string? path, string expectedParameter)
    {
        var document = JsonElement.Parse("[]");

        Assert.Throws<ArgumentNullException>(
            expectedParameter,
            () => ChangeFeedItemProvenance.ReadOrDefault(document, database!, container!, path!, "0"));
        Assert.Throws<ArgumentNullException>(
            expectedParameter,
            () => ChangeFeedItemProvenance.TryRead(document, database!, container!, path!, "0", out _));
    }

    [Theory]
    [InlineData("""{ "id": "order-1", "partition": "p", "_etag": "e", "_ts": 1700000000, "_t": "order", "v": 2 }""")]
    [InlineData("""{ "id": "order-1", "partition": 42, "_ts": "1700000000" }""")]
    [InlineData("""{ "partition": "p" }""")]
    [InlineData("[]")]
    public void TheObsoleteTryReadReturnsTheSameAsReadOrDefault(string json)
    {
        // Named arguments, because callers can use them and the two methods must accept the same ones.
#pragma warning disable CS0618 // The test is of the obsolete method.
        var obsolete = ChangeFeedItemProvenance.TryRead(
            document: JsonElement.Parse(json),
            databaseName: "shop",
            containerName: "orders",
            partitionKeyPath: "/partition",
            leaseToken: "0");
#pragma warning restore CS0618

        var current = ChangeFeedItemProvenance.ReadOrDefault(
            document: JsonElement.Parse(json),
            databaseName: "shop",
            containerName: "orders",
            partitionKeyPath: "/partition",
            leaseToken: "0");

        Assert.Equal(current, obsolete);
    }

    private static ChangeFeedItemProvenance? Read(string json, string partitionKeyPath = "/partition")
    {
        var document = JsonElement.Parse(json);
        var returned = ChangeFeedItemProvenance.ReadOrDefault(document, "shop", "orders", partitionKeyPath, "0");
        var found = ChangeFeedItemProvenance.TryRead(document, "shop", "orders", partitionKeyPath, "0", out var provenance);

        // Every test in this class that reads a document also checks that the two methods agree.
        Assert.Equal(returned is not null, found);
        Assert.Equal(returned, provenance);

        return returned;
    }
}
