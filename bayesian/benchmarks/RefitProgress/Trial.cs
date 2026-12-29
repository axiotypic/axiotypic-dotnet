// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using static Axiotypic.Statistics.Bayesian.Benchmarks.Outcome;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

internal enum Observer { None, Events, Slow, Latest, Poll }

internal static class Trial
{
    internal static string Measure(Batch batch, int workers, Observer observer, Outcome? reference, bool fail = false,
        string? stopAt = null)
    {
        using var source = new CancellationTokenSource();
        var probe = stopAt is null ? null : new StopProbe(source, stopAt);
        var events = new List<RefitProgress>();
        var latest = observer is Observer.Latest or Observer.Poll ? new Latest(batch.Schedule) : null;
        using var first = new ManualResetEventSlim();
        Action<RefitProgress>? publish = observer switch
        {
            Observer.None => null,
            Observer.Events => events.Add,
            Observer.Slow => Slow,
            Observer.Poll => WakeReader,
            _ => latest!.Publish,
        };

        using var done = new ManualResetEventSlim();
        using var ready = new ManualResetEventSlim();
        var reader = observer == Observer.Poll
            ? Task.Factory.StartNew(Read, CancellationToken.None, TaskCreationOptions.LongRunning,
                TaskScheduler.Default)
            : null;
        if (reader is not null)
        {
            ready.Wait();
        }

        Outcome report;
        long start, stop, bytes;
        try
        {
            var before = GC.GetTotalAllocatedBytes(precise: true);
            start = Stopwatch.GetTimestamp();
            report = batch.Run(workers, publish, source.Token, fail);
            stop = Stopwatch.GetTimestamp();
            bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
            probe?.Returned(stop);
        }
        finally
        {
            done.Set();
            first.Set();
            reader?.GetAwaiter().GetResult();
            if (probe is not null)
            {
                StopProbe.Detach();
            }
        }

        report.Verify(batch.Schedule, reference, latest, fail, probe is not null);
        var attempts = report.Refits?.Attempts ?? report.Influence!.Rows.Select(r => r.Attempt).ToArray();
        var finished = attempts.Count(item => item.Status != RefitStatus.NotStarted);
        var canceled = attempts.Count(item => item.Status == RefitStatus.Canceled);
        if (observer is Observer.Events or Observer.Slow)
        {
            var count = 0;
            foreach (var item in events)
            {
                if (new UnitState(item.Unit, item.Seed, item.Status).Finished)
                {
                    count++;
                }

                Check(item.Scheduled == attempts.Count && item.Completed == count);
                Check(batch.Schedule.Any(s => s.Unit == item.Unit && s.Seed == item.Seed));
            }

            Check(count == finished);
        }

        foreach (var attempt in attempts.Where(a => a.Status == RefitStatus.Canceled))
        {
            Check(attempt.Failure is OperationCanceledException error && error.CancellationToken == source.Token);
        }

        probe?.Verify(attempts, stopAt!);
        if (probe is not null && workers == 1)
        {
            Check(finished == 2 && canceled == 1 && attempts[0].Status == RefitStatus.Succeeded);
            Check(attempts[1].Status == RefitStatus.Canceled && attempts[2].Status == RefitStatus.NotStarted);
        }

        var publications = latest?.Publications ?? events.Count;
        if (!fail && probe is null && observer != Observer.None)
        {
            Check(publications == 3 * batch.Schedule.Length);
        }

        return $"{Stopwatch.GetElapsedTime(start, stop).TotalMicroseconds:F1},{bytes},{publications}," +
            $"{reader?.Result ?? 0},{finished},{canceled},{probe?.Delay(stop) ?? ",,"}";

        void Slow(RefitProgress item)
        {
            events.Add(item);
            Thread.Sleep(2);
        }

        void WakeReader(RefitProgress item)
        {
            latest!.Publish(item);
            if (latest.Publications == 1)
            {
                first.Set();
            }
        }

        int Read()
        {
            ready.Set();
            first.Wait();
            var active = 0;
            while (!done.IsSet)
            {
                var snapshot = latest!.Read();
                for (var i = 0; i < snapshot.Length; i++)
                {
                    Check(snapshot[i].Unit == batch.Schedule[i].Unit && snapshot[i].Seed == batch.Schedule[i].Seed);
                }

                if (snapshot.Any(s => !s.Finished && s.Status != RefitStatus.NotStarted))
                {
                    active++;
                }

                done.Wait(2);
            }

            return active;
        }
    }

    // Force the first read before any training begins. Do not read again until all workers have returned.
    internal static void IdleReader(Batch batch, int workers, Outcome reference)
    {
        var latest = new Latest(batch.Schedule);
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var task = Task.Run(() =>
        {
            try
            {
                return batch.Run(workers, latest.Publish, CancellationToken.None, beforeBuild: () =>
                {
                    started.Set();
                    resume.Wait();
                });
            }
            finally
            {
                // The batch could throw before the first build.
                started.Set();
            }
        });

        bool running;
        try
        {
            started.Wait();
            running = latest.Read().Any(s => s.Status == RefitStatus.Running);
        }
        finally
        {
            resume.Set();
        }

        var result = task.GetAwaiter().GetResult();
        Check(running && latest.Publications == 12);
        result.Verify(batch.Schedule, reference, latest);
    }
}
