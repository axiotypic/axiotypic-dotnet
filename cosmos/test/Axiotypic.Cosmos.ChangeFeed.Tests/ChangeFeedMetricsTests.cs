// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

public sealed class ChangeFeedMetricsTests
{
    private static readonly DateTimeOffset s_now = new(2026, 8, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PublishesEachMeasurement()
    {
        Assert.Equal(
            [
                "cosmos.change_feed.batches.failed = 1 {processor=orders-search}",
                "cosmos.change_feed.batches.processed = 1 {processor=orders-search}",
                "cosmos.change_feed.estimated_pending_items = 7 {processor=orders-search}",
                "cosmos.change_feed.items.processed = 1 {processor=orders-search}",
                "cosmos.change_feed.items.quarantined = 1 {processor=orders-search, reason=malformed}",
                "cosmos.change_feed.items.retries = 1 {processor=orders-search}",
                "cosmos.change_feed.last_processed_age = 90 s {processor=orders-search}",
            ],
            Collect("Axiotypic.Cosmos.ChangeFeed", configure: null));
    }

    [Fact]
    public void PublishesUnderConfiguredNames()
    {
        var measurements = Collect("Shop.Feeds", options =>
        {
            options.MeterName = "Shop.Feeds";
            options.InstrumentPrefix = "shop.feeds";
        });

        Assert.Equal(7, measurements.Count);
        Assert.All(measurements, text => Assert.StartsWith("shop.feeds.", text, StringComparison.Ordinal));
        Assert.Contains("shop.feeds.items.processed = 1 {processor=orders-search}", measurements);
    }

    [Theory]
    [InlineData("", "shop.feeds")]
    [InlineData("Shop.Feeds", " ")]
    public void RefusesAnEmptyName(string meterName, string prefix)
    {
        _ = Assert.Throws<OptionsValidationException>(() => Collect(meterName, options =>
        {
            options.MeterName = meterName;
            options.InstrumentPrefix = prefix;
        }));
    }

    private static List<string> Collect(string meterName, Action<ChangeFeedMetricsOptions>? configure)
    {
        var services = new ServiceCollection().AddMetrics();
        _ = services.AddSingleton<TimeProvider>(new FixedTimeProvider(s_now));
        _ = services.AddCosmosChangeFeedProcessor<ScriptedItemProcessor>("orders-search", static _ => { });

        if (configure is not null)
        {
            _ = services.Configure(configure);
        }

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IMeterFactory>();
        var measurements = new List<string>();

        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == meterName && ReferenceEquals(instrument.Meter.Scope, factory))
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };

        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument, value, tags));
        listener.Start();

        var metrics = provider.GetRequiredService<IChangeFeedMetrics>();
        metrics.RecordProcessed("orders-search");
        metrics.RecordRetry("orders-search");
        metrics.RecordQuarantined("orders-search", "malformed");
        metrics.RecordBatchFailed("orders-search");
        metrics.RecordBatchProcessed("orders-search", itemCount: 3);
        metrics.RecordEstimatedPendingItems("orders-search", 7);

        // The age is of the newest item, not the last one.
        metrics.RecordProcessedTimestamp("orders-search", s_now.AddSeconds(-90));
        metrics.RecordProcessedTimestamp("orders-search", s_now.AddSeconds(-120));

        listener.RecordObservableInstruments();
        measurements.Sort(StringComparer.Ordinal);
        return measurements;

        void Add<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            var unit = instrument.Unit is { } name ? $" {name}" : string.Empty;
            var tagText = string.Join(", ", tags.ToArray().Select(tag => $"{tag.Key}={tag.Value}"));
            measurements.Add($"{instrument.Name} = {value}{unit} {{{tagText}}}");
        }
    }
}
