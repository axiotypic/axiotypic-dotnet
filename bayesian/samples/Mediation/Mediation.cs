#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Scenario.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// What changes when we raise A by one unit? Compare letting M respond with setting M ourselves.
using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

// Synthetic observations. In the fit D depends on the measured M in the same row.
double[] input = [-1, -1, -1, -1, 0, 0, 0, 0, 1, 1, 1, 1];
double[] mediator = [-2, -2, 0, 0, -1, -1, 1, 1, 0, 0, 2, 2];
double[] outcome = [-4, -3, 0, 1, -2.5, -1.5, 1.5, 2.5, -1, 0, 3, 4];

var model = new Model();
var a = model.Parameter("a", new Normal(0, 2));
var b = model.Parameter("b", new Normal(0, 2));
var c = model.Parameter("c", new Normal(0, 2));
var d = model.Parameter("d", new Normal(0, 2));
var e = model.Parameter("e", new Normal(0, 2));
var x = Expr.Constant(input);
model.Observe("M", new Normal(a + (b * x), Scenario.SigmaM), mediator);
model.Observe("D", new Normal(c + (d * x) + (e * Expr.Constant(mediator)), Scenario.SigmaD), outcome);

var fit = model.Sample(new NutsOptions(1) { Chains = 4, Warmup = 500, Draws = 1000 });
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{fit.Divergences} divergences, highest R-hat {fit.Summary().Max(row => row.RankNormalizedRHat):F3}"));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{"mediator",-12} {"mean D at A=0",15} {"mean D at A=1",15} {"change",8}"));
Compare("responds", null);
Compare("set to 1", 1);

void Compare(string label, double? fixedM)
{
    // Pair scenarios by reusing both the fit and the simulation seed.
    var before = Scenario.MeanD(Scenario.Simulate(fit, 0, seed: 2, fixedM));
    var after = Scenario.MeanD(Scenario.Simulate(fit, 1, seed: 2, fixedM));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{label,-12} {before,15:F4} {after,15:F4} {after - before,8:F4}"));
}
