#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Flight.cs
#:include FlightIntegral.cs
#:include FlightPosterior.cs
#:include LaunchModel.cs
#:include LinkCurve.cs
#:include Omission.cs
#:include Peak.cs
#:include SplitT.cs
#:include WeightedDraws.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How much does a conclusion about shuttle launches in the cold depend on the link, on one flight and on the prior?
//
// The program answers with the sampler, and checks the sampler in two other ways that work because there are only two
// parameters: a sum on a grid, and weighted draws from a t distribution.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples.Launches;

// The tests put the data beside the published program. In a checkout the data is beside this file.
var path = Path.Combine(AppContext.BaseDirectory, "Flights.csv");
if (!File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "Flights.csv");
}

var flights = LaunchModel.Read(path);
using var page = new ConsoleContentWriter(Console.Out);

// A flat prior spreads its belief over every line, so no share of it is left for any one. It has no evidence.
try
{
    LaunchModel.BuildPartial(LinkCurve.Logit, flights, keep55: false, keep75: false).Compile().EstimateEvidence(1000, 1, "identity");
}
catch (InvalidOperationException refusal)
{
    page.WriteLine($"Refused: {refusal.Message}");
}

// Fit each link with the sampler, with weighted draws and with a grid.
var options = new NutsOptions(1067) { Chains = 4, Warmup = 1000, Draws = 2000, TargetAcceptance = 0.95 };
var results = LinkCurve.All.Select((link, i) =>
{
    var model = LaunchModel.Build(link, flights).Compile();
    return new
    {
        Link = link,
        Model = model,
        Fit = model.Sample(options with { Seed = options.Seed + (ulong)i }),
        Weighted = WeightedDraws.ToPrecision(model, SplitT.Fit(model, Peak.Find(model, [0, 0])), 0.005, seed: 1 + (2 * i)),
        Grid = FlightIntegral.Create(link, flights),
        Evidence = model.EstimateEvidence(400_000, 1073 + (ulong)i, "identity"),
    };
}).ToArray();

page.WriteHeading(1, "Mean slope per °F, three ways");
page.WriteLine($"Every check passed: {results.All(row => row.Fit.CheckSampling().Passed && row.Weighted.IsStable)}");
page.WriteTable(results,
    new("Link", row => row.Link.Name),
    new("Sampler", row => row.Fit["slope"].Summary().Mean) { Format = "F4" },
    new("Sampler error", row => row.Fit["slope"].Summary().MonteCarloStandardError) { Format = "F4" },
    new("Weighted draws", row => row.Weighted.Average(line => line[1] / 10).Mean) { Format = "F4" },
    new("Weighted error", row => row.Weighted.Average(line => line[1] / 10).StandardError) { Format = "F4" },
    new("Grid", row => row.Grid.All.Slope) { Format = "F4" });

page.WriteHeading(1, "Evidence for each link");
page.WriteTable(results,
    new("Link", row => row.Link.Name),
    new("Prior draws", row => 1e6 * Math.Exp(row.Evidence.LogEvidence)) { Format = "F3" },
    new("Prior error", row => 1e6 * Math.Exp(row.Evidence.LogEvidence) * row.Evidence.LogEvidenceStandardError) { Format = "F3" },
    new("Weighted draws", row => 1e6 * Math.Exp(row.Weighted.LogIntegral)) { Format = "F3" },
    new("Weighted error", row => 1e6 * Math.Exp(row.Weighted.LogIntegral) * row.Weighted.RelativeError) { Format = "F3" },
    new("Grid", row => 1e6 * Math.Exp(row.Grid.All.LogEvidence)) { Format = "F3" });
page.WriteLine($"Chance of cloglog against logit, if both start at 0.5: {results[2].Evidence.ProbabilityAgainst(results[0].Evidence, 0.5):F3}");

// Leave out each flight in turn, and fit the model again every time. Each refit needs random numbers of its own.
var logit = results[0];
var score = logit.Model.LogLikelihood(logit.Fit, "trouble").Loo();
var target = LaunchModel.Target(flights);
var report = score.Influence(logit.Fit, new InfluenceTarget(target, "slope", "log odds per °F"), [.. target.RowKeys],
    options with { Seed = 2000, Draws = 1000 }, split => LaunchModel.Rebuild(LinkCurve.Logit, flights, split),
    workers: 4);
var rest = flights.Select((_, i) => logit.Grid.Without(i)).ToArray();
var omissions = flights.Select((flight, i) => new
{
    Flight = flight,
    Index = i,
    Row = report.Rows[i],
    ChanceFromRest = Math.Exp(logit.Grid.All.LogEvidence - rest[i].LogEvidence),
    Moved = Omission.FromIntegrals(logit.Grid.All, rest[i], i),
}).OrderByDescending(row => row.Moved.AllToRest).Take(8).ToArray();
page.WriteHeading(1, "Leave out one flight");
page.WriteLine($"Every refit passed its checks: {report.IsComplete}");
page.WriteTable(omissions,
    new("Launch", row => row.Flight.Launch),
    new("°F", row => row.Flight.Temperature),
    new("Trouble", row => row.Flight.Trouble == 1 ? "yes" : "no"),
    new("Chance from the rest", row => row.ChanceFromRest) { Format = "F3" },
    new("Change in slope", row => row.Row.Change) { Format = "F3" },
    new("Its error", row => double.Hypot(report.Full.MonteCarloStandardError, row.Row.Omitted!.MonteCarloStandardError)) { Format = "F3" },
    new("All to rest", row => row.Moved.AllToRest) { Format = "F3" },
    new("Rest to all", row => row.Moved.RestToAll) { Format = "F3" },
    new("Predictions", row => row.Moved.PredictedAllToRest) { Format = "F3" });

// The sampler gives the same divergences from two fits, so this also works with more parameters than a grid can handle.
var warmest = omissions[0];
var refit = LaunchModel.Rebuild(LinkCurve.Logit, flights, score.LeaveOut(warmest.Index));
var moved = Omission.FromFits(logit.Fit, refit, refit.Training.Sample(options with { Seed = 2500 }), warmest.Flight.Trouble);
(string Name, double Fits, double Error, double Grid)[] divergences = [
    ("All to rest", moved.AllToRest, moved.StandardErrors!.AllToRest, warmest.Moved.AllToRest),
    ("Rest to all", moved.RestToAll, moved.StandardErrors.RestToAll, warmest.Moved.RestToAll),
    ("Predictions", moved.PredictedAllToRest, moved.StandardErrors.PredictedAllToRest, warmest.Moved.PredictedAllToRest)];
page.WriteHeading(1, $"Launch {warmest.Flight.Launch} from two fits");
page.WriteTable(divergences,
    new("Divergence", row => row.Name),
    new("Fits", row => row.Fits) { Format = "F3" },
    new("Its error", row => row.Error) { Format = "F3" },
    new("Grid", row => row.Grid) { Format = "F3" });

// Compare the links again without each of those flights. The third ratio is the second over the first.
var ratios = omissions.Select(row => new
{
    Left = $"Launch {row.Flight.Launch}",
    LogEvidence = Array.ConvertAll(results, link => link.Grid.Without(row.Index).LogEvidence),
}).Prepend(new { Left = "None", LogEvidence = Array.ConvertAll(results, link => link.Grid.All.LogEvidence) });
page.WriteHeading(1, "Ratios of evidence without one flight");
page.WriteTable(ratios,
    new("Left out", row => row.Left),
    new("Probit / logit", row => Math.Exp(row.LogEvidence[1] - row.LogEvidence[0])) { Format = "F3" },
    new("Cloglog / logit", row => Math.Exp(row.LogEvidence[2] - row.LogEvidence[0])) { Format = "F3" },
    new("Cloglog / probit", row => Math.Exp(row.LogEvidence[2] - row.LogEvidence[1])) { Format = "F3" });

// Keep only a part of the prior. Compare the predictions with those of the whole prior. With a flat prior, very steep lines
// remain possible, so the slope has a long tail and needs more draws.
page.WriteHeading(1, "Leave out a part of the prior");
(string Name, bool Keep55, bool Keep75)[] parts = [
    ("Only the chance at 55 °F", true, false), ("Only the chance at 75 °F", false, true), ("Neither, a flat prior", false, false)];
page.WriteTable(parts.Select((part, i) => (part.Name, Fit: LaunchModel.BuildPartial(LinkCurve.Logit, flights, part.Keep55, part.Keep75)
    .Sample(options with { Seed = 3000 + (ulong)i, Draws = 10_000 }))),
    new("Prior", row => row.Name),
    new("Passed", row => row.Fit.CheckSampling().Passed ? "yes" : "no"),
    new("Slope", row => row.Fit["slope"].Summary().Mean) { Format = "F3" },
    new("Its error", row => row.Fit["slope"].Summary().MonteCarloStandardError) { Format = "F3" },
    new("Predictions", row => Omission.Predicted(logit.Grid.All.Chances, Omission.MeanChances(row.Fit))) { Format = "F3" });

// Draw whole sets of 23 launches from the prior, and ask how often one is no likelier than the real one.
var check = logit.Model.CheckPredictions(logit.Model.SamplePrior(2000, 1072), "trouble", seed: 1072);
var surprise = check.Statistic(logit.Grid.LogEvidence);
var events = check.Statistic(trouble => trouble.ToArray().Sum());
page.WriteHeading(1, "Would the prior expect data like these?");
(string Name, double Share)[] shares = [
    ("No likelier than the real launches", surprise.AtMostObserved),
    ("7 or fewer launches with trouble", events.AtMostObserved),
    ("7 or more launches with trouble", events.AtLeastObserved)];
page.WriteTable(shares,
    new("Simulated launches", row => row.Name),
    new("Share", row => row.Share) { Format = "F3" });

page.WriteHeading(1, "How well does each link predict one launch from the others?");
page.Write(ModelRanking.Create(results.ToDictionary(row => row.Link.Name,
    row => row.Model.LogLikelihood(row.Fit, "trouble").Loo())));
