// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Benchmarks;

/// <summary>Times completed and interrupted work with one or two callers in the same process.</summary>
internal static class CancellationMeasurements
{
    private const int Width = 640;
    private const int Height = 480;
    private const int Repeats = 5;

    public static void Run()
    {
        var figure = PlotBenchmarks.CreateFigure(100_000);
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var prepared = figure.Prepare();
        var size = new SizeD(Width, Height);
        var picture = Layout().Picture;
        Console.WriteLine($"Runtime {Environment.Version}. {Environment.ProcessorCount} logical processors.");
        Console.WriteLine(string.Join(',', "Phase", "workers", "mode", "median ms", "median bytes/worker",
            "median ms from request to stop", "stopped", "completed after request", "completed before request"));
        foreach (var (name, source) in CreateFigures(1_000_000).Prepend(("points", figure)))
        {
            Measure($"Prepare {name}", (_, token) => source.Prepare(token), "plain", "observed", "boundary", "cancel");
        }

        // Give tiered compilation time to optimize the repeated layout before comparing the two paths.
        for (var i = 0; i < 40; i++)
        {
            Layout();
        }

        Measure("Layout", (pixels, token) =>
        {
            _ = token.CanBeCanceled
                ? prepared.Layout(size, style, CultureInfo.InvariantCulture, token)
                : Layout();
        }, "plain", "observed", "boundary", "cancel", "later");
        Measure("Raster", (pixels, token) => Rasterizer.RenderInto(picture, pixels, Width * 4, cancellationToken: token),
            "plain", "observed", "cancel", "later");

        PlotLayout Layout() => prepared.Layout(size, style, CultureInfo.InvariantCulture);
    }

    /// <summary>Makes one figure for each kind of statistic that can take long to prepare.</summary>
    private static IEnumerable<(string Name, Figure Figure)> CreateFigures(int count)
    {
        var values = new double[count];
        var groups = new string[count];
        for (var i = 0; i < count; i++)
        {
            // The values lie between -2 and 2, in no order.
            values[i] = Math.Sin(i) + Math.Sin(0.7 * i);
            groups[i] = (i % 8).ToString(CultureInfo.InvariantCulture);
        }

        var edges = Enumerable.Range(0, 41).Select(i => (i - 20) / 10.0).ToArray();
        yield return ("histogram", Create(Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Count)));
        yield return ("counts", Create(Mark.Counts(groups)));
        yield return ("box plot", Create(Mark.BoxPlot(groups, values)));
        yield return ("violin plot", Create(Mark.Violin(groups, values)));
        yield return ("empirical distribution", Create(Mark.Ecdf(values)));
        yield return ("contours", Create(Mark.Contours((x, y) => Math.Sin(x) * Math.Cos(y), new(0, 10), new(0, 10), 1000, count / 1000)));

        static Figure Create(Layer layer) => Figure.Single(Panel.Create(layer));
    }

    private static void Measure(string phase, Action<byte[], CancellationToken> run, params string[] modes)
    {
        foreach (var workers in new[] { 1, 2 })
        {
            var buffers = Enumerable.Range(0, workers).Select(_ => new byte[Width * Height * 4]).ToArray();

            // Interleave trials. Exclude thread creation, the input snapshots and the output storage.
            for (var i = 0; i < 2; i++)
            {
                foreach (var mode in modes)
                {
                    Trial(mode);
                }
            }

            var samples = Enumerable.Range(0, Repeats).Select(_ => modes.Select(Trial).ToArray()).ToArray();
            foreach (var (index, mode) in modes.Index())
            {
                var trials = samples.Select(sample => sample[index]).ToArray();
                var duration = trials.Select(t => t.Duration).Order().ElementAt(Repeats / 2);
                var bytes = trials.Select(t => t.Bytes).Order().ElementAt(Repeats / 2);
                var delay = trials.Select(t => t.Delay).Order().ElementAt(Repeats / 2);
                var stopped = trials.Sum(t => t.Stopped);
                var before = trials.Sum(t => t.Before);
                var after = mode is "boundary" or "cancel" or "later" ? (workers * Repeats) - stopped - before : 0;
                Console.WriteLine(FormattableString.Invariant(
                    $"{phase},{workers},{mode},{duration:F3},{bytes:F0},{delay:F3},{stopped},{after},{before}"));
            }

            // The last trial requested cancellation during rendering. Reuse its buffers only after joining all workers.
            if (phase == "Raster")
            {
                var expected = new byte[Width * Height * 4];
                run(expected, CancellationToken.None);
                foreach (var buffer in buffers)
                {
                    run(buffer, CancellationToken.None);
                    if (!buffer.AsSpan().SequenceEqual(expected))
                    {
                        throw new InvalidOperationException("Reusing the pixel buffer changed the image.");
                    }
                }
            }

            (double Duration, double Bytes, double Delay, int Stopped, int Before) Trial(string mode)
            {
                using var source = new CancellationTokenSource();
                using var ready = new CountdownEvent(workers);
                using var start = new ManualResetEventSlim();
                using var running = new CountdownEvent(workers);
                var token = mode is "plain" or "boundary" ? CancellationToken.None : source.Token;
                var tasks = buffers.Select(buffer => Task.Factory.StartNew(() =>
                {
                    ready.Signal();
                    start.Wait();
                    var begin = Stopwatch.GetTimestamp();
                    running.Signal();
                    var allocated = GC.GetAllocatedBytesForCurrentThread();
                    var canceled = false;
                    try
                    {
                        run(buffer, token);
                    }
                    catch (OperationCanceledException ex) when (token.IsCancellationRequested && ex.CancellationToken == token)
                    {
                        canceled = true;
                    }

                    return (Begin: begin, End: Stopwatch.GetTimestamp(), Bytes: GC.GetAllocatedBytesForCurrentThread() - allocated, Canceled: canceled);
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();

                ready.Wait();
                start.Set();
                running.Wait();
                var requested = 0L;
                if (mode is "boundary" or "cancel" or "later")
                {
                    var wait = mode == "later" ? (phase == "Layout" ? 10 : 100) : 1;
                    var since = Stopwatch.GetTimestamp();
                    while (Stopwatch.GetElapsedTime(since).TotalMilliseconds < wait)
                    {
                        Thread.SpinWait(32);
                    }

                    requested = Stopwatch.GetTimestamp();
                    source.Cancel();
                }

                var results = Task.WhenAll(tasks).GetAwaiter().GetResult();
                var end = results.Max(r => r.End);
                var duration = Stopwatch.GetElapsedTime(results.Min(r => r.Begin), end).TotalMilliseconds;
                var delay = requested == 0 ? 0 : Math.Max(0, Stopwatch.GetElapsedTime(requested, end).TotalMilliseconds);
                return (duration, results.Average(r => r.Bytes), delay, results.Count(r => r.Canceled), results.Count(r => r.End <= requested));
            }
        }
    }
}
