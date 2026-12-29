#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include SummaryCases.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using static Axiotypic.Statistics.Bayesian.Benchmarks.SummaryCases;

// Use the temporary copy in the README. Only the stop trials need access to the internal observer.
if (args is not [var directory])
{
    Console.Error.WriteLine("Usage: Checks.cs results-directory");
    return 2;
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var times = new StreamWriter(Path.Combine(directory, "checks.csv"));
using var stops = new StreamWriter(Path.Combine(directory, "requests.csv"));
times.WriteLine("case,trial,call,total,bytes");
stops.WriteLine("case,trial,request,untilCatch,skippedInRow,untouchedRows");
var standard = new SummaryOptions();
var shortest = new SummaryOptions(interval: SummaryInterval.Shortest);
var many = PosteriorDraws(256, vector: true);
var deep = PosteriorDraws(32768, vector: false);
Set("many", many);
Variable("vector", many["x"]);
Set("deep", deep);
Variable("scalar", deep["x"]);
Measure("shortest", () => deep.Summary(options: shortest), token => deep.Summary(shortest, token),
    stop => deep.SummaryCore(shortest, stop));
Set("weighted", Weighted(4096));
var weighted = Weighted(131072);
Set("largeWeighted", weighted);
Selection("selected", many, "many");
Selection("selectedWeighted", weighted, "largeWeighted");
Element("element", deep["x"], "deep");
Element("elementWeighted", weighted["x"], "largeWeighted");
return 0;

void Set(string name, DrawSet draws) =>
    Measure(name, draws.Summary, draws.Summary, stop => draws.SummaryCore(standard, stop));

void Variable(string name, VariableDraws variable) =>
    Measure(name, variable.Summaries, variable.Summaries, stop => variable.SummariesCore(standard, stop));

void Selection(string name, DrawSet draws, string referenceCase) =>
    Measure(name, draws.Quantities.Summary, draws.Quantities.Summary,
        stop => draws.Quantities.SummaryCore(standard, stop), referenceCase);

void Element(string name, VariableDraws variable, string referenceCase) =>
    Measure(name, () => variable.Summary(), token => variable.Summary(0, 0.9, token),
        stop => variable.SummaryCore(0, 0.9, stop), referenceCase);

void Measure<T>(string name, Func<T> original, Func<CancellationToken, T> summarize,
    Func<SummaryCancellation, T> observe, string? referenceCase = null)
{
    var reference = File.ReadAllBytes(Path.Combine(directory, (referenceCase ?? name) + ".bin"));
    var phases = new List<SummaryPhase>();
    Verify(observe(new SummaryCancellation(default, phases.Add)));
    var sort = phases.Contains(SummaryPhase.SortRanks) ? SummaryPhase.SortRanks : SummaryPhase.SortInterval;
    var requests = new[] { SummaryPhase.Setup, SummaryPhase.Chains, sort };
    using var live = new CancellationTokenSource();
    for (var trial = -4; trial <= 9; trial++)
    {
        // Alternate the order. The complete calls use the public methods with no observer.
        for (var i = 0; i < 2; i++)
        {
            var token = (trial + i) % 2 == 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var table = token ? summarize(live.Token) : original();
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Verify(table);
            if (trial > 0)
            {
                times.WriteLine($"{name},{trial},{(token ? "live" : "existing")},{elapsed:F1},{bytes}");
            }
        }

        foreach (var request in requests)
        {
            using var source = new CancellationTokenSource();
            long requested = 0;
            var position = 0;
            var stop = new SummaryCancellation(source.Token, phase =>
            {
                if (source.IsCancellationRequested || phase != phases[position++])
                {
                    throw new InvalidOperationException($"Unexpected phase {phase} for {name}.");
                }

                if (phase == request)
                {
                    requested = Stopwatch.GetTimestamp();
                    source.Cancel();
                }
            });
            try
            {
                observe(stop);
                throw new InvalidOperationException($"Missed request during {request} for {name}.");
            }
            catch (OperationCanceledException error) when (source.IsCancellationRequested
                && error.CancellationToken == source.Token)
            {
                var delay = Stopwatch.GetElapsedTime(requested).TotalMicroseconds;
                if (trial > 0)
                {
                    var remaining = phases.Skip(position);
                    var untouched = remaining.Count(p => p == SummaryPhase.Quantity);
                    var skipped = remaining.TakeWhile(p => p != SummaryPhase.Quantity).Count();
                    stops.WriteLine($"{name},{trial},{request},{delay:F1},{skipped},{untouched}");
                }
            }
        }
    }

    Console.WriteLine($"{name} verified");

    void Verify(T result)
    {
        // Wrap a single row after timing to compare it with the original draw set's table.
        var table = result switch
        {
            SummaryTable rows => rows,
            ElementSummary row => new SummaryTable([row], standard),
            _ => throw new InvalidOperationException(),
        };

        if (!Snapshot(table).AsSpan().SequenceEqual(reference))
        {
            throw new InvalidOperationException($"Summary changed for {name}.");
        }
    }
}
