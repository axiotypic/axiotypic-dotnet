// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.OutcomePermutationTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private column (data: double[]) = Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

[<Theory>]
[<InlineData(1)>]
[<InlineData(4)>]
let ``none of 99 shuffles fits a line as well`` (workers: int) =
    // The C# test makes the same call and expects the same rows.
    let x = [| 1. .. 12. |]
    let y = x |> Array.map (fun value -> 2. * value + 1.)

    let test =
        Validation.TestPermutedOutcomes(
            ValidationScore.RootMeanSquaredError,
            y,
            OutcomeExchange.BetweenRows,
            (fun outcomes run token ->
                Validation
                    .CrossValidate(Regressors.OrdinaryLeastSquares(), column x, outcomes, Splits.KFold 3, run, token)
                    .PooledScore),
            permutations = 99,
            options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = workers)
        )

    Assert.False test.IsExact
    Assert.Equal(99, test.Permutations)
    Assert.Equal(0, test.AsFavorable)
    Assert.Equal(0.01, test.PValue)
    Assert.Equal<int>([| 2; 10; 6; 9; 1; 5; 4; 7; 0; 3; 11; 8 |], test.SourceRows 98)

[<Fact>]
let ``whole children exchange outcomes and each search rebuilds its split`` () =
    // This is the example in the package README.
    let child = [| 0; 1; 2; 3; 4; 5; 6; 7; 0; 1; 2; 3; 4; 5; 6; 7 |]
    let diagnosis = [| 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0.; 1.; 0. |]
    let visits = column [| 7.; 2.; 5.; 4.; 8.; 1.; 6.; 3.; 6.; 3.; 4.; 5.; 9.; 2.; 7.; 1. |]
    let plans: IBinaryClassifier<_> list = [ for penalty in [ 0.1; 1.; 10. ] -> Classifiers.Logistic penalty ]
    let score = ValidationScore.BrierScore

    let search (outcomes: double[]) (run: FitOptions) (token: CancellationToken) =
        let split = Splits.StratifiedGroupKFold(4, child, outcomes)
        let choice = Validation.SelectBest(ValidationScores score, plans, visits, outcomes, split, run, token)
        choice.Scores[choice.BestIndex].PooledScore

    let test =
        Validation.TestPermutedOutcomes(
            score,
            diagnosis,
            OutcomeExchange.BetweenGroups child,
            search,
            permutations = 999,
            options = FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 4)
        )

    Assert.Empty test.Failures
    Assert.False test.IsExact
    Assert.Equal(0.120814550146, test.ObservedScore, 9)
    Assert.Equal(46, test.AsFavorable)
    Assert.Equal(0.047, test.PValue)

    // Repeat some permutations from the report.
    let options = FitOptions(Seed = test.Seed)

    for i in 0..99..990 do
        let outcomes = [| for row in test.SourceRows i -> diagnosis[row] |]
        Assert.Equal<double>(outcomes[..7], outcomes[8..])
        Assert.Equal(test.PermutedScores[i], search outcomes options CancellationToken.None)

[<Fact>]
let ``a failed permutation keeps its place`` () =
    let procedure (outcomes: double[]) _ _ = if outcomes[0] = 3. then failwith "Lost." else outcomes[0]

    let test =
        Validation.TestPermutedOutcomes(
            ValidationScore.RSquared,
            [| 1.; 2.; 3. |],
            OutcomeExchange.BetweenRows.Within [ "a"; "a"; "a" ],
            procedure,
            permutations = 6
        )

    Assert.True test.IsExact
    Assert.Equal(6, test.Permutations)
    Assert.Equal<int>([| 2; 2 |], [| for failure in test.Failures -> (test.SourceRows failure.Index)[0] |])
    Assert.All(test.Failures, (fun failure -> Assert.Equal("Lost.", (nonNull failure.Error).Message)))
    Assert.Equal(nan, test.PValue)
    Assert.Equal(4. / 6., test.LowerBound)
    Assert.Equal(1., test.UpperBound)

[<Fact>]
let ``canceling the last search stops the test even if the procedure returns NaN`` () =
    use source = new CancellationTokenSource()
    let mutable calls = 0

    let search (outcomes: double[]) _ (token: CancellationToken) =
        calls <- calls + 1
        Assert.Equal(source.Token, token)

        if outcomes[0] = 2. then
            source.Cancel()
            nan
        else
            outcomes[0]

    let error =
        Assert.Throws<OperationCanceledException>(fun () ->
            Validation.TestPermutedOutcomes(
                ValidationScore.RSquared,
                [| 1.; 2.; 1.; 2. |],
                OutcomeExchange.BetweenGroups [ "a"; "b"; "a"; "b" ],
                search,
                permutations = 2,
                cancellationToken = source.Token
            )
            |> ignore)

    Assert.Equal(2, calls)
    Assert.Equal(source.Token, error.CancellationToken)
