// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Extensions.Logging;

namespace Axiotypic.Cosmos.ChangeFeed;

internal static partial class ChangeFeedLog
{
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "Starting change feed processor '{ProcessorName}' instance '{InstanceName}' over {DatabaseName}/{SourceContainerName}")]
    public static partial void StartingProcessor(
        ILogger logger,
        string processorName,
        string instanceName,
        string databaseName,
        string sourceContainerName);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Information,
        Message = "Stopped change feed processor '{ProcessorName}'")]
    public static partial void StoppedProcessor(ILogger logger, string processorName);

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Debug,
        Message = "Processor '{ProcessorName}' handling {ItemCount} changes for lease {LeaseToken} ({RequestCharge} RU)")]
    public static partial void HandlingChanges(
        ILogger logger,
        string processorName,
        int itemCount,
        string leaseToken,
        double requestCharge);

    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Warning,
        Message = "Processor '{ProcessorName}' retrying item '{ItemId}' after attempt {Attempt} failed transiently; waiting {Delay}")]
    public static partial void RetryingItem(
        ILogger logger,
        string processorName,
        string itemId,
        int attempt,
        TimeSpan delay,
        Exception exception);

    [LoggerMessage(
        EventId = 5,
        Level = LogLevel.Information,
        Message = "Processor '{ProcessorName}' processed item '{ItemId}' on attempt {Attempt}")]
    public static partial void ItemRecoveredAfterRetries(
        ILogger logger,
        string processorName,
        string itemId,
        int attempt);

    // Leaves out the exception, which ProcessorErrorNotification records.
    [LoggerMessage(
        EventId = 6,
        Level = LogLevel.Error,
        Message = "Processor '{ProcessorName}' could not process item '{ItemId}' after {Attempt} attempts; the batch was not checkpointed and will be redelivered")]
    public static partial void BatchFailedAfterRetries(
        ILogger logger,
        string processorName,
        string itemId,
        int attempt);

    [LoggerMessage(
        EventId = 7,
        Level = LogLevel.Error,
        Message = "Processor '{ProcessorName}' is quarantining item '{ItemId}' of type '{DocumentType}': the failure is permanent")]
    public static partial void QuarantiningPermanentFailure(
        ILogger logger,
        string processorName,
        string itemId,
        string documentType,
        Exception exception);

    [LoggerMessage(
        EventId = 8,
        Level = LogLevel.Error,
        Message = "Processor '{ProcessorName}' is quarantining a malformed document as '{ItemId}': it has no usable id")]
    public static partial void QuarantiningMalformedItem(ILogger logger, string processorName, string itemId);

    [LoggerMessage(
        EventId = 9,
        Level = LogLevel.Warning,
        Message = "Processor '{ProcessorName}' quarantined item '{ItemId}' as '{QuarantineId}': {Reason}")]
    public static partial void QuarantinedItem(
        ILogger logger,
        string processorName,
        string itemId,
        string quarantineId,
        string reason);

    [LoggerMessage(
        EventId = 10,
        Level = LogLevel.Error,
        Message = "Change feed processor '{ProcessorName}' reported an error on lease {LeaseToken}")]
    public static partial void ProcessorErrorNotification(
        ILogger logger,
        string processorName,
        string leaseToken,
        Exception exception);

    [LoggerMessage(
        EventId = 11,
        Level = LogLevel.Information,
        Message = "Change feed processor '{ProcessorName}' is disabled by configuration and will not start")]
    public static partial void ProcessorDisabled(ILogger logger, string processorName);

    [LoggerMessage(
        EventId = 12,
        Level = LogLevel.Warning,
        Message = "Processor '{ProcessorName}' could not refresh its change feed lag estimate")]
    public static partial void LagEstimateFailed(ILogger logger, string processorName, Exception exception);

    [LoggerMessage(
        EventId = 13,
        Level = LogLevel.Debug,
        Message = "Processor '{ProcessorName}' estimates {PendingItems} items pending across {LeaseCount} leases")]
    public static partial void LagEstimated(
        ILogger logger,
        string processorName,
        long pendingItems,
        int leaseCount);

    [LoggerMessage(
        EventId = 14,
        Level = LogLevel.Warning,
        Message = "Failed to stop change feed processor '{ProcessorName}'")]
    public static partial void StopProcessorFailed(ILogger logger, string processorName, Exception exception);

    [LoggerMessage(
        EventId = 15,
        Level = LogLevel.Warning,
        Message = "Processor '{ProcessorName}' could not record a metric")]
    public static partial void RecordMetricFailed(ILogger logger, string processorName, Exception exception);

    [LoggerMessage(
        EventId = 16,
        Level = LogLevel.Information,
        Message = "Processor '{ProcessorName}' stopped partway through a batch for lease {LeaseToken}, which will be delivered again")]
    public static partial void BatchCanceled(ILogger logger, string processorName, string leaseToken);

    [LoggerMessage(
        EventId = 17,
        Level = LogLevel.Information,
        Message = "Processor '{ProcessorName}' lost lease {LeaseToken} to another instance, which continues from the last checkpoint")]
    public static partial void LeaseLost(ILogger logger, string processorName, string leaseToken);

    [LoggerMessage(
        EventId = 18,
        Level = LogLevel.Warning,
        Message = "Processor '{ProcessorName}' keeps the name that it was registered with, which identifies its leases; remove the later configuration that set ProcessorName to '{IgnoredName}'")]
    public static partial void ProcessorNameIgnored(ILogger logger, string processorName, string? ignoredName);
}
