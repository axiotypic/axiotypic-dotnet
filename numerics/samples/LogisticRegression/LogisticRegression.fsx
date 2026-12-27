#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open Axiotypic.Numerics
open Axiotypic.Modeling
open Axiotypic.Numerics.Regression
open type Axiotypic.Modeling.Formulas.SeriesFormula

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

for name, spec in [ "Builder", built; "Series", direct; "Frame", recipe.Bind(frame) ] do
    let full = GeneralizedLinearModel.Fit(spec).GetFitOrThrow()
    let interaction = full.Schema.Interaction("age", "group")
    let reduced = GeneralizedLinearModel.Fit(spec.Without(interaction)).GetFitOrThrow()
    let joint = full.WaldTest(Contrast.ForTerm(interaction).EqualTo())
    let comparison = LikelihoodRatioTest.Compare(reduced, full)
    printfn "%s" name
    printfn "Full and reduced ranks %d %d" full.Rank reduced.Rank
    printfn "Deviance %.12f" full.Deviance
    printfn "Wald statistic %.12f" joint.Statistic
    printfn "Likelihood ratio p %.12f" comparison.PValue

    // Rows 5 and 2 compare groups B and A at age 12, two years above the mean.
    let change = full.Estimate(Contrast.Difference(spec.Design, 5, 2))
    printfn "Probability for B at 12 %.12f" (full.PredictMean(spec.Design)[5])
    printfn "Log odds ratio B to A at 12 %.12f" change[0].Estimate
