#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// At each age, each group makes ten attempts. Does the effect of age differ by group?
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)

let groups =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous(age, center = Center.Mean)
        .Categorical(group)
        .Interaction(age, group)
        .Build()

let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let trials = Series.Create(Array.create 9 10, name = "trials")
let built = RegressionSpec(groups, Response.Binomial(hits, trials), Link.Logit)
let centered = Continuous(age, center = Center.Mean)
let direct = Binomial(hits, trials).On(Intercept + centered * Effect group, Link.Logit)

let frame = DataFrame()
frame.Add age
frame.Add group
frame.Add hits
frame.Add trials
let a = Formula.Continuous<float>("age", center = Center.Mean)
let factor = Formula.Categorical<string>("group")
let recipe = Formula.Binomial("hits", "trials").On(Formula.Intercept + a * factor, Link.Logit)

let results =
    [
        for name, spec in [ "Builder", built; "Series", direct; "Frame", recipe.Bind(frame) ] do
            let full = GeneralizedLinearModel.Fit(spec).GetFitOrThrow()
            let interaction = full.Schema.Interaction("age", "group")
            let reduced = GeneralizedLinearModel.Fit(spec.Without(interaction)).GetFitOrThrow()
            let joint = full.WaldTest(Contrast.ForTerm(interaction).EqualTo())
            let comparison = LikelihoodRatioTest.Compare(reduced, full)
            {| Name = name; Full = full; Reduced = reduced; Joint = joint; Comparison = comparison |}
    ]

// Rows 5 and 2 compare groups B and A at age 12, two years above the mean.
let fit = results[0].Full
let means = fit.PredictMean built.Design
let probability = means[5]
let change = fit.Estimate(Contrast.Difference(built.Design, 5, 2))[0]
let oddsRatio = exp change.Estimate

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write fit
    page.WriteHeading(1, "Does the effect of age differ by group?")
    page.WriteLineFormat
        $"The full model has {fit.Rank} coefficients. With one slope for every group, it has {results[0].Reduced.Rank}."
    page.WriteTable(
        results,
        ContentColumn("Model", _.Name),
        ContentColumn("Deviance", _.Full.Deviance),
        ContentColumn("Wald statistic", _.Joint.Statistic),
        ContentColumn("Likelihood ratio p", _.Comparison.PValue)
    )
    page.WriteHeading(1, "Groups A and B at age 12")
    page.WriteLineFormat
        $"Group B has a fitted probability of {probability:F3}. Its log odds are {change.Estimate:F3} above those of group A."
    page.WriteLineFormat
        $"Group A has {means[2]:F3}, a difference of {probability - means[2]:F3}. The odds ratio is {oddsRatio:F3}."
