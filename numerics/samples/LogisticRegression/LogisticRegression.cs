#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// At each age, each group makes ten attempts. Does the effect of age differ by group?
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
var trials = Series.Create(Enumerable.Repeat(10, 9).ToArray(), name: "trials");

var groups = new DesignMatrixBuilder().Intercept()
    .Continuous(age, center: Center.Mean).Categorical(group).Interaction(age, group).Build();
var built = new RegressionSpec(groups, Response.Binomial(hits, trials), Link.Logit);
var direct = Binomial(hits, trials).On(Intercept + (Continuous(age, Center.Mean) * Categorical(group)));

DataFrame frame = [age, group, hits, trials];
var a = Formula.Continuous<double>("age", center: Center.Mean);
var factor = Formula.Categorical<string>("group");
var recipe = Formula.Binomial("hits", "trials").On(Formula.Intercept + (a * factor), Link.Logit);

(string Name, RegressionSpec Spec)[] specs = [("Builder", built), ("Series", direct), ("Frame", recipe.Bind(frame))];
var results = Array.ConvertAll(specs, item =>
{
    var full = GeneralizedLinearModel.Fit(item.Spec).GetFitOrThrow();
    var interaction = full.Schema.Interaction("age", "group");
    var reduced = GeneralizedLinearModel.Fit(item.Spec.Without(interaction)).GetFitOrThrow();
    var joint = full.WaldTest(Contrast.ForTerm(interaction).EqualTo());
    return (item.Name, Full: full, Reduced: reduced, Joint: joint, Comparison: LikelihoodRatioTest.Compare(reduced, full));
});

// Rows 5 and 2 compare groups B and A at age 12, two years above the mean.
var fit = results[0].Full;
var means = fit.PredictMean(built.Design);
var probability = means[5];
var change = fit.Estimate(Contrast.Difference(built.Design, 5, 2))[0];

using var page = new ConsoleContentWriter(Console.Out);
page.Write(fit);
page.WriteHeading(1, "Does the effect of age differ by group?");
page.WriteLine($"The full model has {fit.Rank} coefficients. With one slope for every group, it has {results[0].Reduced.Rank}.");
page.WriteTable(results,
    new("Model", result => result.Name),
    new("Deviance", result => result.Full.Deviance),
    new("Wald statistic", result => result.Joint.Statistic),
    new("Likelihood ratio p", result => result.Comparison.PValue));
page.WriteHeading(1, "Groups A and B at age 12");
page.WriteLine($"Group B has a fitted probability of {probability:F3}. Its log odds are {change.Estimate:F3} above those of group A.");
page.WriteLine($"Group A has {means[2]:F3}, a difference of {probability - means[2]:F3}. The odds ratio is {Math.Exp(change.Estimate):F3}.");
