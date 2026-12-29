#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
int[] trials = [10, 12, 10, 8, 10, 12, 10, 12, 9, 14, 14];
var keys = Enumerable.Range(1, trials.Length).Select(i => $"batch{i}").ToArray();
int[] cutoffs = [4, 5, 8];
var options = new NutsOptions(72220) { Chains = 4, Warmup = 500, Draws = 2000 };

Run("original", 8, false);
Run("full", 8, true);
Run("changed", 6, false);

void Run(string label, int seventh, bool full)
{
    int[] passes = [4, 5, 6, 5, 5, 8, seventh, 10, 6, 9, 1];
    var model = new Model();
    var p = model.Parameter("p", new Beta(2, 2));
    model.Observe("passes", new Binomial(p), Response.Binomial(passes, trials));
    model.IdentifyObservations(new ObservationTarget("passes", keys, "count", "past batches and planned sizes", "two batches"));

    // The schedule ends at batch 10 even though batch 11 has arrived.
    var report = model.ValidateForecastsAt("passes", 2, cutoffs, options,
        refitEveryOrigin: full, minimumEffectiveSampleSize: 6400);
    foreach (var attempt in report.Attempts)
    {
        if (attempt.Predictions is not { } means)
        {
            throw new InvalidOperationException($"Forecast at {attempt.Origin} ended with {attempt.Status}.", attempt.Failure);
        }

        var method = attempt.IsReplacement ? "refit" : attempt.UsedApproximation ? "weighted" : "fit";
        Console.WriteLine($"{label} | {attempt.Origin} | {attempt.Keys[0]} | {attempt.Keys[1]} | {method} | " +
            $"{means[0]:F6} | {means[1]:F6} | {attempt.Elpd:F6}");
    }
}
