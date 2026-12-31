// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedHostOptionsValidationTests
{
    [Fact]
    public void AcceptsAConfiguredProcessor()
    {
        Assert.True(Validate(Valid()).Succeeded);
    }

    [Fact]
    public void DoesNotValidateADisabledProcessor()
    {
        Assert.True(Validate(new ChangeFeedHostOptions()).Succeeded);
    }

    // An application can have options of this type that belong to no processor.
    [Fact]
    public void OptionsWithoutARegisteredProcessorCanHaveAnyUsableName()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var validation = new ChangeFeedHostOptionsValidation(services);

        Assert.True(validation.Validate("another name", Valid()).Succeeded);
        Assert.True(validation.Validate(null, Valid()).Succeeded);
    }

    [Fact]
    public void RequiresNames()
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.ProcessorName), options => options.ProcessorName = " ");
        AssertInvalid(nameof(ChangeFeedHostOptions.ProcessorVersion), options => options.ProcessorVersion = string.Empty);
        AssertInvalid(nameof(ChangeFeedHostOptions.DatabaseName), options => options.DatabaseName = string.Empty);
        AssertInvalid(nameof(ChangeFeedHostOptions.SourceContainerName), options => options.SourceContainerName = string.Empty);
        AssertInvalid(nameof(ChangeFeedHostOptions.LeaseContainerName), options => options.LeaseContainerName = string.Empty);
        AssertInvalid(
            nameof(ChangeFeedHostOptions.QuarantineContainerName),
            options => options.QuarantineContainerName = string.Empty);
    }

    [Fact]
    public void RefusesToWriteToTheSourceContainer()
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.QuarantineContainerName),
            options => options.QuarantineContainerName = options.SourceContainerName);
        AssertInvalid(
            nameof(ChangeFeedHostOptions.LeaseContainerName),
            options => options.LeaseContainerName = options.SourceContainerName);
    }

    // The SDK starts the id of each lease document with the name, and puts the name in a query as it is.
    [Theory]
    [InlineData("orders/search")]
    [InlineData("orders\\search")]
    [InlineData("orders?search")]
    [InlineData("orders#search")]
    [InlineData("order's-search")]
    [InlineData("orders%2Fsearch")]
    public void RefusesAProcessorNameThatCannotNameALease(string name)
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.ProcessorName), options => options.ProcessorName = name);
    }

    // The two need different partition key paths.
    [Fact]
    public void RefusesOneContainerForLeasesAndQuarantineRecords()
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.QuarantineContainerName),
            options => options.QuarantineContainerName = options.LeaseContainerName);

        var options = Valid();
        options.QuarantineContainerName = options.LeaseContainerName;
        Assert.True(Validate(options, storeKey: options.ProcessorName).Succeeded);
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("")]
    public void IgnoresTheQuarantineContainerWhenTheProcessorHasAStoreOfItsOwn(string container)
    {
        var options = Valid();
        options.QuarantineContainerName = container;

        Assert.True(Validate(options, storeKey: options.ProcessorName).Succeeded);
        Assert.True(Validate(options, storeKey: "another-processor").Failed);
    }

    [Fact]
    public void RefusesAnEmptyInstanceName()
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.InstanceName), options => options.InstanceName = " ");
    }

    [Theory]
    [InlineData("partition")]
    [InlineData("/")]
    [InlineData("")]
    [InlineData(null)]
    public void RequiresThePartitionKeyPathToBeAPath(string? path)
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.SourcePartitionKeyPath),
            options => options.SourcePartitionKeyPath = path!);
    }

    [Fact]
    public void RefusesTwoStartPositions()
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.StartTime), options =>
        {
            options.StartFromBeginning = true;
            options.StartTime = DateTimeOffset.UnixEpoch;
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue + 1L)]
    public void RefusesATimeToLiveThatCosmosCannotStore(long seconds)
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.QuarantineTimeToLive),
            options => options.QuarantineTimeToLive = TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void AcceptsTheLongestTimeToLive()
    {
        var options = Valid();
        options.QuarantineTimeToLive = TimeSpan.FromSeconds(int.MaxValue);

        Assert.True(Validate(options).Succeeded);
    }

    [Fact]
    public void RefusesRetriesThatCannotWork()
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.MaxAttempts), options => options.MaxAttempts = 0);
        AssertInvalid(nameof(ChangeFeedHostOptions.MaxAttempts), options => options.MaxAttempts = 101);
        AssertInvalid(
            nameof(ChangeFeedHostOptions.RetryDelay),
            options => options.RetryDelay = TimeSpan.FromSeconds(-1));
        AssertInvalid(nameof(ChangeFeedHostOptions.MaxRetryDelay), options =>
        {
            options.RetryDelay = TimeSpan.FromSeconds(10);
            options.MaxRetryDelay = TimeSpan.FromSeconds(1);
        });
    }

    [Fact]
    public void RefusesLimitsThatAreTooSmall()
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.MaxQuarantinedDocumentBytes),
            options => options.MaxQuarantinedDocumentBytes = -1);
        AssertInvalid(nameof(ChangeFeedHostOptions.MaxItemsPerBatch), options => options.MaxItemsPerBatch = 0);
    }

    // The longest interval is what a timer accepts, 4,294,967,294 milliseconds.
    [Theory]
    [InlineData(-TimeSpan.TicksPerMillisecond)]
    [InlineData(0)]
    [InlineData(TimeSpan.TicksPerMillisecond - 1)]
    [InlineData((4_294_967_294 * TimeSpan.TicksPerMillisecond) + 1)]
    public void RefusesIntervalsThatATimerCannotWait(long ticks)
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.PollInterval),
            options => options.PollInterval = TimeSpan.FromTicks(ticks));
        AssertInvalid(
            nameof(ChangeFeedHostOptions.LagEstimateInterval),
            options => options.LagEstimateInterval = TimeSpan.FromTicks(ticks));
    }

    [Theory]
    [InlineData(TimeSpan.TicksPerMillisecond)]
    [InlineData(4_294_967_294 * TimeSpan.TicksPerMillisecond)]
    public void AcceptsIntervalsThatATimerCanWait(long ticks)
    {
        var options = Valid();
        options.PollInterval = options.LagEstimateInterval = TimeSpan.FromTicks(ticks);

        Assert.True(Validate(options).Succeeded);

        // The host and the SDK pass the intervals to these, which throw for a time they cannot wait.
        using var timer = new PeriodicTimer(options.LagEstimateInterval);
        Assert.True(Task.Delay(options.PollInterval.Value, new CancellationToken(canceled: true)).IsCanceled);
    }

    private static void AssertInvalid(string expectedName, Action<ChangeFeedHostOptions> change)
    {
        var options = Valid();
        change(options);

        var result = Validate(options);

        Assert.True(result.Failed);
        Assert.Contains(expectedName, Assert.Single(result.Failures!), StringComparison.Ordinal);
    }

    private static ValidateOptionsResult Validate(ChangeFeedHostOptions options, string? storeKey = null)
    {
        var services = new ServiceCollection();

        if (storeKey is not null)
        {
            _ = services.AddKeyedSingleton<IChangeFeedQuarantineStore, FakeQuarantineStore>(storeKey);
        }

        using var serviceProvider = services.BuildServiceProvider();

        return new ChangeFeedHostOptionsValidation(serviceProvider).Validate(options.ProcessorName, options);
    }

    private static ChangeFeedHostOptions Valid()
    {
        return new ChangeFeedHostOptions
        {
            Enabled = true,
            ProcessorName = "orders-search",
            DatabaseName = "shop",
            SourceContainerName = "orders",
            LeaseContainerName = "orders-leases",
            QuarantineContainerName = "orders-quarantine",
        };
    }
}
