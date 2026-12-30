#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

using var page = new ConsoleContentWriter(Console.Out);
var x = Series.Create([-1d, 0, 1, 2], name: "x");
var twice = Series.Create([-2d, 0, 2, 4], name: "twice");
var score = Series.Create([2d, 3, 6, 7], name: "score");
var unknown = Series.Create([2d, double.NaN, 6, 7], name: "score");
var passed = Series.Create([0, 0, 1, 1], name: "passed");

page.WriteLine($"{Explain(Gaussian(score).On(Intercept + x))}");
page.WriteLine($"{Explain(Gaussian(unknown).On(Intercept + x))}");
page.WriteLine($"{Explain(Gaussian(score).On(Intercept + x + twice))}");
page.WriteLine($"{Explain(Bernoulli(passed).On(Intercept + x))}");

// Above, everyone below x = 0.5 failed and everyone above it passed. Here one person below it passed and one above it
// failed.
var mixed = Series.Create([0, 1, 0, 1], name: "passed");
page.WriteLine($"{Describe(GeneralizedLinearModel.Fit(Bernoulli(mixed).On(Intercept + x)).GetFitOrThrow())}");

// The compiler warns if a switch misses a reason.
static string Explain(RegressionSpec spec) => GeneralizedLinearModel.Fit(spec) switch
{
    RegressionFit success => $"{success.Rank} coefficients",
    MissingData missing => $"Missing input values: {missing.Observations.Count}",
    RankDeficient { AliasedColumn: { } column } => $"'{column.DisplayName}' repeats the columns before it",
    RankDeficient => "The columns are linearly dependent, or there are too few rows",
    Separated => "There is no finite estimate",
    NotConverged stopped => $"The solver stopped after {stopped.Iterations} iterations",
    null => "The result is empty",
};

// It also warns if a switch misses a type of fit.
static string Describe(RegressionFit fit) => fit switch
{
    GaussianFit gaussian => $"Residual variance {gaussian.ResidualVariance:F2}",
    BinomialFit binomial => $"First coefficient on the log odds scale {binomial.Coefficients[0]:F2}",
    PoissonFit poisson => $"First coefficient on the log count scale {poisson.Coefficients[0]:F2}",
};
