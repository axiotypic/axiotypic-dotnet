#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

double[] hours = [-1.5, 0.5, 1, -1, 0, 1.5, -0.5, 0.5, -0.5];
double[] gain = [-0.4, 1.6, 0.9, -1.4, 0.5, 1.2, 0.1, -0.9, -1.3];
int[] room = [0, 0, 0, 1, 1, 1, 2, 2, 2];
int[] folds = [0, 1, 2, 3, 4, 5, 6, 7, 8];
var options = new NutsOptions(72300) { Chains = 4, Warmup = 500, Draws = 2000 };
using var page = new ConsoleContentWriter(Console.Out);

// Someone recorded the hours without looking at the gains. Each fit can keep them.
Write("Hours", Line(hours).CrossValidate("gain", folds, options, HeldOutInputHandling.KeepAsFitted, workers: 2));

// Every average includes the gain of the pupil that a fit leaves out. The score is too high.
var averages = Averages(gain, room);
var leaking = Line([.. room.Select(r => averages[r])]);
Write("Class average, kept", leaking.CrossValidate("gain", folds, options, HeldOutInputHandling.KeepAsFitted, workers: 2));

// The same model, with averages from the training pupils of each fit.
Write("Class average, calculated again", leaking.CrossValidate("gain", folds, options, rebuild: Rebuild, workers: 2));

ValidationModel Rebuild(ValidationSplit split)
{
    var averages = Averages(split.Training(gain), split.Training(room));
    var training = new Model();
    var law = Law(training);
    return split.Prepare(training, law([.. split.Training(room).Select(r => averages[r])]),
        law([.. split.HeldOut(room).Select(r => averages[r])]));
}

Model Line(double[] x)
{
    var model = new Model();
    model.Observe("gain", Law(model)(x), gain);
    return model;
}

void Write(string heading, CrossValidationReport report)
{
    page.WriteHeading(1, heading);
    page.Write(report);
    foreach (var attempt in report.Attempts)
    {
        if (attempt.Status != RefitStatus.Succeeded)
        {
            throw new InvalidOperationException($"Fold {attempt.Fold} ended with {attempt.Status}.", attempt.Failure);
        }
    }
}

static Func<double[], Normal> Law(Model model)
{
    var a = model.Parameter("a", new Normal(0, 2));
    var b = model.Parameter("b", new Normal(0, 2));
    return x => new Normal(a + (b * x), 1);
}

static Dictionary<int, double> Averages(double[] gain, int[] room) =>
    gain.Zip(room).GroupBy(row => row.Second).ToDictionary(rows => rows.Key, rows => rows.Average(row => row.First));
