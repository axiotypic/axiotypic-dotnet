#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

var options = new NutsOptions(72200) { Chains = 4, Warmup = 500, Draws = 2000 };
var time = Enumerable.Range(0, 11).Select(i => (double)i).ToArray();
var keys = Enumerable.Range(1, 11).Select(i => $"week{i}").ToArray();

using var page = new ConsoleContentWriter(Console.Out);
Run("Original data", 3.4, false);
Run("Full fits at every origin", 3.4, true);
Run("Changed week 9", 4.0, false);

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
        if (attempt.Predictions is null)
        {
            throw new InvalidOperationException($"Forecast at {attempt.Origin} ended with {attempt.Status}.", attempt.Failure);
        }
    }

    page.WriteHeading(1, label);
    page.WriteTable(report.Attempts,
        new("Origin", row => row.Origin),
        new("Training rows", row => row.TrainingCutoff),
        new("Time center", row => centers[row.TrainingCutoff]) { Format = "F1" },
        new("Method", row => row.IsReplacement ? "refit" : row.UsedApproximation ? "weighted" : "fit"),
        new("Mean +1", row => row.Predictions![0]) { Format = "F6" },
        new("Mean +2", row => row.Predictions![1]) { Format = "F6" },
        new("Joint log score", row => row.Elpd) { Format = "F6" });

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
