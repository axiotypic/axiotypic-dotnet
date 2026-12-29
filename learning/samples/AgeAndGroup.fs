// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module AgeAndGroup

open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

// Each row records the number of successes in ten trials. Give all nine rows equal weight.
let reference =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"),
        ReadOnlySeries.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"),
        ReadOnlySeries.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
    )

let queries =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "B"; "A" |], name = "group"),
        ReadOnlySeries.Create([| 12.; 8. |], name = "age")
    )

// Center age at its mean (10) and allow a different age slope in each group.
let spec =
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
