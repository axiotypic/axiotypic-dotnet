#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Bayesian/Axiotypic.MachineLearning.Bayesian.csproj
#:include ../AgeAndGroup.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Bayesian;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

var spec = AgeAndGroup.Spec;
var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 2));
model.Observe("hits", spec, beta);
var posterior = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });

// Explain the first query (age 12, group B) at every joint draw of the six coefficients.
var query = AgeAndGroup.Queries.SliceRows(0, 1);
var result = PosteriorShap.Exact(spec, posterior, "beta", AgeAndGroup.Reference, query, PredictionScale.Probability);
var rows = Enumerable.Range(0, result.InputNames.Length).Select(i =>
{
    // Keep the draws in chain order to check the contribution itself.
    var chains = new double[result.Chains][];
    for (var chain = 0; chain < result.Chains; chain++)
    {
        chains[chain] = new double[result.Draws];
        for (var draw = 0; draw < result.Draws; draw++)
        {
            chains[chain][draw] = result.Values[chain, draw, 0, i];
        }
    }

    var ranks = ChainDiagnostics.EvaluateRanks(chains);
    var sd = Stats.StandardDeviation<double>(chains.SelectMany(values => values).ToArray());
    var error = sd / Math.Sqrt(ChainDiagnostics.EffectiveSampleSize(chains));
    return (Input: result.InputNames[i], Change: result.SummarizeContribution(0, i, level: 0.95), Error: error, Ranks: ranks);
});

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"There were {posterior.Divergences} divergences and {posterior.MaximumDepthHits} hits on the depth limit.");
page.Write(posterior.CheckSampling());
page.WriteLine($"The reference mean is {100 * result.SummarizeBaseValue(0).Mean:F2}%.");
page.WriteLine($"The prediction is {100 * result.SummarizePrediction(0).Mean:F2}%.");
page.WriteTable(rows,
    new("Input", row => row.Input),
    new("Mean", row => 100 * row.Change.Mean) { Format = "F2" },
    new("Lower", row => 100 * row.Change.Lower) { Format = "F2" },
    new("Upper", row => 100 * row.Change.Upper) { Format = "F2" },
    new("Positive (%)", row => 100 * row.Change.ProbabilityPositive) { Format = "F1" },
    new("MCSE", row => 100 * row.Error) { Format = "F4" },
    new("Rank R-hat", row => row.Ranks.RankNormalizedRHat) { Format = "F5" },
    new("Bulk ESS", row => row.Ranks.BulkEffectiveSampleSize) { Format = "F1" },
    new("Tail ESS", row => row.Ranks.TailEffectiveSampleSize) { Format = "F1" });
page.WriteLine("Mean, Lower, Upper and MCSE are in percentage points.");
page.WriteLine("Lower and Upper are the limits of the central 95% credible interval. Positive is the share of draws above zero.");
page.WriteLine("MCSE is the Monte Carlo standard error of the mean. ESS is the effective sample size.");
page.Write(result);
