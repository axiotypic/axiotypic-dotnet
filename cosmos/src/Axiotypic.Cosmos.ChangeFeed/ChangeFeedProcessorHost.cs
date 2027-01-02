// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Runs one Cosmos change feed processor. It passes each batch to a <see cref="ChangeFeedBatchProcessor"/>
/// and keeps the lag estimate current.
/// </summary>
internal sealed class ChangeFeedProcessorHost : BackgroundService
{
    // The registered processor name. It is also the name of the options and the key of the services.
    private readonly string _optionsName;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsMonitor<ChangeFeedHostOptions> _optionsMonitor;
    private readonly ChangeFeedStartupOptions _startupOptions;
    private readonly GuardedChangeFeedMetrics _metrics;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ChangeFeedProcessorHost> _logger;

    public ChangeFeedProcessorHost(
        string optionsName,
        IServiceProvider serviceProvider,
        IOptionsMonitor<ChangeFeedHostOptions> optionsMonitor,
        ChangeFeedStartupOptions startupOptions,
        IChangeFeedMetrics metrics,
        IHostEnvironment hostEnvironment,
        TimeProvider timeProvider,
        ILogger<ChangeFeedProcessorHost> logger)
    {
        _optionsName = optionsName;
        _serviceProvider = serviceProvider;
        _optionsMonitor = optionsMonitor;
        _startupOptions = startupOptions;
        _metrics = new GuardedChangeFeedMetrics(metrics, logger);
        _hostEnvironment = hostEnvironment;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // The monitor gives the same object to everyone who asks for it.
        var options = _optionsMonitor.Get(_optionsName).Copy();

        // Validation refuses another name, but an application can replace the monitor with one that does not validate.
        // Fail here and not in ExecuteAsync, whose exceptions a host can be set to ignore. A blank name conflicts with
        // nothing, so the registered one is used.
        if (options.Enabled
            && !string.IsNullOrWhiteSpace(options.ProcessorName)
            && !string.Equals(options.ProcessorName, _optionsName, StringComparison.Ordinal))
        {
            throw new OptionsValidationException(
                _optionsName,
                typeof(ChangeFeedHostOptions),
                [ChangeFeedHostOptionsValidation.DescribeRename(_optionsName, options.ProcessorName)]);
        }

        // The health check reads these too, so that a later change to the options does not make it check something else.
        _startupOptions.Value = options;
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _startupOptions.Value!;

        if (!options.Enabled)
        {
            ChangeFeedLog.ProcessorDisabled(_logger, _optionsName);
            return;
        }

        var processorName = GetEffectiveProcessorName(options);
        var instanceName = options.InstanceName ?? GetDefaultInstanceName();

        var database = options.GetCosmosClient(_serviceProvider).GetDatabase(options.DatabaseName);
        var sourceContainer = database.GetContainer(options.SourceContainerName);
        var leaseContainer = database.GetContainer(options.LeaseContainerName);

        var processor = BuildProcessor(
            sourceContainer,
            leaseContainer,
            CreateBatchProcessor(processorName, database, options),
            processorName,
            instanceName,
            options);

        ChangeFeedLog.StartingProcessor(
            _logger, processorName, instanceName, options.DatabaseName, options.SourceContainerName);

        await processor.StartAsync().ConfigureAwait(false);

        try
        {
            await EstimateLagPeriodicallyAsync(
                sourceContainer, leaseContainer, processorName, options, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is shutting down.
        }
        finally
        {
            // Stopping releases the leases, so that another instance can take them without waiting for them
            // to expire.
            try
            {
                await processor.StopAsync().ConfigureAwait(false);
                ChangeFeedLog.StoppedProcessor(_logger, processorName);
            }
#pragma warning disable CA1031 // Do not catch general exception types. This must not fail the host's shutdown.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                ChangeFeedLog.StopProcessorFailed(_logger, processorName, exception);
            }
        }
    }

    private ChangeFeedBatchProcessor CreateBatchProcessor(
        string processorName,
        Database database,
        ChangeFeedHostOptions options)
    {
        return new ChangeFeedBatchProcessor(
            processorName,
            options,
            ResolveQuarantineStore(database, options),
            ResolveClassifier(),
            _metrics,
            _timeProvider,
            _logger);
    }

    private ChangeFeedProcessor BuildProcessor(
        Container sourceContainer,
        Container leaseContainer,
        ChangeFeedBatchProcessor batchProcessor,
        string processorName,
        string instanceName,
        ChangeFeedHostOptions options)
    {
        var builder = sourceContainer
            .GetChangeFeedProcessorBuilder(
                processorName,
                (ChangeFeedProcessorContext context, Stream changes, CancellationToken cancellationToken)
                    => HandleChangesAsync(batchProcessor, processorName, context, changes, cancellationToken))
            .WithInstanceName(instanceName)
            .WithLeaseContainer(leaseContainer)
            .WithErrorNotification((leaseToken, exception) =>
            {
                LogProcessorError(processorName, leaseToken, exception);
                return Task.CompletedTask;
            });

        if (options.StartFromBeginning)
        {
            // This value, in UTC, is how the SDK is told to start from the beginning.
            builder = builder.WithStartTime(DateTime.MinValue.ToUniversalTime());
        }
        else if (options.StartTime is { } startTime)
        {
            builder = builder.WithStartTime(startTime.UtcDateTime);
        }

        if (options.MaxItemsPerBatch is { } maxItems)
        {
            builder = builder.WithMaxItems(maxItems);
        }

        if (options.PollInterval is { } pollInterval)
        {
            builder = builder.WithPollInterval(pollInterval);
        }

        return builder.Build();
    }

    private async Task HandleChangesAsync(
        ChangeFeedBatchProcessor batchProcessor,
        string processorName,
        ChangeFeedProcessorContext context,
        Stream changes,
        CancellationToken cancellationToken)
    {
        try
        {
            await ProcessChangesAsync(batchProcessor, processorName, context, changes, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested)
        {
            // The SDK reports anything that this throws as an error, and it must throw, or the SDK would save the
            // position after the batch.
            throw new BatchCanceledException(exception);
        }
    }

    private async Task ProcessChangesAsync(
        ChangeFeedBatchProcessor batchProcessor,
        string processorName,
        ChangeFeedProcessorContext context,
        Stream changes,
        CancellationToken cancellationToken)
    {
        // The batch processor counts the failures inside it, so this counts only those before and after.
        var insideBatchProcessor = false;

        try
        {
            var page = await JsonSerializer
                .DeserializeAsync(changes, ChangeFeedJsonContext.Shared.ChangeFeedPage, cancellationToken)
                .ConfigureAwait(false);

            var documents = page?.Documents
                ?? throw new InvalidDataException("The change feed response has no array of documents.");

            if (documents.Count == 0)
            {
                return;
            }

            ChangeFeedLog.HandlingChanges(
                _logger, processorName, documents.Count, context.LeaseToken, context.Headers.RequestCharge);

            // Each batch has a scope of its own, so an item processor can use scoped services such as a DbContext.
            var scope = _serviceProvider.CreateAsyncScope();
            await using var scopeDisposal = scope.ConfigureAwait(false);

            var itemProcessor = scope.ServiceProvider.GetRequiredKeyedService<IChangeFeedItemProcessor>(_optionsName);

            insideBatchProcessor = true;

            await batchProcessor.ProcessBatchAsync(
                itemProcessor, context.LeaseToken, documents, cancellationToken).ConfigureAwait(false);

            insideBatchProcessor = false;
        }
        catch (Exception) when (!insideBatchProcessor && !cancellationToken.IsCancellationRequested)
        {
            _metrics.RecordBatchFailed(processorName);
            throw;
        }
    }

    // The SDK reports a canceled batch and a lost lease as errors, although both are routine. What the handler throws
    // arrives inside a ChangeFeedProcessorUserException, so a CosmosException that is not in one comes from the SDK. It
    // uses this status only for a lease that has another owner.
    private void LogProcessorError(string processorName, string leaseToken, Exception exception)
    {
        switch (exception)
        {
            case ChangeFeedProcessorUserException { InnerException: BatchCanceledException }:
                ChangeFeedLog.BatchCanceled(_logger, processorName, leaseToken);
                break;

            case CosmosException { StatusCode: HttpStatusCode.PreconditionFailed }:
                ChangeFeedLog.LeaseLost(_logger, processorName, leaseToken);
                break;

            default:
                ChangeFeedLog.ProcessorErrorNotification(_logger, processorName, leaseToken, exception);
                break;
        }
    }

    private async Task EstimateLagPeriodicallyAsync(
        Container sourceContainer,
        Container leaseContainer,
        string processorName,
        ChangeFeedHostOptions options,
        CancellationToken cancellationToken)
    {
        var estimator = sourceContainer.GetChangeFeedEstimator(processorName, leaseContainer);

        using var timer = new PeriodicTimer(options.LagEstimateInterval, _timeProvider);

        do
        {
            await RefreshLagEstimateAsync(estimator, processorName, cancellationToken).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
    }

    private async Task RefreshLagEstimateAsync(
        ChangeFeedEstimator estimator,
        string processorName,
        CancellationToken cancellationToken)
    {
        try
        {
            var pending = 0L;
            var leases = 0;

            using var iterator = estimator.GetCurrentStateIterator();

            while (iterator.HasMoreResults)
            {
                var response = await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false);

                foreach (var state in response)
                {
                    pending += state.EstimatedLag;
                    leases++;
                }
            }

            _metrics.RecordEstimatedPendingItems(processorName, pending);

            ChangeFeedLog.LagEstimated(_logger, processorName, pending, leases);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Do not catch general exception types
        // The estimate is only a signal. If its failure left ExecuteAsync, the processor would stop and take
        // the host with it.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            ChangeFeedLog.LagEstimateFailed(_logger, processorName, exception);
        }
    }

    private IChangeFeedQuarantineStore ResolveQuarantineStore(Database database, ChangeFeedHostOptions options)
    {
        return _serviceProvider.GetKeyedService<IChangeFeedQuarantineStore>(_optionsName)
            ?? new CosmosChangeFeedQuarantineStore(database.GetContainer(options.QuarantineContainerName));
    }

    private IChangeFeedFailureClassifier ResolveClassifier()
    {
        return _serviceProvider.GetKeyedService<IChangeFeedFailureClassifier>(_optionsName)
            ?? _serviceProvider.GetService<IChangeFeedFailureClassifier>()
            ?? ChangeFeedFailureClassifier.Default;
    }

    private string GetEffectiveProcessorName(ChangeFeedHostOptions options)
    {
        return options.IsolateProcessorNamePerMachine && _hostEnvironment.IsDevelopment()
            ? string.Create(CultureInfo.InvariantCulture, $"{_optionsName}-{Environment.MachineName}")
            : _optionsName;
    }

    // The process ID keeps two instances on one machine from claiming each other's leases.
    private static string GetDefaultInstanceName()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Environment.MachineName}/{Environment.ProcessId}");
    }

    /// <summary>
    /// Tells the error callback that a batch stopped because the host is shutting down or has lost the lease.
    /// </summary>
    private sealed class BatchCanceledException(Exception innerException)
        : OperationCanceledException("The batch was canceled.", innerException);
}
