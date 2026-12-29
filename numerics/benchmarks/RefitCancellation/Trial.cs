// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.DataFrames;

internal sealed class Trial
{
    [ThreadStatic]
    private static Body? t_current;

    private readonly List<Body> _bodies = [];
    private long _requested;

    internal string Measure(Batch batch, int workers, string location, int round, byte[] expected)
    {
        var interrupted = location != "trace";
        using var source = new CancellationTokenSource();
        RefitProbe.Body = Enter;
        RefitProbe.Mark = Mark;
        object? result = null;
        var bytes = GC.GetTotalAllocatedBytes(precise: true);
        var start = Stopwatch.GetTimestamp();
        long end;
        try
        {
            result = batch.Run(workers, source.Token);
            end = Stopwatch.GetTimestamp();
        }
        catch (OperationCanceledException error)
        {
            end = Stopwatch.GetTimestamp();
            if (!source.IsCancellationRequested || error.CancellationToken != source.Token)
            {
                throw;
            }
        }
        finally
        {
            RefitProbe.Body = null;
            RefitProbe.Mark = null;
        }

        bytes = GC.GetTotalAllocatedBytes(precise: true) - bytes;
        if (_bodies.Count == 0 || _bodies.Any(b => b.Exit == 0 || b.Exit > end)
            || interrupted != (result is null && _requested != 0)
            || (!interrupted && (result is null || !expected.AsSpan().SequenceEqual(Batch.Snapshot(result)))))
        {
            throw new InvalidOperationException($"Unexpected outcome in {batch.Name}, {workers} workers at {location}.");
        }

        var active = _bodies.Count(b => b.Start <= _requested && b.Exit >= _requested);
        var records = _bodies.Sum(b => b.Records);
        if (interrupted && (active == 0 || active > workers || (batch.Name == "delete" && records < 16)))
        {
            throw new InvalidOperationException("The request missed the selected loop.");
        }

        var exit = _bodies.Max(b => b.Exit);
        var selected = _bodies.FindAll(b => b.Phase == batch.Name);
        var gap = interrupted ? 0 : selected.Max(b => b.Gap);
        var longest = selected.MaxBy(b => b.Duration)!;
        return $"{batch.Name},{workers},{location},{round},{active},{Wait(exit)},{Wait(end)},"
            + $"{_bodies.Count(b => interrupted && b.Start > _requested)},{_bodies.Sum(b => b.LateFits)},"
            + $"{_bodies.Sum(b => b.LateOperations)},{_bodies.Sum(b => b.LateEnds)},"
            + $"{_bodies.Sum(b => b.LateRecords)},{records},{bytes},{Stopwatch.GetElapsedTime(start, end).TotalMilliseconds},"
            + $"{Stopwatch.GetElapsedTime(0, gap).TotalMicroseconds},{longest.Operation},"
            + $"{Stopwatch.GetElapsedTime(0, longest.Duration).TotalMicroseconds}";

        double Wait(long stamp) => interrupted ? Stopwatch.GetElapsedTime(_requested, stamp).TotalMicroseconds : 0;

        Body Enter(string phase)
        {
            var body = new Body(phase);
            lock (_bodies)
            {
                _bodies.Add(body);
            }

            t_current = body;
            return body;
        }

        void Mark(string point)
        {
            // Observed fits and the unpermuted score run outside the loop.
            if (t_current is not { } body)
            {
                if (point == "published")
                {
                    throw new InvalidOperationException("Published a record outside a worker.");
                }

                return;
            }

            if (point == "check")
            {
                if (!interrupted)
                {
                    body.Check(Stopwatch.GetTimestamp());
                }

                return;
            }

            if (point == "published")
            {
                body.Records++;
            }

            var now = Stopwatch.GetTimestamp();
            if (!interrupted)
            {
                body.Time(point, now);
                return;
            }

            if (body.Phase == batch.Name && point == location && Interlocked.CompareExchange(ref _requested, now, 0) == 0)
            {
                source.Cancel();
                return;
            }

            var request = Volatile.Read(ref _requested);
            if (request != 0 && now > request)
            {
                switch (point)
                {
                    case "fit" or "full":
                        body.LateFits++;
                        break;
                    case "trial" or "startFactor" or "solve" or "evaluation":
                        body.LateOperations++;
                        break;
                    case "factored" or "solved" or "evaluated":
                        body.LateEnds++;
                        break;
                    case "published":
                        body.LateRecords++;
                        break;
                }
            }
        }
    }

    // A synchronous loop body owns every write to its counters and its final timestamp.
    private sealed class Body(string phase) : IDisposable
    {
        internal readonly string Phase = phase;
        internal readonly long Start = Stopwatch.GetTimestamp();
        internal long Exit;
        internal int Records;
        internal int LateFits;
        internal int LateOperations;
        internal int LateEnds;
        internal int LateRecords;
        internal long Gap;
        internal long Duration;
        internal string Operation = "";
        private long _last;
        private long _begin;

        internal void Time(string point, long now)
        {
            if (point is "startFactor" or "solve" || (point == "evaluation" && Phase == "score"))
            {
                _begin = now;
            }
            else if (point is "factored" or "solved" || (point == "evaluated" && Phase == "score"))
            {
                if (now - _begin > Duration)
                {
                    Duration = now - _begin;
                    Operation = point;
                }
            }
        }

        internal void Check(long now)
        {
            Gap = Math.Max(Gap, now - (_last == 0 ? Start : _last));
            _last = now;
        }

        public void Dispose()
        {
            t_current = null;
            Exit = Stopwatch.GetTimestamp();
            Check(Exit);
        }
    }
}
