// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.SupportAnalysisTests

open System.Numerics
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private token () = TestContext.Current.CancellationToken
let private a = TableAxis.Create("a", [| 0; 1 |])
let private b = TableAxis.Create("b", [| 0; 1 |])
let private c = TableAxis.Create("c", [| 0; 1 |])

// Every pair total is positive. The two empty cells are at opposite corners.
let private corners = CountTable.Create([| a; b; c |], [| 0L; 1L; 1L; 1L; 1L; 1L; 1L; 0L |])

let private pairs = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c))

let private weighted (weights: MarginWeight seq) =
    weights |> Seq.sumBy (fun weight -> weight.Weight * BigInteger(weight.Total: int64))

[<Fact>]
let ``opposite corners are forced to zero although every pair total is positive`` () =
    let spec = LogLinearSpec.Create(corners, pairs, SamplingPlan.FixedTotal)

    match SupportAnalysis.Find(spec, SupportOptions(), token ()) with
    | :? SupportResult.Found as found ->
        Assert.Equal<int>([| 0; 7 |], found.ForcedZeros.ToArray())
        Assert.Equal(BigInteger.Zero, weighted found.Exclusion)

        for cell in 0..7 do
            Assert.Equal(found.Cells[cell] = CellSupport.Supported, found.Witness[cell].Sign > 0)
    | other -> failwith $"Expected a proof for every cell, not {other}"

    // The fit gives up on the same table.
    match LogLinear.Fit(spec, LogLinearOptions(), token ()) with
    | :? TableFitResult.Failure as failure -> Assert.Equal(TableFitError.Separated, failure.Error)
    | _ -> failwith "Expected separation"

[<Fact>]
let ``margins alone give the same cells`` () =
    let margins = [| corners.Project(a, b); corners.Project(a, c); corners.Project(b, c) |]

    match SupportAnalysis.Find(MarginProblem.Create([| a; b; c |], margins)) with
    | :? SupportResult.Found as found -> Assert.Equal<int>([| 0; 7 |], found.ForcedZeros.ToArray())
    | other -> failwith $"Expected a proof for every cell, not {other}"

[<Fact>]
let ``margins that contradict each other have a proof`` () =
    let rows = CountTable.Create([| a |], [| 2L; 1L |])
    let columns = CountTable.Create([| b |], [| 2L; 2L |])

    match SupportAnalysis.Find(MarginProblem.Create([| a; b |], [| rows; columns |])) with
    | :? SupportResult.Infeasible as infeasible ->
        Assert.True((weighted infeasible.Contradiction).Sign < 0)

        for row in 0..1 do
            for column in 0..1 do
                let sum =
                    infeasible.Contradiction
                    |> Seq.filter (fun weight ->
                        weight.Axes.Count = 0 || weight.Cell = (if weight.Axes[0].Name = "a" then row else column))
                    |> Seq.sumBy _.Weight

                Assert.True(sum.Sign >= 0)
    | other -> failwith $"Expected a contradiction, not {other}"

[<Fact>]
let ``a search that stops early is not evidence`` () =
    let spec = LogLinearSpec.Create(corners, pairs, SamplingPlan.FixedTotal)

    match SupportAnalysis.Find(spec, SupportOptions(MaxPivots = 1), token ()) with
    | :? SupportResult.Indeterminate as stopped ->
        Assert.Equal(SupportError.PivotLimit, stopped.Error)
        Assert.Equal(1, stopped.Pivots)
        Assert.Equal(CellSupport.Supported, stopped.Cells[1])
        Assert.Equal(CellSupport.Unresolved, stopped.Cells[0])
        Assert.Equal(CellSupport.Unresolved, stopped.Cells[7])
    | other -> failwith $"Expected the limit to stop the search, not {other}"
