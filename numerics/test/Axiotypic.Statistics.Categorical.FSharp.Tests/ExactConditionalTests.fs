// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.ExactConditionalTests

open System
open System.Threading
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private token () = TestContext.Current.CancellationToken
let private treatment = TableAxis.Create("treatment", [| "A"; "B"; "C" |])
let private outcome = TableAxis.Create("outcome", [| "worse"; "same"; "better" |])

let private patients = CountTable.Create([| treatment; outcome |], [| 2L; 0L; 2L; 2L; 0L; 2L; 0L; 2L; 0L |])

let private problem =
    let terms = GeneratorSet.Maximal(Generator.Of(treatment), Generator.Of(outcome))
    ConditionalProblem.Create(LogLinearSpec.Create(patients, terms, SamplingPlan.FixedBy(treatment)))

[<Fact>]
let ``each order of the tables has its own p-value`` () =
    // The fractions come from a separate script.
    for ordering, expected in
        [ TableOrdering.Probability, 11. / 75.; TableOrdering.Pearson, 1. / 25.; TableOrdering.Deviance, 3. / 35. ] do
        match ExactConditional.Test(problem, ordering, cancellationToken = token ()) with
        | :? ExactResult.Complete as result ->
            Assert.Equal(expected, result.Test.PValue, 1e-12)
            Assert.Equal(0., result.Test.UnresolvedProbability)
            Assert.Equal((ordering <> TableOrdering.Probability), result.Test.Statistic.HasValue)
        | other -> failwith $"Expected a p-value, not {other}"

[<Fact>]
let ``the tables add up to one and all have the same totals`` () =
    match ExactConditional.Enumerate(problem, cancellationToken = token ()) with
    | :? EnumerationResult.Complete as result ->
        let law = result.Distribution
        Assert.Equal(int64 law.Count, result.TableCount)
        Assert.Equal(1., Array.sum (law.Probabilities.ToArray()), 1e-12)

        for i in 0 .. law.Count - 1 do
            let table = CountTable.Create([| treatment; outcome |], law.Outcome(i).ToArray())
            Assert.Equal<int64>(patients.Margin(treatment), table.Margin(treatment))
            Assert.Equal<int64>(patients.Margin(outcome), table.Margin(outcome))

        Assert.Equal<int64>(patients.Counts.ToArray(), law.Outcome(law.ObservedIndex.Value).ToArray())
    | other -> failwith $"Expected every table, not {other}"

[<Fact>]
let ``a search that stops early has a reason and no p-value`` () =
    match ExactConditional.Test(problem, TableOrdering.Pearson, EnumerationBudget(MaxStates = 10L), token ()) with
    | :? ExactResult.Failure as failure ->
        Assert.Equal(EnumerationError.StateLimit, failure.Error)
        Assert.Equal((10L, 11L), (failure.Limit.Value, failure.Requested.Value))
    | other -> failwith $"Expected a state limit, not {other}"

    // Cancellation is not a result.
    Assert.Throws<OperationCanceledException>(fun () ->
        ExactConditional.Test(problem, TableOrdering.Pearson, cancellationToken = CancellationToken(true)) |> ignore)
    |> ignore

[<Fact>]
let ``whole-number sums can replace a model`` () =
    let row = IntegerStatistics.FromMargin(patients, treatment)
    let column = IntegerStatistics.FromMargin(patients, outcome)

    let weights =
        [|
            for statistics in [ row; column ] do
                for i in 0 .. statistics.Count - 1 do
                    yield! statistics.Coefficients(i).ToArray()
        |]

    let sums = IntegerStatistics.Create(9, ReadOnlySpan weights)

    match
        ExactConditional.Test(
            ConditionalProblem.Create(patients, sums),
            TableOrdering.Probability,
            cancellationToken = token ()
        )
    with
    | :? ExactResult.Complete as result -> Assert.Equal(11. / 75., result.Test.PValue, 1e-12)
    | other -> failwith $"Expected a p-value, not {other}"
