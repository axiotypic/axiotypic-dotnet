#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Numerics.Regression/Axiotypic.Numerics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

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

foreach (var (name, spec) in new[] { ("Builder", built), ("Series", direct), ("Frame", recipe.Bind(frame)) })
{
    var full = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
    var interaction = full.Schema.Interaction("age", "group");
    var reduced = GeneralizedLinearModel.Fit(spec.Without(interaction)).GetFitOrThrow();
    var joint = full.WaldTest(Contrast.ForTerm(interaction).EqualTo());
    var comparison = LikelihoodRatioTest.Compare(reduced, full);
    Console.WriteLine(name);
    Print($"Full and reduced ranks {full.Rank} {reduced.Rank}");
    Print($"Deviance {full.Deviance:F12}");
    Print($"Wald statistic {joint.Statistic:F12}");
    Print($"Likelihood ratio p {comparison.PValue:F12}");

    // Rows 5 and 2 compare groups B and A at age 12, two years above the mean.
    var change = full.Estimate(Contrast.Difference(spec.Design, 5, 2));
    Print($"Probability for B at 12 {full.PredictMean(spec.Design)[5]:F12}");
    Print($"Log odds ratio B to A at 12 {change[0].Estimate:F12}");
}

static void Print(FormattableString line) => Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
