// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class CosmosSessionTokenExtensionsTests
{
    [Fact]
    public void TheHandlerIsAddedOnce()
    {
        var options = new CosmosClientOptions();

        Assert.Same(options, options.AddSessionTokenMerging().AddSessionTokenMerging());

        _ = Assert.IsType<CosmosSessionTokenHandler>(Assert.Single(options.CustomHandlers));
    }

    [Theory]
    [InlineData(ResourceIds.First, ResourceIds.First)]
    [InlineData(ResourceIds.ItemInFirst, ResourceIds.First)]
    [InlineData("////AYAAAAQ=", "----AYAAAAQ=")]
    [InlineData("---_AYAAAAQ=", null)]
    [InlineData("----AYAAAAQ=", "----AYAAAAQ=")]
    [InlineData(ResourceIds.Database, null)]
    [InlineData("AQAAAQEAAAE=", null)]
    [InlineData("AQAAAYAA", null)]
    [InlineData("not an id", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TheOwnerComesFromTheResponse(string? header, string? expected)
    {
        using var response = new Answer("0:-1#1", header).ToResponse();

        Assert.Equal(expected, response.Headers.GetSessionTokenOwner());
    }

    [Fact]
    public void SettingTheOwnerLeavesTheCallersPropertiesAlone()
    {
        var properties = new Dictionary<string, object> { ["mine"] = 1 };
        var options = new ItemRequestOptions { Properties = properties };

        options.SetSessionTokenOwner(ResourceIds.First);

        Assert.Equal("mine", Assert.Single(properties).Key);
        Assert.Equal(1, options.Properties["mine"]);
        Assert.Equal(ResourceIds.First, options.Properties[CosmosSessionTokenHandler.OwnerPropertyName]);

        options.SetSessionTokenOwner(null);

        Assert.Equal("mine", Assert.Single(options.Properties).Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ClearingAnOwnerThatWasNeverSetChangesNothing(string? cleared)
    {
        var options = new ItemRequestOptions();
        options.SetSessionTokenOwner(cleared);
        Assert.Null(options.Properties);

        foreach (var properties in new IReadOnlyDictionary<string, object>[]
        {
            new Dictionary<string, object>(),
            new Dictionary<string, object> { ["mine"] = 1 },
            ReadOnlyDictionary<string, object>.Empty,
            ImmutableDictionary<string, object>.Empty.Add("mine", 1),
        })
        {
            options.Properties = properties;
            options.SetSessionTokenOwner(cleared);
            Assert.Same(properties, options.Properties);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ClearingTheOnlyPropertyRemovesTheDictionary(string? cleared)
    {
        RequestOptions[] all = [new ItemRequestOptions(), new QueryRequestOptions(), new TransactionalBatchRequestOptions()];

        foreach (var options in all)
        {
            options.SetSessionTokenOwner(ResourceIds.First);
            options.SetSessionTokenOwner(cleared);
            Assert.Null(options.Properties);

            // Again, and then a new owner.
            options.SetSessionTokenOwner(cleared);
            Assert.Null(options.Properties);
            options.SetSessionTokenOwner(ResourceIds.New);
            Assert.Equal(ResourceIds.New, Assert.Single(options.Properties!).Value);
        }
    }

    [Fact]
    public void ClearingTheOwnerLeavesADictionaryOfTheCallerAlone()
    {
        var properties = new Dictionary<string, object> { [CosmosSessionTokenHandler.OwnerPropertyName] = ResourceIds.First };
        var options = new ItemRequestOptions { Properties = properties };

        options.SetSessionTokenOwner(null);

        Assert.Null(options.Properties);
        Assert.Equal(ResourceIds.First, Assert.Single(properties).Value);
    }

    // The handler compares the name of the property exactly, whatever the caller's dictionary does.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ANameInAnotherCaseIsNotAnOwner(string? cleared)
    {
        var name = CosmosSessionTokenHandler.OwnerPropertyName.ToUpperInvariant();
        var properties = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { [name] = ResourceIds.First };
        var options = new QueryRequestOptions { Properties = properties };

        options.SetSessionTokenOwner(cleared);
        Assert.Equal(name, Assert.Single(options.Properties).Key);

        // The owner of the old token is unknown, so the response's token replaces it.
        Assert.Equal("0:-1#5", Merge(options, "0:-1#999", "0:-1#5", ResourceIds.First));
        Assert.Equal(ResourceIds.First, options.Properties[CosmosSessionTokenHandler.OwnerPropertyName]);
        Assert.Equal(name, Assert.Single(properties).Key);

        // Now it is known.
        Assert.Equal("0:-1#5", Merge(options, "0:-1#5", "0:-1#4", ResourceIds.First));
    }

    [Fact]
    public void AnExactNameIsAnOwnerInADictionaryThatIgnoresCase()
    {
        var options = new QueryRequestOptions
        {
            Properties = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                [CosmosSessionTokenHandler.OwnerPropertyName] = ResourceIds.First,
            },
        };

        Assert.Equal("0:-1#999", Merge(options, "0:-1#999", "0:-1#5", ResourceIds.First));
    }

    [Fact]
    public void AResponseFromTheSameContainerAddsToTheToken()
    {
        var options = new QueryRequestOptions();
        options.SetSessionTokenOwner(ResourceIds.First);

        Assert.Equal("0:-1#5,1:-1#7", Merge(options, "0:-1#5,1:-1#6", "1:-1#7", ResourceIds.First));
        Assert.Equal("0:-1#5,1:-1#7", Merge(options, "0:-1#5", "1:-1#7", owner: null));
        Assert.Equal("0:-1#5", Merge(options, "0:-1#5", response: null, ResourceIds.First));
        Assert.Equal("future-token", Merge(options, "0:-1#5", "future-token", ResourceIds.First));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ResourceIds.Old)]
    public void AResponseFromAnotherContainerReplacesTheToken(string? previousOwner)
    {
        var options = new QueryRequestOptions();
        options.SetSessionTokenOwner(previousOwner);

        Assert.Equal("1:-1#7", Merge(options, "0:-1#5", "1:-1#7", ResourceIds.New));
        Assert.Equal(ResourceIds.New, options.Properties[CosmosSessionTokenHandler.OwnerPropertyName]);

        options.SetSessionTokenOwner(previousOwner);
        Assert.Null(Merge(options, "0:-1#5", response: null, ResourceIds.New));
    }

    private static string? Merge(RequestOptions options, string? token, string? response, string? owner)
    {
        using var message = new Answer(response, owner).ToResponse();
        return options.MergeSessionToken(token, message.Headers);
    }
}
