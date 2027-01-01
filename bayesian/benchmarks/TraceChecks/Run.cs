#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Bayesian.Plot/Axiotypic.Statistics.Bayesian.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

// Only public calls, so that the same file runs on the library before and after a change.
const int Trials = 5;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.WriteLine(string.Join(';', "use", "quantities", "median_ms", "shortest_ms", "longest_ms", "bytes", "digest"));
var strict = new SamplingCheckOptions(maxRHat: 1, minEssPerChain: 100_000);
// Discard the first case. Its repeated calls and the pause let the JIT finish optimizing before any timing.
var warm = false;
foreach (var count in new[] { 4, 4, 16, 64 })
{
    var model = new Model();
    var x = model.Parameter("x", new Normal(0, 1), new Dimension("index", count));
    model.Observe("y", new Normal(x, 1), new double[count]);
    var fit = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 200, Draws = 1000, MaxDepth = 4 });

    Measure("Rows", (draws, _) => Sum(draws, draws.Quantities));
    Measure("Rows of responses", (draws, responses) => Sum(draws, responses));
    Measure("Check", (draws, _) => Check(draws, draws.Quantities, null));
    Measure("Check of responses", (draws, responses) => Check(draws, responses, null));
    Measure("Check of one response", (draws, responses) => Check(draws, [responses[0]], null));
    Measure("Check, all warn", (draws, _) => Check(draws, draws.Quantities, strict));
    Measure("Plot", (draws, _) => Plot(draws));
    Measure("Plot twice", (draws, _) => { Plot(draws); return Plot(draws); });
    Measure("CheckSampling", (draws, _) => draws.CheckSampling().ToString());
    if (!warm)
    {
        Thread.Sleep(1000);
        warm = true;
    }

    // Each trial gets a new set that shares the draws of the fit but none of the results of earlier trials.
    void Measure(string use, Func<Posterior, IReadOnlyList<ElementDraws>, object> work)
    {
        var times = new double[Trials];
        var bytes = new long[Trials];
        var results = new HashSet<string>();
        for (var trial = warm ? 0 : -40; trial < Trials; trial++)
        {
            var draws = fit.Keep("x");
            var responses = model.PredictExpectedResponse(draws).Quantities;
            _ = draws.Quantities;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var result = work(draws, responses);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            results.Add(Convert.ToHexString(SHA256.HashData(Bytes(result)))[..12]);
            if (trial >= 0)
            {
                (times[trial], bytes[trial]) = (elapsed, allocated);
            }
        }

        Array.Sort(times);
        Array.Sort(bytes);
        if (warm)
        {
            Console.WriteLine($"{use};{count};{times[Trials / 2]:F3};{times[0]:F3};{times[^1]:F3};{bytes[Trials / 2]};{results.Single()}");
        }
    }
}

// Describe a result outside the timed part. The description of a figure, with its check, is in the SVG.
static byte[] Bytes(object result)
{
    if (result is not Figure figure)
    {
        return Encoding.UTF8.GetBytes(FormattableString.Invariant($"{result}"));
    }

    using var svg = new MemoryStream();
    figure.WriteSvg(svg);
    return svg.ToArray();
}

static object Sum(Posterior draws, IReadOnlyList<ElementDraws> quantities)
{
    var sum = 0d;
    foreach (var quantity in quantities)
    {
        foreach (var row in draws.Trace(quantity).Rows)
        {
            sum += row.Value + row.LogDensity + (row.Diverged ? 1 : 0);
        }
    }

    return sum;
}

static object Check(Posterior draws, IReadOnlyList<ElementDraws> quantities, SamplingCheckOptions? options)
{
    var text = new StringBuilder();
    foreach (var quantity in quantities)
    {
        var check = draws.Trace(quantity, options).Check;
        text.Append(check.Passed).Append(check.Findings.Count).Append(check.Findings.Sum(finding => finding.Value)).Append(check.Unavailable.Count);
    }

    return text;
}

// Creates a figure for each quantity, without its layout, and returns the last.
static Figure Plot(Posterior draws)
{
    Figure? figure = null;
    foreach (var quantity in draws.Quantities)
    {
        figure = BayesPlots.Trace(draws.Trace(quantity));
    }

    return figure!;
}
