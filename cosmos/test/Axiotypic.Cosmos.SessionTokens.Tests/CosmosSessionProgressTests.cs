// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class CosmosSessionProgressTests
{
    [Fact]
    public void NothingSeenIsTheDefaultValue()
    {
        Assert.Null(default(CosmosSessionProgress).Token);
        Assert.Null(default(CosmosSessionProgress).OwnerId);
        Assert.Equal(default, new CosmosSessionProgress(token: null, ownerId: null));
        Assert.Equal(default, new CosmosSessionProgress(token: "", ownerId: ""));
    }

    [Theory]
    [InlineData("0:-1#5", ResourceIds.First, "0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", ResourceIds.ItemInFirst, "0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", null, "0:-1#5", null)]
    [InlineData("0:-1#5", "not an id", "0:-1#5", null)]
    [InlineData(null, ResourceIds.First, null, ResourceIds.First)]
    [InlineData("", ResourceIds.First, null, ResourceIds.First)]
    [InlineData(null, null, null, null)]
    public void CapturingTakesOnlyWhatTheResponseSays(
        string? token, string? header, string? expectedToken, string? expectedOwner)
    {
        using var response = new Answer(token, header).ToResponse();

        var progress = CosmosSessionProgress.FromHeaders(response.Headers);

        Assert.Equal(expectedToken, progress.Token);
        Assert.Equal(expectedOwner, progress.OwnerId);
    }

    [Theory]
    // The same owner, or a response that does not name one.
    [InlineData("0:-1#5,1:-1#6", ResourceIds.First, "1:-1#7", ResourceIds.First, "0:-1#5,1:-1#7", ResourceIds.First)]
    [InlineData("0:-1#5", ResourceIds.First, "1:-1#7", null, "0:-1#5,1:-1#7", ResourceIds.First)]
    [InlineData("0:-1#5", null, "1:-1#7", null, "0:-1#5,1:-1#7", null)]
    [InlineData(null, ResourceIds.First, "1:-1#7", ResourceIds.First, "1:-1#7", ResourceIds.First)]
    // No token in the response.
    [InlineData("0:-1#5", ResourceIds.First, null, ResourceIds.First, "0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", ResourceIds.First, null, null, "0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", ResourceIds.First, "", null, "0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", null, null, null, "0:-1#5", null)]
    // Another container, or one that was not known before.
    [InlineData("0:-1#999", ResourceIds.Old, "0:-1#5", ResourceIds.New, "0:-1#5", ResourceIds.New)]
    [InlineData("0:-1#999", ResourceIds.Old, null, ResourceIds.New, null, ResourceIds.New)]
    [InlineData("0:-1#999", null, "0:-1#5", ResourceIds.New, "0:-1#5", ResourceIds.New)]
    [InlineData("0:-1#999", null, null, ResourceIds.New, null, ResourceIds.New)]
    // Tokens that cannot be merged.
    [InlineData("0:-1#5", ResourceIds.First, "future-token", ResourceIds.First, "future-token", ResourceIds.First)]
    [InlineData("future-token", ResourceIds.First, "0:-1#5", ResourceIds.First, "0:-1#5", ResourceIds.First)]
    // Nothing seen before.
    [InlineData(null, null, "0:-1#5", ResourceIds.First, "0:-1#5", ResourceIds.First)]
    [InlineData(null, null, "0:-1#5", null, "0:-1#5", null)]
    [InlineData(null, null, null, null, null, null)]
    public void AdvancingFollowsTheRulesOfMergeSessionToken(
        string? token,
        string? owner,
        string? received,
        string? receivedOwner,
        string? expectedToken,
        string? expectedOwner)
    {
        using var response = new Answer(received, receivedOwner).ToResponse();
        var before = new CosmosSessionProgress(token, owner);
        var expected = new CosmosSessionProgress(expectedToken, expectedOwner);

        Assert.Equal(expected, before.Advance(response.Headers));
        Assert.Equal(new CosmosSessionProgress(token, owner), before);

        var options = new ItemRequestOptions();
        options.SetSessionProgress(before);
        options.SessionToken = options.MergeSessionToken(options.SessionToken, response.Headers);
        AssertCarries(expected, options, options.SessionToken);
    }

    [Theory]
    [InlineData("0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", null)]
    [InlineData(null, ResourceIds.First)]
    [InlineData(null, null)]
    public void BothRequestTypesCarryProgressAndKeepOtherProperties(string? token, string? owner)
    {
        var progress = new CosmosSessionProgress(token, owner);
        var properties = new Dictionary<string, object> { ["mine"] = 1 };
        var item = new ItemRequestOptions { Properties = properties, IfMatchEtag = "\"1\"" };
        var query = new QueryRequestOptions { Properties = properties, MaxItemCount = 7 };

        // The values that were there before must not survive in part.
        var earlier = new CosmosSessionProgress("1:-1#9", ResourceIds.Old);
        item.SetSessionProgress(earlier);
        query.SetSessionProgress(earlier);
        item.SetSessionProgress(progress);
        query.SetSessionProgress(progress);

        AssertCarries(progress, item, item.SessionToken);
        AssertCarries(progress, query, query.SessionToken);
        Assert.Equal(1, item.Properties["mine"]);
        Assert.Equal(1, query.Properties["mine"]);
        Assert.Equal("\"1\"", item.IfMatchEtag);
        Assert.Equal(7, query.MaxItemCount);
        Assert.Equal("mine", Assert.Single(properties).Key);
    }

    // The SDK refuses a bulk operation whose options have a token or any properties.
    [Fact]
    public void NoProgressLeavesNothingInTheOptions()
    {
        var item = new ItemRequestOptions();
        var query = new QueryRequestOptions();
        item.SetSessionProgress(new("0:-1#5", ResourceIds.First));
        query.SetSessionProgress(new("0:-1#5", ResourceIds.First));

        item.SetSessionProgress(default);
        query.SetSessionProgress(default);

        Assert.Null(item.SessionToken);
        Assert.Null(item.Properties);
        Assert.Null(query.SessionToken);
        Assert.Null(query.Properties);
    }

    [Theory]
    [InlineData("0:-1#5,1:2#7#1=3", ResourceIds.First)]
    [InlineData("0:-1#5", null)]
    [InlineData(null, ResourceIds.First)]
    [InlineData(null, null)]
    public void JsonKeepsBothPartsWhateverTheSettings(string? token, string? owner)
    {
        var progress = new CosmosSessionProgress(token, owner);

        JsonSerializerOptions[] all =
        [
            JsonSerializerOptions.Default,
            JsonSerializerOptions.Web,
            new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower },
            new() { IgnoreReadOnlyProperties = true },
            new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull },
            JsonSerializerOptions.Strict,
        ];

        // The process that reads can have other settings than the one that wrote.
        foreach (var writer in all)
        {
            var json = JsonSerializer.Serialize(progress, writer);
            Assert.Equal(JsonSerializer.Serialize(progress), json);

            foreach (var reader in all)
            {
                Assert.Equal(progress, JsonSerializer.Deserialize<CosmosSessionProgress>(json, reader));
            }
        }
    }

    // With Populate, System.Text.Json sets the properties of the value that is already there, and does not call the
    // constructor.
    [Theory]
    [InlineData("0:-1#5", ResourceIds.First, "0:-1#5", ResourceIds.First)]
    [InlineData("0:-1#5", null, "0:-1#5", null)]
    [InlineData(null, ResourceIds.First, null, ResourceIds.First)]
    [InlineData("", "", null, null)]
    public void JsonFillsInAPropertyOfAnotherObject(
        string? token, string? owner, string? expectedToken, string? expectedOwner)
    {
        var json = JsonSerializer.Serialize(new { Progress = new { Token = token, OwnerId = owner } });
        var populate = new JsonSerializerOptions { PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate };

        foreach (var options in new[] { JsonSerializerOptions.Default, populate })
        {
            var saved = JsonSerializer.Deserialize<Saved>(json, options);

            Assert.Equal(new CosmosSessionProgress(expectedToken, expectedOwner), saved?.Progress);
        }
    }

    [Fact]
    public void TheTextLeavesOutTheContents()
    {
        Assert.Equal(
            "CosmosSessionProgress { HasToken = True, HasOwnerId = True }",
            new CosmosSessionProgress("0:-1#5", ResourceIds.First).ToString());
        Assert.Equal("CosmosSessionProgress { HasToken = False, HasOwnerId = False }", $"{default(CosmosSessionProgress)}");
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        _ = Assert.Throws<ArgumentNullException>("responseHeaders", () => CosmosSessionProgress.FromHeaders(null!));
        _ = Assert.Throws<ArgumentNullException>("responseHeaders", () => default(CosmosSessionProgress).Advance(null!));
        _ = Assert.Throws<ArgumentNullException>("options", () => ((ItemRequestOptions)null!).SetSessionProgress(default));
        _ = Assert.Throws<ArgumentNullException>("options", () => ((QueryRequestOptions)null!).SetSessionProgress(default));
    }

    private static void AssertCarries(CosmosSessionProgress expected, RequestOptions options, string? token)
    {
        Assert.Equal(expected.Token, token);
        Assert.Equal(expected.OwnerId, options.Properties?.GetValueOrDefault(CosmosSessionTokenHandler.OwnerPropertyName));
    }

    private sealed class Saved
    {
        // Not the default, so that the test fails if a part stays as it was.
        public CosmosSessionProgress Progress { get; set; } = new("9:-1#9", ResourceIds.Old);
    }
}
