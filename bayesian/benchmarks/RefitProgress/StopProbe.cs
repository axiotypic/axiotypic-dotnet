// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using static Axiotypic.Statistics.Bayesian.Benchmarks.Outcome;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

// Installed only in the separate stop trials. Each process measures one batch at a time.
internal sealed class StopProbe
{
    private readonly Lock _gate = new();
    private int _active;
    private int _peak;
    private long _last;
    private long _requested;
    private readonly HashSet<ulong> _returned = [];
    private ulong _interrupted;

    internal StopProbe(CancellationTokenSource source, string stopAt)
    {
        var visits = 0;
        AppContext.SetData("RefitWorker", (Func<IDisposable>)Enter);
        AppContext.SetData("RefitStop", (Action<string, ulong>)((stage, seed) =>
        {
            if (stage == "posterior")
            {
                lock (_gate)
                {
                    _returned.Add(seed);
                }
            }

            if (stage == stopAt && Interlocked.Increment(ref visits) == 2)
            {
                _interrupted = seed;
                _requested = Stopwatch.GetTimestamp();
                source.Cancel();
            }
        }));
    }

    internal void Returned(long stop)
    {
        lock (_gate)
        {
            Check(_active == 0 && _requested != 0 && _requested <= _last && _last <= stop);
        }
    }

    internal void Verify(IReadOnlyList<RefitAttempt> attempts, string stage)
    {
        var interrupted = attempts.Single(a => a.Options.Seed == _interrupted);
        Check(interrupted.Status == RefitStatus.Canceled);
        Check(_returned.Contains(_interrupted) == (stage == "score"));
        Check(stage == "fit" ? interrupted.Check is null : interrupted.Check?.Passed == true);
    }

    internal string Delay(long stop) =>
        $"{_peak},{Stopwatch.GetElapsedTime(_requested, _last).TotalMicroseconds:F1}," +
        $"{Stopwatch.GetElapsedTime(_requested, stop).TotalMicroseconds:F1}";

    internal static void Detach()
    {
        AppContext.SetData("RefitStop", null);
        AppContext.SetData("RefitWorker", null);
    }

    private Worker Enter()
    {
        lock (_gate)
        {
            _peak = Math.Max(_peak, ++_active);
        }

        return new Worker(this);
    }

    private sealed class Worker(StopProbe probe) : IDisposable
    {
        public void Dispose()
        {
            lock (probe._gate)
            {
                probe._active--;
                probe._last = Stopwatch.GetTimestamp();
            }
        }
    }
}
