// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

internal sealed class RefinementTrace
{
    private static readonly string[] s_points = ["evaluate", "solve", "qr", "refine", "refined", "rows", "evaluated"];

    [ThreadStatic]
    private static Body? t_body;

    private readonly List<Body> _bodies = [];
    private CancellationTokenSource? _source;
    private string? _point;
    private Body? _requester;
    private long _requested;

    // The temporary library reads both delegates once. Standalone solves and observed fits have no active body.
    internal void Install()
    {
        AppContext.SetData("Refinement.Enter", (Func<IDisposable>)Enter);
        AppContext.SetData("Refinement.Mark", (Action<string>)Mark);
    }

    internal void Begin(CancellationTokenSource? source = null, string? point = null)
    {
        _bodies.Clear();
        _source = source;
        _point = point;
        _requester = null;
        _requested = 0;
    }

    private Body Enter()
    {
        var body = new Body();
        lock (_bodies)
        {
            _bodies.Add(body);
        }

        t_body = body;
        return body;
    }

    private void Mark(string point)
    {
        if (t_body is not { } body)
        {
            return;
        }

        var now = Stopwatch.GetTimestamp();
        body.Marks.Add((point, now));
        if (point == _point && Interlocked.CompareExchange(ref _requested, now, 0) == 0)
        {
            _requester = body;
            _source!.Cancel();
        }
    }

    internal void Complete(long end)
    {
        CheckExits(end);
        if (_bodies.Count != 8 || _bodies.Any(b => b.Marks.Count(m => m.Point == "rows") != 2 ||
            b.Marks.Count(m => m.Point == "refined") != 2 || b.Marks[^1].Point != "evaluated"))
        {
            throw new InvalidOperationException("Expected two complete solves in each of eight bodies.");
        }
    }

    internal string Stop(long end, bool check, int workers)
    {
        CheckExits(end);
        var active = _bodies.Count(b => b.Start <= _requested && b.Exit >= _requested);
        if (_requested == 0 || _requester is null || active < 1 || active > workers)
        {
            throw new InvalidOperationException("Missed the requested operation.");
        }

        // Verify the triggering body separately. A second worker may still be computing.
        string[] expected = _point switch
        {
            "before" => [],
            "qr" when check => [],
            "qr" => ["refine", "gradient", "refined", "rows"],
            "gradient" => ["refined", "rows"],
            _ => throw new InvalidOperationException(),
        };
        var later = _requester.Marks.SkipWhile(m => m.Point != _point).Skip(1).Select(m => m.Point);
        if (!later.SequenceEqual(expected))
        {
            throw new InvalidOperationException($"Unexpected work after {_point}: {string.Join(",", later)}");
        }

        var marks = _bodies.SelectMany(b => b.Marks).Where(m => m.Time > _requested).ToArray();
        var counts = s_points.Select(point => marks.Count(m => m.Point == point));
        var exit = _bodies.Max(b => b.Exit);
        return $"{active},{Wait(exit):F1},{Wait(end):F1},{_bodies.Count(b => b.Start > _requested)},{string.Join(",", counts)}";

        double Wait(long stamp) => Stopwatch.GetElapsedTime(_requested, stamp).TotalMicroseconds;
    }

    private void CheckExits(long end)
    {
        if (_bodies.Count == 0 || _bodies.Any(b => b.Exit == 0 || b.Exit > end))
        {
            throw new InvalidOperationException("A loop body did not finish before the caller regained control.");
        }
    }

    private sealed class Body : IDisposable
    {
        internal readonly long Start = Stopwatch.GetTimestamp();
        internal readonly List<(string Point, long Time)> Marks = new(16);
        internal long Exit;

        public void Dispose()
        {
            t_body = null;
            Exit = Stopwatch.GetTimestamp();
        }
    }
}
