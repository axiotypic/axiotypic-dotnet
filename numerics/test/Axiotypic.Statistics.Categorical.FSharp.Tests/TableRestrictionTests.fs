// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.TableRestrictionTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

[<Fact>]
let ``quasi-symmetry is tested with and without a second fit`` () =
    let first = TableAxis.Create("first", [| 0; 1; 2 |])
    let second = TableAxis.Create("second", [| 0; 1; 2 |])
    let table = CountTable.Create([| first; second |], [| 62L; 14L; 7L; 23L; 41L; 18L; 5L; 29L; 36L |])
    let terms = GeneratorSet.Maximal(Generator.Of(first, second))
    let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal)
    let token = TestContext.Current.CancellationToken

    let regular (result: TableFitResult) =
        match result with
        | :? TableFitResult.Regular as ok -> ok.Fit
        | _ -> failwith "Expected a regular fit"

    let full = LogLinear.Fit(spec, LogLinearOptions(), token) |> regular
    let cells = ReadOnlySpan [| 1; 5; 6; 3; 7; 2 |]
    let contrast = full.Basis.CreateContrast(cells, ReadOnlySpan [| 1.0; 1.0; 1.0; -1.0; -1.0; -1.0 |])
    let equation = contrast.EqualTo()
    let wald = SamplingInference.From(full, token).WaldTest(equation)
    Assert.Equal(3.131901841600701, wald.Statistic, 1e-7)
    Assert.Equal(1, wald.NumeratorDegreesOfFreedom)

    let quasi = LogLinear.FitRestricted(full, equation, token) |> regular
    Assert.Equal(16.432712369706437, quasi.FittedCounts[1], 1e-7)
    let test = TableComparison.Nested(quasi, full, NestedStatistic.LikelihoodRatio)
    Assert.Equal(3.1878468108373825, test.Statistic, 1e-7)
    Assert.Equal(0.0741876689156485, test.PValue, 1e-9)

    // The mean of one cell depends on the total, which the design fixed.
    let mean = full.Basis.CreateContrast(ReadOnlySpan [| 0 |], ReadOnlySpan [| 1.0 |]).EqualTo(ReadOnlySpan [| 4.0 |])

    Assert.Throws<ArgumentException>("hypothesis", (fun () -> LogLinear.FitRestricted(full, mean, token) |> ignore))
    |> ignore
