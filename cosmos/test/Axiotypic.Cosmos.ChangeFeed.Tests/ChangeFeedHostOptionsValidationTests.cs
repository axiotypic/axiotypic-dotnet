// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedHostOptionsValidationTests
{
    [Fact]
    public void AcceptsAConfiguredProcessor()
    {
        Assert.True(new ChangeFeedHostOptionsValidation().Validate(null, Valid()).Succeeded);
    }

    [Fact]
    public void DoesNotValidateADisabledProcessor()
    {
        Assert.True(new ChangeFeedHostOptionsValidation().Validate(null, new ChangeFeedHostOptions()).Succeeded);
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
    public void RefusesAnEmptyInstanceName()
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.InstanceName), options => options.InstanceName = " ");
    }

    [Fact]
    public void RequiresThePartitionKeyPathToBeAPath()
    {
        AssertInvalid(
            nameof(ChangeFeedHostOptions.SourcePartitionKeyPath),
            options => options.SourcePartitionKeyPath = "partition");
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

        Assert.True(new ChangeFeedHostOptionsValidation().Validate(null, options).Succeeded);
    }

    [Fact]
    public void RefusesRetriesThatCannotWork()
    {
        AssertInvalid(nameof(ChangeFeedHostOptions.MaxAttempts), options => options.MaxAttempts = 0);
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
        AssertInvalid(
            nameof(ChangeFeedHostOptions.LagEstimateInterval),
            options => options.LagEstimateInterval = TimeSpan.Zero);
    }

    private static void AssertInvalid(string expectedName, Action<ChangeFeedHostOptions> change)
    {
        var options = Valid();
        change(options);

        var result = new ChangeFeedHostOptionsValidation().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(expectedName, Assert.Single(result.Failures!), StringComparison.Ordinal);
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
