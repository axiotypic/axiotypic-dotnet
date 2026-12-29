// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics.Tracing;

namespace ConditioningStudy;

/// <summary>What the weighted fit could reuse: allocated types, and updates that repeat the same variances.</summary>
internal static class Reuse
{
    internal static void Run()
    {
        var history = Works.Surprises(60, gaps: false);
        using (var listener = new AllocationListener())
        {
            _ = Works.Average(history, 10_000);
            // The runtime delivers events on another thread.
            Thread.Sleep(1000);
            var types = listener.Bytes.OrderByDescending(p => p.Value).ToArray();
            var total = types.Sum(p => (double)p.Value);
            Console.Out.WriteLine("| Allocated type | Share of sampled bytes |");
            Console.Out.WriteLine("| --- | ---: |");
            foreach (var (type, bytes) in types.Take(12))
            {
                Console.WriteLine($"| `{type}` | {100 * bytes / total:F1}% |");
            }

            Console.WriteLine($"Samples: {listener.Samples}, {total:N0} bytes");
        }

        Console.Out.WriteLine("| Weighted fit | Rounds | Passes | Calls | Repeated variances | Best fit passes |");
        Console.Out.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: |");
        foreach (var (periods, gaps) in Works.Histories)
        {
            var (passes, updates, fit) = Works.WeightedUpdates(Works.Surprises(periods, gaps));
            var calls = updates.Sum(u => u.Count);
            var repeats = updates.Sum(u => u.RepeatedVariances());
            Console.WriteLine($"| {Works.Name("weighted", periods, gaps)} | {fit.Rounds.Length} | {passes:N0} | "
                + $"{calls:N0} | {100.0 * repeats / calls:F1}% | {fit.Best.Evaluations} |");
        }
    }

    // The runtime samples one object for about every 100 KB, so each sample stands for the bytes since the last.
    private sealed class AllocationListener : EventListener
    {
        private int _samples;

        internal ConcurrentDictionary<string, long> Bytes { get; } = new();
        internal int Samples => _samples;

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                EnableEvents(eventSource, EventLevel.Verbose, (EventKeywords)1);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventName?.StartsWith("GCAllocationTick", StringComparison.Ordinal) == true)
            {
                object? Field(string name) => eventData.Payload![eventData.PayloadNames!.IndexOf(name)];
                var bytes = Convert.ToInt64(Field("AllocationAmount64"), null);
                Bytes.AddOrUpdate($"{Field("TypeName")}", bytes, (_, sum) => sum + bytes);
                Interlocked.Increment(ref _samples);
            }
        }
    }
}
