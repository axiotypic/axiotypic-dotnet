#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

// The first six rows are initial visits. Each participant returns two days later.
int[] participant = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
int[] folds = [10, 10, 20, 20, 30, 30, 10, 10, 20, 20, 30, 30];
double[] day = [1, 2, 3, 4, 5, 6, 3, 4, 5, 6, 7, 8];
double[] reading = [-1.4, -1.8, -0.6, -0.5, 0.7, 0.9, 0.4, -0.1, 0.6, 1.6, 1.5, 2.6];

var model = new Model();
model.Observe("reading", Visits(model, participant, day, day.Average()), reading);
var options = new NutsOptions(72110) { Chains = 4, Warmup = 500, Draws = 2000 };
var report = model.CrossValidate("reading", folds, options, units: participant, rebuild: Rebuild);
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
    var days = split.Training(day);
    var center = days.Average();
    var law = Visits(training, split.Training(participant), days, center);
    return split.PrepareJoint(training, law, (draw, unit) =>
    {
        // Index the original days with this participant's two rows. Both means use the training center.
        var level = draw["level"];
        var slope = draw["slope"];
        ReadOnlySpan<double> means = [
            level + slope * (day[unit.Rows[0]] - center),
            level + slope * (day[unit.Rows[1]] - center)
        ];
        return unit.NormalLogDensity(means, 1, 0.6);
    });
}

static Normal Visits(Model model, int[] ids, double[] days, double center)
{
    var people = GroupIndex.Create(Series.Create(ids, name: "participant"), levels: [.. ids.Distinct()]);
    var level = model.Parameter("level", new Normal(0, 1));
    var slope = model.Parameter("slope", new Normal(0, 1));
    var z = model.ParameterBy("z", new Normal(0, 1), people);
    var trend = level + slope * (Expr.Constant(days) - center);
    return new Normal(trend + 0.6 * z[people], 1);
}
