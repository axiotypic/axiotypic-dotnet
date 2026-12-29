#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include CatchModel.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How many fish will an angler land on ten trips, if we have seen that angler before and if we have not?
//
// Anglers of the same age differ. The model gives each one a rate of their own and learns how far the rates vary.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

// The tests put the data beside the published program. In a checkout the data is beside this file.
var path = Path.Combine(AppContext.BaseDirectory, "Catches.csv");
if (!File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "Catches.csv");
}

var anglers = CatchModel.Read(path);
using var page = new ConsoleContentWriter(Console.Out);

// An angler who made no trips says nothing about fish per trip, so the model refuses the row.
try
{
    CatchModel.Rates([anglers[0], anglers[1] with { Trips = 0 }]);
}
catch (ArgumentException refusal)
{
    page.WriteLine($"Refused: {refusal.Message}");
}

// Fit the same model in two forms. A higher target acceptance makes the sampler take smaller steps.
var options = new NutsOptions(1074) { Chains = 4, Warmup = 1000, Draws = 2000, TargetAcceptance = 0.95 };
var spec = CatchModel.Rates(anglers);
var fit = CatchModel.LogNormalRates(spec, centered: false).Sample(options);
var other = CatchModel.LogNormalRates(spec, centered: true).Sample(options);
page.WriteHeading(1, "One model in two forms");
page.WriteLine($"Every check passed: {fit.CheckSampling().Passed} noncentered, {other.CheckSampling().Passed} centered");
(string Name, string Unit, string Variable, int Element)[] parameters = [
    ("Intercept", "log fish per trip", "betaInYears", 0),
    ("Age", "per year", "betaInYears", 1),
    ("Age squared", "per year squared", "betaInYears", 2),
    ("SD of the effects", "log fish per trip", "sd", 0)];
var rows = parameters.Select(row => (row.Name, row.Unit, First: fit[row.Variable].Summary(row.Element),
    Second: other[row.Variable].Summary(row.Element)));
page.WriteTable(rows,
    new("Quantity", row => row.Name),
    new("Unit", row => row.Unit),
    new("Noncentered mean", row => row.First.Mean) { Format = "F5" },
    new("Noncentered SD", row => row.First.StandardDeviation) { Format = "F5" },
    new("Centered mean", row => row.Second.Mean) { Format = "F5" },
    new("Centered SD", row => row.Second.StandardDeviation) { Format = "F5" });

// Compare one angler from the data with a new angler of the same age. Both plan ten trips.
const int Trips = 10;
var seen = Array.FindIndex(anglers, angler => angler.Name == "19");
var age = CatchModel.Columns(anglers[seen].Age - CatchModel.MeanAge(anglers));

var next = fit.BeginUpdate();
next.RetainAll();
var sd = next.Fitted("sd");
var typical = Functions.Sum(age * next.Fitted("beta"));
var known = typical + next.Fitted("effect")[seen];

// Draw one new effect from the population in each draw. All ten trips share it.
var unseen = typical + next.Parameter("newEffect", new Normal(0, sd));
next.Deterministic("known", Functions.Exp(known));
next.Deterministic("typical", Functions.Exp(typical));
next.Deterministic("unseen", Functions.Exp(unseen));

// Averaging exp(effect) over the population gives exp(sd squared / 2).
next.Deterministic("average", Functions.Exp(typical + (0.5 * sd * sd)));

// Score each angler as if new. Average the probability of the count over the effect, not the fitted effect itself.
int[] fish = [.. anglers.Select(angler => angler.Fish)];
var logMeans = spec.LinearPredictor(next.FittedCoefficients("beta"));
next.Deterministic("score", CatchModel.LogProbabilities(logMeans, sd, fish));

next.Outcome("knownFish", new Poisson(Functions.Exp(known + Math.Log(Trips))), 1);
next.Outcome("unseenFish", new Poisson(Functions.Exp(unseen + Math.Log(Trips))), 1);
var rates = next.Update(seed: 1075);
var catches = next.Simulate(rates, seed: 1076);

page.WriteHeading(1, $"Fish per trip at age {anglers[seen].Age}");
(string Who, VariableDraws Draws)[] anglersAtAge = [
    ("Angler 19", rates["known"]),
    ("One new angler", rates["unseen"]),
    ("Angler with effect zero", rates["typical"]),
    ("Average over new anglers", rates["average"])];
page.WriteTable(anglersAtAge,
    new("Rate", row => row.Who),
    new("Median", row => row.Draws.Quantile(0.5)) { Format = "F3" },
    new("5%", row => row.Draws.Quantile(0.05)) { Format = "F3" },
    new("95%", row => row.Draws.Quantile(0.95)) { Format = "F3" });

// Three laws for the differences between anglers: normal effects on the log rate, a gamma multiplier, and none.
var gammaModel = CatchModel.GammaRates(spec);
var gamma = gammaModel.Sample(options);
var equalModel = CatchModel.EqualRates(spec);
var equal = equalModel.Sample(options);
page.WriteHeading(1, "Three count mixtures");
page.WriteLine($"Every check passed: {gamma.CheckSampling().Passed} gamma, {equal.CheckSampling().Passed} equal rates");
page.Write(ModelRanking.Create(new Dictionary<string, PredictiveScore>
{
    ["log-normal"] = Integrated(fit, rates["score"]).Loo(),
    ["gamma"] = gammaModel.LogLikelihood(gamma, "fish").Loo(),
    ["equal rates"] = equalModel.LogLikelihood(equal, "fish").Loo(),
}));

page.WriteHeading(1, $"Fish in {Trips} trips at age {anglers[seen].Age}");
(string Who, VariableDraws Draws)[] counts = [
    ("Angler 19", catches["knownFish"]),
    ("New angler, log-normal", catches["unseenFish"]),
    ("New angler, gamma", Simulate(gamma, (batch, mean) => new NegativeBinomial(mean, batch.Fitted("precision")))),
    ("New angler, equal rates", Simulate(equal, (_, mean) => new Poisson(mean)))];
page.WriteTable(counts,
    new("Prediction", row => row.Who),
    new("P(none)", row => row.Draws.Probability(count => count == 0)) { Format = "F3" },
    new("Median", row => row.Draws.Quantile(0.5)) { Format = "F0" },
    new("95%", row => row.Draws.Quantile(0.95)) { Format = "F0" },
    new("P(20 or more)", row => row.Draws.Probability(count => count >= 20)) { Format = "F3" });

PointwiseLogLikelihood Integrated(Posterior source, VariableDraws scores)
{
    nint[] shape = [source.Chains, source.Draws, anglers.Length];
    var values = new double[source.Chains * source.Draws * anglers.Length];
    scores.CopyDrawsTo(new TensorSpan<double>(values, shape));
    return PointwiseLogLikelihood.FromValues(source, "fish", LikelihoodKind.Probability,
        new ReadOnlyTensorSpan<double>(values, shape),
        [.. fish.Select(count => (double)count)]);
}

VariableDraws Simulate(Posterior source, Func<UpdateModel, Expr, CountDistribution> law)
{
    var batch = source.BeginUpdate();
    var logMean = Functions.Sum(age * batch.Fitted("beta")) + Math.Log(Trips);
    batch.Outcome("fish", law(batch, Functions.Exp(logMean)), 1);
    return batch.Simulate(source, seed: 1076)["fish"];
}
