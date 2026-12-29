#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// A new child joins a study. What do the first three tests tell us about their expected score at 60 months?
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

const int Questions = 40;
const int Children = 60;
var random = new Random(1);
var study = new List<Test>();
for (var child = 0; child < Children; child++)
{
#pragma warning disable CA5394 // A seeded System.Random stream makes the synthetic data. It is not used for security.
    var standing = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
    var first = random.Next(24, 49);
#pragma warning restore CA5394
    for (var visit = 0; visit < 3; visit++)
    {
        study.Add(Simulate(child, first + (12 * visit), standing));
    }
}

var options = new NutsOptions(Seed: 1) { Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.9 };
var fit = Study([.. study], Children).Sample(options);
// A later analysis needs the joint population draws, without the 60 individual standings.
var population = fit.Keep("start", "growth", "spread");
using var file = new MemoryStream();
population.Save(file);
file.Position = 0;
var loaded = ParameterDraws.Load<Posterior>(file);

int[] ages = [30, 42, 54];
Test[] visits = [.. ages.Select(age => Simulate(Children, age, 1.2))];
var estimates = new List<(string Tests, ElementSummary Score, double ParetoK)>();

var same = population.Summary().SequenceEqual(loaded.Summary());
for (var count = 0; count <= visits.Length; count++)
{
    // Each row uses all tests so far, starting from the same population. No test is counted twice.
    var observed = visits[..count];
    var original = Predict(population, observed);
    var updated = Predict(loaded, observed);
    same &= original.Summary().SequenceEqual(updated.Summary())
        && original.UpdateDiagnostics == updated.UpdateDiagnostics;
    var check = updated.UpdateDiagnostics.WeightCheck;
    estimates.Add(($"{count}", updated["at60"].Summary(), count == 0 ? double.NaN : check.ParetoK));
}

var refit = Study([.. study, .. visits], Children + 1).Sample(options with { Seed = 2 });
estimates.Add(("refit", refit["at60"].Summary(Children), double.NaN));

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"New scores: {visits[0].Score} {visits[1].Score} {visits[2].Score}. True mean at 60 months: {Questions * Share(60, 1.2):F1}");
// Large Pareto k warns that too few proposals carry the weight. Compare with a joint fit using all the data.
page.WriteTable(estimates,
    new("Tests", row => row.Tests),
    new("Mean", row => row.Score.Mean) { Format = "F4" },
    new("SD", row => row.Score.StandardDeviation) { Format = "F4" },
    new("5%", row => row.Score.Lower) { Format = "F4" },
    new("95%", row => row.Score.Upper) { Format = "F4" },
    new("ESS", row => row.Score.EffectiveSampleSize) { Format = "F0" },
    new("Pareto k", row => row.ParetoK) { Format = "F2" });
page.WriteLine($"Divergences in study and refit: {fit.Divergences} {refit.Divergences}");
page.WriteLine($"Same answers from the saved file: {same}");

static Model Study(Test[] tests, int children)
{
    var model = new Model();
    var start = model.Parameter("start", new Normal(-1, 1.5));
    var growth = model.Parameter("growth", new HalfNormal(0.1));
    var spread = model.Parameter("spread", new HalfNormal(1));

    // All visits to the same child share one standing. Growth per month is common to all children.
    var standing = model.Parameter("standing", new Normal(0, 1), new Dimension("child", children));
    var byVisit = Functions.Gather(standing, [.. tests.Select(test => test.Child)]);
    model.Observe("score", new Binomial(Probability(start, growth, spread * byVisit, tests)), Counts(tests));
    model.Deterministic("at60", Questions * Functions.Logistic(start + (growth * 36) + (spread * standing)));
    return model;
}

static UpdatedPosterior Predict(Posterior population, Test[] tests)
{
    var next = population.BeginUpdate();
    var start = next.Fitted("start");
    var growth = next.Fitted("growth");
    var standing = next.Parameter("newStanding", new Normal(0, 1));
    var level = next.Fitted("spread") * standing;
    if (tests.Length > 0)
    {
        next.Observe("score", new Binomial(Probability(start, growth, level, tests)), Counts(tests));
    }

    // Draw ten possible standings per population draw. The observed scores give more weight to plausible ones.
    next.Deterministic("at60", Questions * Functions.Logistic(start + (growth * 36) + level));
    return next.Update(drawsEach: 10, seed: 1);
}

static Expr Probability(Expr start, Expr growth, Expr level, Test[] tests)
{
    double[] elapsed = [.. tests.Select(test => (double)test.Age - 24)];
    return Functions.Logistic(start + (growth * Expr.Constant(elapsed)) + level);
}

static BinomialResponse Counts(Test[] tests) => Response.Binomial([.. tests.Select(test => test.Score)], Questions);

static double Share(int age, double standing) => 1 / (1 + Math.Exp(2 - (0.06 * (age - 24)) - (0.8 * standing)));

Test Simulate(int child, int age, double standing)
{
    var share = Share(age, standing);
#pragma warning disable CA5394 // A seeded System.Random stream makes the synthetic data. It is not used for security.
    var score = Enumerable.Range(0, Questions).Count(_ => random.NextDouble() < share);
#pragma warning restore CA5394
    return new Test(child, age, score);
}

internal readonly record struct Test(int Child, int Age, int Score);
