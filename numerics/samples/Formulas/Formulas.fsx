#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let showFit label (spec: RegressionSpec) =
    let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
    let terms =
        [ for column in spec.Design.Schema.Columns -> $"{column.DisplayName} {fit.Coefficients[column.Index]:F2}" ]
    printfn "%s: %s" label (String.Join(", ", terms))

let showColumns label (spec: RegressionSpec) = printfn "%s: %s" label (String.Join(", ", spec.Design.Schema.Columns))

let showRow label (spec: RegressionSpec) =
    printfn "%s, B at age 12: %s" label (String.Join(", ", spec.Design.RowSpan(5).ToArray()))

// A formula has an intercept only if you write one.
let x = Series.Create([| 1.; 2.; 3. |], name = "x")
let y = Series.Create([| 3.; 4.; 5. |], name = "y")
let line = Gaussian(y).On(Intercept + Effect x) // y = a + b x
let throughZero = Gaussian(y).On(Effect x) // y = b x
showFit "With an intercept" line
showFit "Without one" throughZero

// Let the slope of age differ by group.
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)
let scores = Series.Create([| 2.; 3.; 4.; 3.; 5.; 7.; 4.; 6.; 8. |], name = "score")
let direct = Gaussian(scores).On(Intercept + Cross(age, group))
let centered = Gaussian(scores).On(Intercept + Continuous(age, Center.Mean) * Effect group)
showColumns "Crossed" direct
showRow "Crossed" direct
showRow "Centered" centered

// Declare a formula over names once, then bind it to each training frame.
let a = Formula.Continuous<float>("age", Center.Mean)
let g = Formula.Categorical<string>("group")
let recipe = Formula.Gaussian("score").On(Formula.Intercept + a * g)
let training = DataFrame()
training.Add age
training.Add group
training.Add scores
let bound = recipe.Bind training
showRow "Bound by name" bound

// Terms follow their first declaration. Here the interaction comes before the main effects.
let reordered = Formula.Gaussian("score").On(Formula.Intercept + Formula.Interaction(a, g) + a + g)
showColumns "Interaction first" (reordered.Bind training)
