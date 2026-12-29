#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Bayesian/Axiotypic.MachineLearning.Bayesian.csproj
#:include ../AgeAndGroup.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Bayesian;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var spec = AgeAndGroup.Spec;
var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 2));
model.Observe("hits", spec, beta);
var posterior = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });

Console.WriteLine($"Divergences {posterior.Divergences}");
Console.WriteLine($"Depth limit hits {posterior.MaximumDepthHits}");
Console.WriteLine($"Sampling checks passed {posterior.CheckSampling().Passed}");

// Explain the first query (age 12, group B) at every joint draw of the six coefficients.
var query = AgeAndGroup.Queries.SliceRows(0, 1);
var result = PosteriorShap.Exact(spec, posterior, "beta", AgeAndGroup.Reference, query, FormulaShapOutput.Probability);
Console.WriteLine($"Reference mean {100 * result.SummarizeBaseValue(0).Mean:F2}%");
Console.WriteLine($"Prediction {100 * result.SummarizePrediction(0).Mean:F2}%");

for (var i = 0; i < result.InputNames.Length; i++)
{
    var change = result.SummarizeContribution(0, i, level: 0.95);
    Console.WriteLine($"{result.InputNames[i]} {100 * change.Mean:F2} percentage points");
    Console.WriteLine($"95% credible interval [{100 * change.Lower:F2}, {100 * change.Upper:F2}]");
    Console.WriteLine($"Probability positive {100 * change.ProbabilityPositive:F1}%");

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
    Console.WriteLine($"Monte Carlo standard error {100 * error:F4} percentage points");
    Console.WriteLine($"Rank R-hat {ranks.RankNormalizedRHat:F5}");
    Console.WriteLine($"Bulk ESS {ranks.BulkEffectiveSampleSize:F1}");
    Console.WriteLine($"Tail ESS {ranks.TailEffectiveSampleSize:F1}");
}

Console.Write(result);
