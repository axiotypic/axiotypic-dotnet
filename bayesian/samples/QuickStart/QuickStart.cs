#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include GroupPrediction.cs
#:include ReferencePopulation.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How much do success rates differ between groups, and what is each group's rate?
//
// A small group's own rate is a noisy estimate. This model also learns how far groups vary, and uses that to pull
// each estimate toward the average: a long way for small groups, hardly at all for large ones.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;
using Axiotypic.Statistics.Modeling;

int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];

// The average is on the log odds scale, where 0 means a rate of one half. The spread says how far groups vary.
var model = new Model();
var average = model.Parameter("average", new Normal(0, 1.5));
var spread = model.Parameter("spread", new HalfNormal(1));

// Each group gets a standard normal deviation. Multiplying by the shared spread gives its effect on the log odds.
// The sampler finds this form easier than a prior on the effect itself when the spread is small.
var deviation = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", trials.Length));
var rate = model.Deterministic("rate", Functions.Logistic(average + (spread * deviation)));
model.Observe("successes", new Binomial(rate), Response.Binomial(successes, trials));

// SamplePrior ignores the observed counts.
var prior = model.SamplePrior(20_000, seed: 2);
// A higher target acceptance makes the sampler take smaller steps, which can prevent divergences.
var fit = model.Sample(new NutsOptions(Seed: 1) { Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.95 });

// Compare rate[0], which uses the first group's fitted deviation, with three rates based on average and spread.
var prediction = GroupPrediction.Predict(fit);

// Now choose a population of trials and average the rate over it within each draw. The study has the 296 trials above.
// The plan has 200, half of them in new groups. Index 8 stands for every group that the model did not fit.
(int Group, int Trials)[] study = [.. trials.Index()];
(int Group, int Trials)[] plan = [(2, 60), (4, 40), (8, 100)];
var planned = plan.Sum(cell => cell.Trials);
var populations = AverageRates(prediction);

UpdatedPosterior AverageRates(UpdatedPosterior draws)
{
    var next = draws.BeginUpdate();
    var fitted = next.Fitted("rate");
    next.Deterministic("studyRate", ReferencePopulation.RatePerTrial(fitted, study));

    // Average over possible new groups within each draw.
    var planRate = ReferencePopulation.RatePerTrial(fitted, plan, next.Fitted("populationRate"));
    next.Deterministic("planRate", planRate);
    next.Deterministic("planCount", planned * planRate);

    // Keep the same counts, but let all 100 trials in group 8 share one fresh effect per draw.
    var shared = ReferencePopulation.RatePerTrial(fitted, plan, next.Fitted("newRate"));
    next.Deterministic("oneGroupRate", shared);
    next.Deterministic("oneGroupCount", planned * shared);
    return next.Update();
}

// Compare the three sets of draws at the same precision. RankNormalizedRHat can detect differences
// in spread even when the chains have the same mean. RHat is the classic split statistic on the original scale.
ElementSummary[] rows = [.. fit.Summary(), prediction["zeroRate"].Summary(), prediction["newRate"].Summary(),
    prediction["populationRate"].Summary(), .. populations.Summary()];
using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(rows,
    new("Variable", row => row.Name),
    new("Mean", row => row.Mean) { Format = "F4" },
    new("SD", row => row.StandardDeviation) { Format = "F4" },
    new("5%", row => row.Lower) { Format = "F4" },
    new("95%", row => row.Upper) { Format = "F4" },
    new("R-hat", row => row.RankNormalizedRHat) { Format = "F3" },
    new("Bulk ESS", row => row.BulkEffectiveSampleSize) { Format = "F0" },
    new("Tail ESS", row => row.TailEffectiveSampleSize) { Format = "F0" },
    new("Mean ESS", row => row.EffectiveSampleSize) { Format = "F0" });
page.WriteLine($"{fit.Chains} chains of {fit.Draws} draws, {fit.Divergences} divergences");
var unfitted = plan.Where(cell => cell.Group >= trials.Length).Sum(cell => cell.Trials);
page.WriteLine($"{unfitted} of the {planned} planned trials are in groups that the model did not fit");

// Cell counts weight the groups within a draw. Draw weights then average the results across draws.
var example = ReferencePopulation.TwoDraws([(0, 1), (1, 3)])["average"];
var averages = example.Draws();
page.WriteLine($"Cell counts 1 and 3 give {averages[0]:F4} in the first draw and {averages[1]:F4} in the second.");
page.WriteLine($"Equal draw weights give {averages.Average():F4}. Weights of 3 and 1 give {example.Summary().Mean:F4}.");

// Summary takes the weighted mean across draws after GroupPrediction has averaged over groups within each draw.
var before = GroupPrediction.Predict(prior)["allOrNone"].Summary().Mean;
var after = prediction["allOrNone"].Summaries(new SummaryOptions(interval: SummaryInterval.Shortest));
page.WriteLine("Probability of zero or ten successes in ten trials in one new group");
(string Stage, double Probability)[] events = [("Prior", before), ("Posterior", after[0].Mean)];
page.WriteTable(events, new("Stage", row => row.Stage), new("Probability", row => row.Probability) { Format = "F4" });
page.WriteLine("Uncertainty about this probability after fitting");
page.Write(after);

// Read back the saved draws without fitting again. Close and remove the example file even if loading fails.
var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose))
{
    fit.Save(file);
    file.Position = 0;
    var loaded = ParameterDraws.Load<Posterior>(file);
    var replay = GroupPrediction.Predict(loaded);
    var same = loaded.Summary().SequenceEqual(fit.Summary())
        && replay.Summary().SequenceEqual(prediction.Summary())
        && AverageRates(replay).Summary().SequenceEqual(populations.Summary());
    page.WriteLine($"Same answers from the saved file: {same}");
}
