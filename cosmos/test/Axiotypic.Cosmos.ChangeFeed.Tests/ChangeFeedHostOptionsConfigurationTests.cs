// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedHostOptionsConfigurationTests
{
    private const string CurrentName = nameof(ChangeFeedHostOptions.CosmosClientServiceKey);
    private const string ObsoleteName = "CosmosClientKey";

    [Theory]
    [InlineData(CurrentName)]
    [InlineData(ObsoleteName)]
    public void EitherNameSelectsTheKeyedClient(string name)
    {
        var options = Bind((name, "shop"));

        Assert.Equal("shop", options.ClientServiceKey);
        Assert.True(IsValid(options));
        AssertSelects(options, keyed: true);
    }

    [Fact]
    public void WithoutSettingsTheDefaultClientAndBatchSizeApply()
    {
        var options = Bind();

        Assert.Null(options.ClientServiceKey);
        Assert.Null(options.MaxItemsPerBatch);
        Assert.True(IsValid(options));
        AssertSelects(options, keyed: false);
    }

    [Fact]
    public void BothNamesCanHaveTheSameKey()
    {
        var options = Bind((CurrentName, "shop"), (ObsoleteName, "shop"));

        Assert.True(IsValid(options));
        AssertSelects(options, keyed: true);
    }

    [Theory]
    [InlineData(CurrentName, ObsoleteName)]
    [InlineData(ObsoleteName, CurrentName)]
    public void TheNamesCannotHaveDifferentKeys(string first, string second)
    {
        var options = Bind((first, "secret-1"), (second, "secret-2"));

        var failure = Assert.Single(Validate(options).Failures!);

        Assert.Contains(CurrentName, failure, StringComparison.Ordinal);
        Assert.Contains(ObsoleteName, failure, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", failure, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CurrentName, ObsoleteName)]
    [InlineData(ObsoleteName, CurrentName)]
    public void ALaterSourceCannotReplaceAKeyUnderTheOtherName(string first, string second)
    {
        var options = Bind((first, "shop"));
        Configuration((second, "other")).Bind(options);

        Assert.False(IsValid(options));
    }

    [Theory]
    [InlineData(CurrentName, ObsoleteName)]
    [InlineData(ObsoleteName, CurrentName)]
    public void AKeyThatRepeatsAnEarlierOneStillCounts(string first, string second)
    {
        var options = Bind((first, "shop"));
        Configuration((second, "shop"), (first, "other")).Bind(options);

        Assert.False(IsValid(options));
    }

    [Fact]
    public void ALaterSourceCanSettleADifference()
    {
        var options = Bind((CurrentName, "other"), (ObsoleteName, "shop"));
        Configuration((CurrentName, "shop"), (ObsoleteName, "shop")).Bind(options);

        Assert.True(IsValid(options));
        AssertSelects(options, keyed: true);
    }

    [Theory]
    [InlineData(CurrentName)]
    [InlineData(ObsoleteName)]
    public void TheSameNameCanBeSetAgain(string name)
    {
        var options = Bind((name, "other"));
        Configuration((name, "shop")).Bind(options);

        Assert.True(IsValid(options));
        AssertSelects(options, keyed: true);
    }

    [Fact]
    public void AKeyCanBeAnyObject()
    {
        var options = Bind();
        options.CosmosClientServiceKey = DayOfWeek.Monday;

        using var client = CreateClient();
        using var services = new ServiceCollection()
            .AddKeyedSingleton(DayOfWeek.Monday, client)
            .BuildServiceProvider();

        Assert.True(IsValid(options));
        Assert.Same(client, options.GetCosmosClient(services));
    }

#pragma warning disable CS0618 // This test is of the obsolete name.
    [Fact]
    public void EachNameHasItsOwnValue()
    {
        var options = new ChangeFeedHostOptions { CosmosClientKey = "shop" };
        Assert.Null(options.CosmosClientServiceKey);
        Assert.Equal("shop", options.ClientServiceKey);

        options.CosmosClientServiceKey = "other";
        options.CosmosClientKey = null;
        Assert.Equal("other", options.ClientServiceKey);
    }
#pragma warning restore CS0618

    [Theory]
    [InlineData("1", true)]
    [InlineData("100", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    public void TheBatchSizeMustBePositive(string value, bool valid)
    {
        Assert.Equal(valid, IsValid(Bind((nameof(ChangeFeedHostOptions.MaxItemsPerBatch), value))));
    }

    private static void AssertSelects(ChangeFeedHostOptions options, bool keyed)
    {
        using var defaultClient = CreateClient();
        using var keyedClient = CreateClient();
        using var services = new ServiceCollection()
            .AddSingleton(defaultClient)
            .AddKeyedSingleton("shop", keyedClient)
            .BuildServiceProvider();

        Assert.Same(keyed ? keyedClient : defaultClient, options.GetCosmosClient(services));
    }

    // It makes no request.
    private static CosmosClient CreateClient()
    {
        return new CosmosClient("AccountEndpoint=https://localhost/;AccountKey=AAAA");
    }

    private static ChangeFeedHostOptions Bind(params (string Name, string Value)[] settings)
    {
        var options = new ChangeFeedHostOptions
        {
            Enabled = true,
            ProcessorName = "orders-search",
            DatabaseName = "shop",
            SourceContainerName = "orders",
            LeaseContainerName = "orders-leases",
            QuarantineContainerName = "orders-quarantine",
        };

        Configuration(settings).Bind(options);
        return options;
    }

    private static IConfiguration Configuration(params (string Name, string Value)[] settings)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Name, (string?)setting.Value)))
            .Build();
    }

    private static bool IsValid(ChangeFeedHostOptions options)
    {
        return Validate(options).Succeeded;
    }

    private static ValidateOptionsResult Validate(ChangeFeedHostOptions options)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        return new ChangeFeedHostOptionsValidation(services).Validate(options.ProcessorName, options);
    }
}
