// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Axiotypic.MachineLearning.Trees;

namespace Axiotypic.MachineLearning.Benchmarks;

// One call at a time. A second prediction may share the model but never the token or counters.
internal sealed partial class Probe(bool prediction, string stop = "", int occurrence = 1) : IDisposable
{
    private static volatile Probe? s_current;
    private readonly CancellationTokenSource _source = new();
    private readonly Dictionary<string, int> _after = new(16);
    private readonly Lock _gate = new();
    private int _runner, _active, _atStop;
    private long _queued, _dequeued, _start, _request, _exit, _end, _caught, _bytes, _poll, _last, _gap;
    private ulong _startCpu, _requestCpu, _endCpu, _lastCpu, _gapCpu;
    private string _phase = "", _longest = "", _during = "";
    private BoostingSnapshot? _snapshot, _first;

    public CancellationToken Token => _source.Token;
    public int Pairs { get; private set; }
    public int Misses { get; private set; }
    public int AfterRequest(string point) => _after.GetValueOrDefault(point);
    public BoostingProgress? Progress { get; init; }
    public Action? BeforeStop { get; init; }
    public Action? PeerAtPair { get; init; }

    public const string Header = "case,rows,seed,workers,stop,outcome,dispatch,elapsed,cpu,bytes,gap,phase,gapCpu,pairs,misses," +
        "poll,first,when,active,lastBody,runner,runnerCpu,caller,tail,before,after,work";

    private static partial class NativeMethods
    {
        // CLOCK_THREAD_CPUTIME_ID on Darwin. Keep elapsed measurements available on other hosts.
        [LibraryImport("libSystem.dylib", EntryPoint = "clock_gettime_nsec_np")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static safe partial ulong Nanoseconds(int clock);
    }

    private static ulong Cpu() => OperatingSystem.IsMacOS() ? NativeMethods.Nanoseconds(16) : 0;

    public static void Mark(string point) => s_current?.Observe(point);

    private void Observe(string point)
    {
        if (Environment.CurrentManagedThreadId == _runner)
        {
            if (point == "check")
            {
                var now = Stopwatch.GetTimestamp();
                var cpu = prediction ? Cpu() : 0;
                if (_last != 0 && now - _last > _gap)
                {
                    _gap = now - _last;
                    _longest = _phase;
                    _gapCpu = cpu - _lastCpu;
                }

                _last = now;
                _lastCpu = cpu;
                return;
            }

            if (!point.EndsWith("Done", StringComparison.Ordinal) && point is not ("enter" or "exit"))
            {
                Volatile.Write(ref _phase, point);
            }
        }
        else if (prediction)
        {
            if (point == "pair")
            {
                PeerAtPair?.Invoke();
            }

            return;
        }

        if (point == "enter")
        {
            Interlocked.Increment(ref _active);
            return;
        }

        if (point == "exit")
        {
            lock (_gate)
            {
                Interlocked.Decrement(ref _active);
                _exit = Stopwatch.GetTimestamp();
            }

            return;
        }

        if (point == "pair")
        {
            Pairs++;
        }
        else if (point == "miss")
        {
            Misses++;
        }

        if (point == stop && Interlocked.Decrement(ref occurrence) == 0)
        {
            BeforeStop?.Invoke();
            Request();
        }
        else if (point != "check" && Volatile.Read(ref _request) != 0)
        {
            lock (_gate)
            {
                _after[point] = _after.GetValueOrDefault(point) + 1;
            }
        }
    }

    public void Request()
    {
        _snapshot = Progress?.Read();
        _during = Volatile.Read(ref _phase);
        _atStop = Volatile.Read(ref _active);
        _requestCpu = Environment.CurrentManagedThreadId == _runner ? Cpu() : 0;
        Volatile.Write(ref _request, Stopwatch.GetTimestamp());
        _source.Cancel();
    }

    public T? Run<T>(Func<T> work, bool trial = false, bool poll = false) where T : class
    {
        AppContext.SetData("Learning.Trial", trial);
        s_current = this;
        try
        {
            _queued = Stopwatch.GetTimestamp();
            var task = Task.Run(() =>
            {
                _dequeued = Stopwatch.GetTimestamp();
                _runner = Environment.CurrentManagedThreadId;
                var before = Allocated();
                _startCpu = Cpu();
                _start = Stopwatch.GetTimestamp();
                try
                {
                    return work();
                }
                finally
                {
                    _end = Stopwatch.GetTimestamp();
                    _endCpu = Cpu();
                    _bytes = stop.Length == 0 ? Allocated() - before : 0;
                }
            });

            if (poll || stop == "reader")
            {
                while (!task.IsCompleted)
                {
                    var snapshot = Progress!.Read();
                    if (stop == "reader")
                    {
                        if (snapshot.Phase is BoostingPhase.InitialPrediction or BoostingPhase.TreeCompleted)
                        {
                            _first = snapshot;
                            _poll = Stopwatch.GetTimestamp();
                            Thread.Sleep(1);
                            Request();
                            break;
                        }

                        Thread.Yield();
                    }
                    else
                    {
                        Thread.Sleep(5);
                    }
                }
            }

            var result = task.GetAwaiter().GetResult();
            if (stop is not ("" or "reader"))
            {
                throw new InvalidOperationException($"Missed request at {stop}");
            }

            return result;
        }
        catch (OperationCanceledException e) when (_source.IsCancellationRequested && e.CancellationToken == _source.Token)
        {
            _caught = Stopwatch.GetTimestamp();
            return null;
        }
        finally
        {
            s_current = null;
        }

        long Allocated() => prediction ? GC.GetAllocatedBytesForCurrentThread() : GC.GetTotalAllocatedBytes(true);
    }

    public void Write(TextWriter output, string name, int rows, int seed, int workers)
    {
        if (_active != 0 || _exit > _end)
        {
            throw new InvalidOperationException("Loop body still running");
        }

        static string Ms(long ticks) => (1000.0 * ticks / Stopwatch.Frequency).ToString("F6", CultureInfo.InvariantCulture);
        static string CpuMs(ulong ns) => ns == 0 ? "" : (ns / 1e6).ToString("F6", CultureInfo.InvariantCulture);
        string Since(long time) => _request == 0 || time < _request ? "" : Ms(time - _request);
        var counts = string.Join('|', _after.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"));
        var outcome = _caught != 0 ? "canceled" : stop.Length == 0 ? "complete"
            : _request == 0 || _request >= _end ? "missed" : "returned";
        output.WriteLine(string.Join(',', name, rows, seed, workers, stop, outcome, Ms(_dequeued - _queued), Ms(_end - _start),
            CpuMs(_endCpu - _startCpu), _bytes, _gap == 0 ? "" : Ms(_gap), _longest, CpuMs(_gapCpu), Pairs, Misses,
            _poll == 0 ? "" : Ms(_request - _poll), _first?.CompletedTrees, _during, _atStop, Since(_exit), Since(_end),
            _requestCpu == 0 ? "" : CpuMs(_endCpu - _requestCpu), Since(_caught), _caught == 0 ? "" : Ms(_caught - _end),
            _snapshot?.CompletedTrees, Progress?.Read().CompletedTrees, counts));
    }

    public void Dispose() => _source.Dispose();
}
