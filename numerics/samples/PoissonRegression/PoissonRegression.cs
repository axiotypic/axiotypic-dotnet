#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// Counts come from observation periods of different lengths. Model the rate per unit of time.
var events = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "events");
var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
var time = Series.Create([1d, 2, 1, 1, 1, 2, 2, 1], name: "time");
var offset = Offset.LogExposure(time);
var design = new DesignMatrixBuilder().Intercept().Continuous(x).Continuous(g).Build();
var built = new RegressionSpec(design, Response.Poisson(events), Link.Log, offset);
var direct = Poisson(events).On(Intercept + x + g, offset: offset);
DataFrame frame = [events, x, g, time];
var terms = Formula.Intercept + Formula.Continuous<double>("x") + Formula.Continuous<double>("g");
var named = Formula.Poisson("events").On(terms, offset: Formula.LogExposure("time")).Bind(frame);

(string Name, RegressionSpec Spec)[] specs = [("Builder", built), ("Series", direct), ("Frame", named)];
var results = Array.ConvertAll(specs, item =>
{
    var full = GeneralizedLinearModel.FitPoisson(item.Spec).GetFitOrThrow();
    var reduced = GeneralizedLinearModel.Fit(item.Spec.Without(full.Schema.Term("g"))).GetFitOrThrow();
    return (item.Name, Full: full, Reduced: reduced, Score: ScoreTest.Compare(reduced, item.Spec), Ratio: LikelihoodRatioTest.Compare(reduced, full));
});

// Small runs illustrate what happens when a resampled fit fails.
var fit = results[0].Full;
var bootstrap = ParametricBootstrapTest.Compare(results[0].Reduced, fit, replicates: 32, seed: 173);
var pairs = PairsBootstrap.ConfidenceIntervals(fit, replicates: 64, seed: 173, contrast: Contrast.ForTerm(fit.Schema.Term("g")));
var sparse = pairs.Intervals[0];

// Two groups with equal exposure and 12 independent observations each.
var counts = Series.Create([2, 1, 3, 4, 2, 1, 5, 2, 3, 4, 2, 1, 4, 5, 3, 6, 4, 3, 2, 7, 5, 4, 3, 6], name: "events");
var treated = Series.Create([0d, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], name: "treated");
var rates = GeneralizedLinearModel.FitPoisson(Poisson(counts).On(Intercept + treated)).GetFitOrThrow();
var effect = Contrast.ForTerm(rates.Schema.Term("treated"));
var intervals = PairsBootstrap.ConfidenceIntervals(rates, replicates: 1999, seed: 173, contrast: effect);
if (intervals.Failed != 0)
{
    throw new InvalidOperationException($"{intervals.Failed} failed pairs refits");
}

var interval = intervals.Intervals[0];

using var page = new ConsoleContentWriter(Console.Out);
page.Write(fit);
page.WriteHeading(1, "Do the rates differ between the groups?");
page.WriteTable(results,
    new("Model", result => result.Name),
    new("Deviance", result => result.Full.Deviance),
    new("Score statistic", result => result.Score.Statistic),
    new("Likelihood ratio", result => result.Ratio.Statistic),
    new("Last fitted count", result => result.Full.FittedValues[7]),
    new("Last leverage", result => result.Full.Leverage[7]));
page.WriteHeading(1, "Small runs in which a fit can fail");
page.WriteLine($"The parametric bootstrap made {bootstrap.Replicates.Count} runs. {bootstrap.Failed} failed, and {bootstrap.Extreme} had a likelihood ratio of {bootstrap.Statistic:F3} or more.");
page.WriteLine($"The p-value is {bootstrap.PValue:F4}.");
page.WriteLine($"The pairs bootstrap made {pairs.Replicates.Count} runs. {pairs.Failed} failed.");
page.WriteLine($"The log rate ratio is {sparse.Estimate:F3}, with a lower limit of {sparse.Lower:F3}.");
page.WriteHeading(1, "Two groups with equal exposure");
page.WriteLine($"The log rate ratio is {interval.Estimate:F3}. The 95% pairs interval is {interval.Lower:F3} to {interval.Upper:F3}.");
