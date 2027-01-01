#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);
var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4]));
var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));

// The fit chooses a factorization, unless you do.
var chosen = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
var sparse = GeneralizedLinearMixedModel.Fit(spec, factorization: MixedModelFactorization.Sparse).GetFitOrThrow();
var dense = GeneralizedLinearMixedModel.Fit(spec, factorization: MixedModelFactorization.Dense).GetFitOrThrow();
page.WriteLine($"Chosen: {chosen.Factorization}");
foreach (var fit in new[] { sparse, dense })
{
    page.WriteLine($"{fit.Factorization}: log likelihood {fit.LogLikelihood:F3}, singular {fit.IsSingular}");
}
