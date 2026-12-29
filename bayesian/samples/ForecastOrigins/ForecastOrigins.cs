#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var options = new NutsOptions(72200) { Chains = 4, Warmup = 500, Draws = 2000 };
var time = Enumerable.Range(0, 11).Select(i => (double)i).ToArray();
var keys = Enumerable.Range(1, 11).Select(i => $"week{i}").ToArray();

Run("original", 3.4, false);
Run("full", 3.4, true);
Run("changed", 4.0, false);

void Run(string label, double ninth, bool full)
{
    double[] y = [-0.3, 0.4, 1.2, 0.2, 0.7, 1.2, 1.2, 1.5, ninth, 1.8, 2.1];
    var model = new Model();
    var intercept = model.Parameter("intercept", new Normal(0, 1));
    model.Observe("y", Law(intercept, time, 0), y);
    model.IdentifyObservations(new ObservationTarget("y", keys, "reading", "previous weeks and calendar time", "two weeks"));
    var centers = new Dictionary<int, double>();
    var report = model.ValidateForecasts("y", horizon: 2, origins: 4, options, Rebuild,
        refitEveryOrigin: full, minimumEffectiveSampleSize: 4480);
    foreach (var attempt in report.Attempts)
    {
        if (attempt.Predictions is not { } means)
        {
            throw new InvalidOperationException($"Forecast at {attempt.Origin} ended with {attempt.Status}.", attempt.Failure);
        }

        var method = attempt.IsReplacement ? "refit" : attempt.UsedApproximation ? "weighted" : "fit";
        Console.WriteLine($"{label} | {attempt.Origin} | {attempt.TrainingCutoff} | {centers[attempt.TrainingCutoff]:F1} | " +
            $"{method} | {means[0]:F6} | {means[1]:F6} | {attempt.Elpd:F6}");
    }

    ValidationModel Rebuild(ValidationSplit split)
    {
        var history = split.Training(time);
        var center = history.Average();
        centers.Add(split.Fold, center);
        var training = new Model();
        var mean = training.Parameter("intercept", new Normal(0, 1));
        return split.Prepare(training, Law(mean, history, center), Law(mean, split.HeldOut(time), center));
    }
}

static Normal Law(Expr intercept, double[] rows, double center) =>
    new(intercept + 0.2 * (Expr.Constant(rows) - center), 1);
