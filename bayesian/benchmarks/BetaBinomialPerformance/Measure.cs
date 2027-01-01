#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

const int Rows = 1_200;
const int Trials = 680;
const int Repetitions = 1_000;
var row = new Dimension("row", Rows);
var hits = Enumerable.Range(0, Rows).Select(i => i * 7 % (Trials + 1)).ToArray();
Console.WriteLine(string.Join(',', "Model", "Concentration", "Microseconds", "LogDensity", "GradientNorm"));

// The last two cases convert log odds straight to shapes. The others multiply the mean by the concentration.
foreach (var name in new[]
{
    "BetaBinomial", "BetaData", "BetaPrior", "LogGamma", "BetaDataFromMean", "BetaPriorFromMean",
})
{
    var model = new Model();
    if (name == "LogGamma")
    {
        model.AddLogDensity(Functions.Sum(Functions.LogGamma(model.FreeParameter("shape", row))));
    }
    else
    {
        var logit = model.Parameter("logit", new Normal(0, 1), row);
        var concentration = model.Parameter("concentration", new LogNormal(3, 1));
        var mean = Functions.Logistic(logit);
        var alpha = mean * concentration;
        var beta = (1 - mean) * concentration;
        if (name == "BetaBinomial")
        {
            model.Observe("y", new BetaBinomial(alpha, beta), Response.Binomial(hits, Trials));
        }
        else
        {
            var distribution = name.EndsWith("FromMean", StringComparison.Ordinal)
                ? Beta.FromMeanAndConcentration(mean, concentration) : new Beta(alpha, beta);
            if (name.StartsWith("BetaData", StringComparison.Ordinal))
            {
                model.Observe("y", distribution, hits.Select(k => (k + 0.5) / (Trials + 1)).ToArray());
            }
            else
            {
                model.Parameter("y", distribution, row);
            }
        }
    }

    var target = model.Compile();
    var position = new double[target.CoordinateCount];
    var gradient = new double[position.Length];
    foreach (var k in new[] { 1, 4, 10, 33, 100 })
    {
        if (name == "LogGamma")
        {
            Array.Fill(position, k / 2.0);
        }
        else
        {
            position[Rows] = Math.Log(k);
        }

        // Give tiered compilation time to finish even for the fastest model.
        var warmup = Stopwatch.StartNew();
        do
        {
            for (var i = 0; i < Repetitions; i++)
            {
                target.Evaluate(position, gradient);
            }
        }
        while (k == 1 && warmup.Elapsed.TotalSeconds < 3);

        var times = new double[7];
        for (var run = 0; run < times.Length; run++)
        {
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < Repetitions; i++)
            {
                target.Evaluate(position, gradient);
            }

            times[run] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Repetitions;
        }

        Array.Sort(times);
        var density = target.Evaluate(position, gradient);
        var norm = Math.Sqrt(gradient.Sum(x => x * x));
        Console.WriteLine(FormattableString.Invariant($"{name},{k},{times[times.Length / 2]:F2},{density:R},{norm:R}"));
    }
}
