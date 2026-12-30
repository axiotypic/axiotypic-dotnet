// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.CategoricalResponseSpecTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private choice = TableAxis.Create("choice", [| "bus"; "car"; "walk" |])

[<Fact>]
let ``rows join labels, counts and a continuous predictor`` () =
    let response = Response.Multinomial(ReadOnlySpan [| [| 4; 1; 2 |]; [| 0; 0; 0 |] |])

    let design = DesignMatrixBuilder().Intercept().Continuous("distance", ReadOnlySpan [| 0.5; 1.5 |]).Build()

    let spec = CategoricalResponseSpec.Create(classes = choice, response = response, design = design)

    Assert.Equal<int>([| 7; 0 |], spec.Response.Trials.ToArray())
    Assert.Equal<string>([| "bus"; "car"; "walk" |], spec.Classes.Levels<string>().Keys)
    Assert.Empty spec.ProfileAxes

[<Fact>]
let ``a table gives one row per profile and refuses a total above Int32`` () =
    let region = TableAxis.Create("region", [| "north"; "south" |])
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let table = CountTable.Create([| choice; region |], [| 1L; 2L; 3L; 4L; 5L; 6L |])
    let spec = CategoricalResponseSpec.FromTable(table = table, classes = choice, design = design)

    Assert.Equal<int>([| 1; 3; 5; 2; 4; 6 |], spec.Response.Counts.ToArray())
    Assert.Same(region, Assert.Single spec.ProfileAxes)

    let large = CountTable.Create([| choice; region |], [| 1L; 2147483647L; 3L; 1L; 5L; 0L |])

    Assert.Throws<ArgumentException>(
        "table",
        fun () -> CategoricalResponseSpec.FromTable(large, choice, design) |> ignore
    )
    |> ignore
