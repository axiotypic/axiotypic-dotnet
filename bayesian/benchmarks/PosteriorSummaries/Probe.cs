// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

internal sealed class Probe
{
    internal const string Columns = "setup,first,median,max,quantity,chains,prepare,sort,lower,upper,scores,bulk," +
        "fold,folded,moments,interval,scan";

    private readonly List<(string Name, long Start)> _trace = [];
    private CancellationTokenSource? _source;
    private bool _fine;
    private bool _record;
    private string? _request;
    private int _position;
    private int _requestedAt;
    private long _requested;
    private long _observed;

    // Request just after the candidate check at phase entry, so this phase still runs.
    internal void Mark(string name)
    {
        if (_source is null)
        {
            throw new InvalidOperationException("Unexpected probe. Use the unmodified library for the original run.");
        }

        if ((_fine || name is "setup" or "quantity" or "return") && _source.IsCancellationRequested)
        {
            _observed = Stopwatch.GetTimestamp();
            if (_trace[_position].Name != name)
            {
                throw new InvalidOperationException("The stop run deviated from the complete trace.");
            }

            _source.Token.ThrowIfCancellationRequested();
        }

        if (_record)
        {
            _trace.Add((name, Stopwatch.GetTimestamp()));
        }

        if (_request == name)
        {
            _request = null;
            _requestedAt = _position;
            _requested = Stopwatch.GetTimestamp();
            _source.Cancel();
        }

        _position++;
    }

    internal double Time(Func<SummaryTable> summarize, bool fine, Action<SummaryTable> verify)
    {
        using var source = new CancellationTokenSource();
        _source = source;
        _fine = fine;
        _position = 0;
        var start = Stopwatch.GetTimestamp();
        var table = summarize();
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        _source = null;
        verify(table);
        return elapsed;
    }

    internal string Trace(Func<SummaryTable> summarize, Action<SummaryTable> verify)
    {
        _trace.Clear();
        _record = true;
        Time(summarize, true, verify);
        _record = false;
        if (_trace.Count == 0 || _trace[0].Name != "setup" || _trace[^1].Name != "return")
        {
            throw new InvalidOperationException("Missing probe. Apply probe.patch to the temporary copy.");
        }

        var longest = new Dictionary<string, double>(StringComparer.Ordinal);
        var rows = new List<double>();
        for (var i = 0; i < _trace.Count - 1; i++)
        {
            var (name, start) = _trace[i];
            var gap = Stopwatch.GetElapsedTime(start, _trace[i + 1].Start).TotalMicroseconds;
            longest[name] = Math.Max(longest.GetValueOrDefault(name), gap);
            if (name == "quantity")
            {
                var end = _trace.FindIndex(i + 1, item => item.Name is "quantity" or "return");
                rows.Add(Stopwatch.GetElapsedTime(start, _trace[end].Start).TotalMicroseconds);
            }
        }

        longest["first"] = rows[0];
        rows.Sort();
        longest["median"] = (rows[(rows.Count - 1) / 2] + rows[rows.Count / 2]) / 2;
        longest["max"] = rows[^1];
        return string.Join(',', Columns.Split(',').Select(key =>
            longest.TryGetValue(key, out var us) ? $"{us:F1}" : ""));
    }

    internal string Stop(Func<SummaryTable> summarize, string request, bool fine)
    {
        using var source = new CancellationTokenSource();
        _source = source;
        _fine = fine;
        _request = request;
        _position = 0;
        try
        {
            summarize();
            throw new InvalidOperationException($"Missed cancellation during {request}.");
        }
        catch (OperationCanceledException error) when (error.CancellationToken == source.Token
            && source.IsCancellationRequested)
        {
            var caught = Stopwatch.GetTimestamp();
            var check = Stopwatch.GetElapsedTime(_requested, _observed).TotalMicroseconds;
            var delay = Stopwatch.GetElapsedTime(_requested, caught).TotalMicroseconds;
            var ran = _position - _requestedAt;
            var skipped = _trace.Count - 1 - _position;
            var untouched = _trace.Skip(_position).Count(item => item.Name == "quantity");
            return $"{_trace[_position].Name},{check:F1},{delay:F1},{ran},{skipped},{untouched}";
        }
        finally
        {
            _source = null;
        }
    }
}
