#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
double[] x = [-2, -1, 0, 1, 2, 3];
double[] noise = [1, 1, 1, 1, 1, 0.35];
string[] keys = ["a", "b", "c", "d", "e", "f"];
var options = new NutsOptions(7140) { Chains = 4, Warmup = 500, Draws = 2000 };

Run(2.25);
Run(2.5);

void Run(double last)
{
    var model = new Model();
    var intercept = model.Parameter("intercept", new Normal(0, 1));
    model.Observe("y", Law(intercept, x, noise, x.Average()), [-1, -0.5, 0, 0.5, 1, last]);
    model.IdentifyObservations(new ObservationTarget("y", keys, "measurement", "known x"));
    var fit = model.Sample(options);
    if (!fit.CheckSampling().Passed)
    {
        throw new InvalidOperationException("Check the original fit before interpreting its scores.");
    }

    var loo = model.LogLikelihood(fit, "y").Loo();
    var report = loo.RefitFlagged(options with { Seed = 7150 }, Rebuild, workers: 2);
    Console.WriteLine($"Response | {last:F2} | warnings {loo.WarningCount} | unresolved {report.Score.WarningCount}");
    foreach (var attempt in report.Attempts)
    {
        var original = attempt.Original;
        Console.WriteLine($"Refit | {keys[original.Unit]} | {attempt.Options.Seed} | {attempt.Status} | " +
            $"k {original.ParetoK:F3} | original {original.Elpd:F5} | replacement {attempt.Elpd:F5}");
        if (attempt.Failure is { } failure)
        {
            Console.WriteLine(failure.GetType().Name);
        }

        if (attempt.Check is { } check)
        {
            foreach (var finding in check.Findings)
            {
                Console.WriteLine(finding);
            }

            foreach (var missing in check.Unavailable)
            {
                Console.WriteLine(missing);
            }
        }
    }
}

// Build the training and prediction laws from the same training center and parameter.
RefitModel Rebuild(RefitSplit split)
{
    var train = split.Training(x);
    var center = train.Average();
    var model = new Model();
    var intercept = model.Parameter("intercept", new Normal(0, 1));
    return split.Prepare(model, Law(intercept, train, split.Training(noise), center),
        Law(intercept, split.HeldOut(x), split.HeldOut(noise), center));
}

static Normal Law(Expr intercept, double[] predictors, double[] noise, double center) =>
    new(intercept + 0.5 * (Expr.Constant(predictors) - center), Expr.Constant(noise));
