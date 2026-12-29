#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

double[] y = [-0.8, -0.4, 0.1, 0.5, -0.6, 0.2, 0.9, 0.3, -0.1, 0.3, 0.5, -0.3];
int[] participant = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
int[] folds = [10, 10, 10, 10, 20, 20, 20, 20, 30, 30, 30, 30];
var model = new Model();
model.Observe("y", Visits(model, participant), y);
var options = new NutsOptions(72100) { Chains = 4, Warmup = 500, Draws = 2000 };
var report = model.CrossValidate("y", folds, options, units: participant, rebuild: Rebuild);

foreach (var attempt in report.Attempts)
{
    if (attempt.Status != RefitStatus.Succeeded)
    {
        throw new InvalidOperationException($"Fold {attempt.Fold} ended with {attempt.Status}.", attempt.Failure);
    }
}

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(report.Pointwise,
    new("Participant", unit => unit.Unit),
    new("Fold", unit => unit.Fold),
    new("Joint log score", unit => unit.Elpd) { Format = "F6" });

ValidationModel Rebuild(ValidationSplit split)
{
    var training = new Model();
    var law = Visits(training, split.Training(participant));
    // Both new visits share one fresh intercept. Only the population mean comes from the fit.
    return split.PrepareJoint(training, law, (draw, unit) => unit.NormalLogDensity(draw["mu"], 1, 0.6));
}

static Normal Visits(Model model, int[] ids)
{
    var people = GroupIndex.Create(Series.Create(ids, name: "participant"), levels: [.. ids.Distinct()]);
    var mu = model.Parameter("mu", new Normal(0, 1));
    var z = model.ParameterBy("z", new Normal(0, 1), people);
    return new Normal(mu + 0.6 * z[people], 1);
}
