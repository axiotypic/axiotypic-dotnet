#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// What does a test score tell us about growth? Compare the average at each age with a score for one more child.
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

const int Questions = 60;
var random = new Random(1);
#pragma warning disable CA5394 // A seeded System.Random stream makes the synthetic data. It is not used for security.
double[] ages = [.. Enumerable.Range(0, 300).Select(_ => (double)random.Next(24, 97))];
int[] scores = [.. ages.Select(age => SimulateScore(TrueShare(age), 12))];
#pragma warning restore CA5394
double[] grid = [24, 36, 48, 60, 72, 84, 96];

// The priors describe the ends of a straight line on the log odds scale. The curve can depart from it even there.
var model = new Model();
var early = model.Parameter("early", new Beta(2, 10));
var late = model.Parameter("late", new Beta(5, 2));
var start = Logit(early);
var slope = (Logit(late) - start) / 72;
Expr Line(double[] months) => start + (slope * (Expr.Constant(months) - 24));

// The scale ranges from 8 to 40 months. The longest scale sets the half-width (3.2 times 40). The shortest sets the
// count (1.75 times 128 / 8). The basis takes a variance.
var position = model.Parameter("position", new Beta(3, 3));
var length = 8 + (32 * position);
var amplitude = model.Parameter("amplitude", new HalfNormal(0.5));
var basis = new HilbertSpaceBasis(center: 60, halfWidth: 128, count: 28);
var departure = model.ApproximateGaussianProcess("departure", ages, basis, length, amplitude * amplitude);

// Children of the same age share a curve value. Each still contributes a separate beta-binomial observation.
var concentration = model.Parameter("concentration", new LogNormal(Math.Log(10), 1));
var logOdds = Line(ages) + departure.Values;
model.Observe("score", Scores(logOdds, concentration), Response.Binomial(scores, Questions));
model.Deterministic("curve", Line(grid) + departure.At(grid));

var fit = model.Sample(new NutsOptions(Seed: 1) { Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.9 });
var summaries = fit.Summary();
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Divergences: {fit.Divergences}");
page.WriteLine($"Highest R-hat: {summaries.Max(row => row.RankNormalizedRHat):F3}");
page.WriteLine($"Lowest bulk ESS: {summaries.Min(row => row.BulkEffectiveSampleSize):F0}");
page.Write(fit.CheckSampling());

// Keep only what the predictions need: joint draws of the curve at the seven ages, and of the concentration.
var saved = fit.Keep("curve", "concentration");
var (expected, simulated) = Predict(saved);
for (var i = 0; i < grid.Length; i++)
{
    var mean = expected["score"].Summary(i);
    var noise = expected["variance"].Summary(i).Mean;
    var predictiveSd = Math.Sqrt((mean.StandardDeviation * mean.StandardDeviation) + noise);
    page.WriteHeading(1, $"{grid[i]:F0} months");
    page.WriteLine($"True mean: {Questions * TrueShare(grid[i]):F4}");
    page.WriteLine($"Predictive SD: {predictiveSd:F4}");
    (string Quantity, ElementSummary Value)[] rows =
        [("logOdds", saved["curve"].Summary(i)), ("expected", mean), ("simulated", simulated["score"].Summary(i))];
    page.WriteTable(rows,
        new("Quantity", row => row.Quantity),
        new("Mean", row => row.Value.Mean) { Format = "F4" },
        new("SD", row => row.Value.StandardDeviation) { Format = "F4" },
        new("5%", row => row.Value.Lower) { Format = "F4" },
        new("95%", row => row.Value.Upper) { Format = "F4" });
}

using var file = new MemoryStream();
saved.Save(file);
file.Position = 0;
var loaded = ParameterDraws.Load<Posterior>(file);
var replay = Predict(loaded);
var same = saved.Summary().SequenceEqual(loaded.Summary())
    && expected.Summary().SequenceEqual(replay.Expected.Summary())
    && simulated.Summary().SequenceEqual(replay.Simulated.Summary());
page.WriteLine($"Same answers from the saved file: {same}");

// The expected score varies as the fitted curve varies. A new score also varies between children at the same age.
static (Predictions Expected, Predictions Simulated) Predict(Posterior draws)
{
    var next = draws.BeginUpdate();
    var curve = next.Fitted("curve");
    var size = next.Fitted("concentration");
    var share = Functions.Logistic(curve);
    next.Deterministic("variance", Questions * share * (1 - share) * (Questions + size) / (1 + size));
    next.Outcome("score", Scores(curve, size), [.. Enumerable.Repeat(Questions, curve.Length)]);
    return (next.PredictExpectedResponse(draws), next.Simulate(draws, seed: 2));
}

static BetaBinomial Scores(Expr logOdds, Expr size) =>
    new(Functions.Logistic(logOdds) * size, Functions.Logistic(-logOdds) * size);

static Expr Logit(Expr share) => Functions.Log(share) - Functions.Log(1 - share);

static double TrueShare(double age) =>
    1 / (1 + Math.Exp(3 - (0.065 * (age - 24)) - (0.6 * Math.Sin((age - 24) / 14))));

// Each correct answer increases the chance of another. The resulting count is beta-binomial.
#pragma warning disable CA5394 // A seeded System.Random stream makes the synthetic data. It is not used for security.
int SimulateScore(double share, double size)
{
    var correct = 0;
    for (var asked = 0; asked < Questions; asked++)
    {
        if (random.NextDouble() < ((share * size) + correct) / (size + asked))
        {
            correct++;
        }
    }

    return correct;
}
#pragma warning restore CA5394
