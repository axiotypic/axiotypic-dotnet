#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning/Axiotypic.MachineLearning.csproj
#:property IsPackable=false
#:property PublishAot=false

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.MachineLearning;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var options = new FitOptions { Seed = 17, MaxDegreeOfParallelism = 1 };
var outcomes = Enumerable.Range(0, 262144).Select(i => (double)i).ToArray();
var pairs = OutcomeExchange.BetweenRows.Within(Enumerable.Range(0, outcomes.Length).Select(i => i / 2).ToArray());
using var live = new CancellationTokenSource();
var canceled = new CancellationToken(canceled: true);

Measure("one", OutcomeExchange.BetweenRows);
Measure("pairs", pairs);

// Compare the output from both builds, including exact order numbers and the positions of failed searches.
int[] groups = [7, 4, 7, 9, 8, 6, 4, 5];
int[] blocks = [3, 1, 3, 2, 1, 3, 1, 1];
var exchange = OutcomeExchange.BetweenGroups(groups).Within(blocks);
foreach (var budget in new[] { 11, 12 })
{
    var test = Validation.TestPermutedOutcomes(ValidationScore.RSquared, [1, 2, 1, 3, 4, 5, 2, 6], exchange,
        (y, _, _) => y[1] switch
        {
            4 => throw new ArithmeticException(),
            6 => double.NaN,
            _ => 10 * y[0] + y[4],
        }, budget, options, live.Token);
    Console.WriteLine($"exact={test.IsExact} observed={test.ObservedScore} bounds={test.LowerBound:R},{test.UpperBound:R}");
    for (var i = 0; i < test.Permutations; i++)
    {
        Console.WriteLine($"{i} {string.Join(' ', test.SourceRows(i))} {test.PermutedScores[i]}");
    }

    foreach (var failure in test.Failures)
    {
        Console.WriteLine($"failed {failure.Index} {failure.Error?.GetType().Name ?? "NaN"}");
    }
}

void Measure(string name, OutcomeExchange rule)
{
    (string Name, CancellationToken Token)[] modes = [("canceled", canceled), ("default", default), ("live", live.Token)];
    var times = modes.Select(_ => new double[9]).ToArray();
    var bytes = modes.Select(_ => new long[9]).ToArray();
    var calls = 0;
    OutcomeProcedure score = Score;
    double Score(double[] y, FitOptions run, CancellationToken token)
    {
        calls++;
        return y[0];
    }

    for (var round = 0; round < 12; round++)
    {
        for (var j = 0; j < modes.Length; j++)
        {
            var mode = (j + round) % modes.Length;
            var token = modes[mode].Token;
            calls = 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            OutcomePermutationTest? result = null;
            try
            {
                result = Validation.TestPermutedOutcomes(ValidationScore.RSquared, outcomes, rule, score, 8, options, token);
            }
            catch (OperationCanceledException error) when (token.IsCancellationRequested && error.CancellationToken == token)
            {
            }

            var elapsed = Stopwatch.GetElapsedTime(start);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (token.IsCancellationRequested ? result is not null || calls != 0
                : result is not { Permutations: 8, Failures.Count: 0 } || calls != 9)
            {
                throw new InvalidOperationException("Unexpected result or number of searches.");
            }

            if (round >= 3)
            {
                times[mode][round - 3] = elapsed.TotalMilliseconds;
                bytes[mode][round - 3] = allocated;
            }
        }
    }

    for (var i = 0; i < modes.Length; i++)
    {
        var time = times[i].Order().ElementAt(4);
        var allocated = bytes[i].Order().ElementAt(4);
        Console.WriteLine($"{name},{modes[i].Name},{time:F4},{allocated}");
    }
}
