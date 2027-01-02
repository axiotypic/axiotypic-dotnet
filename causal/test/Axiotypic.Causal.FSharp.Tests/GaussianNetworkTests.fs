// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.FSharp.Tests.GaussianNetworkTests

open System
open Axiotypic.Numerics.Conditioning
open Axiotypic.Numerics.LinearAlgebra
open Xunit
open Networks

let private tolerance = 1e-12
let private close (expected: float) (actual: float) = Assert.Equal(expected, actual, tolerance)

let private closeAll (expected: float seq) (actual: float seq) =
    Assert.Equal(Seq.length expected, Seq.length actual)
    Seq.iter2 close expected actual

/// The moments and the regressions of a network, worked out by hand. The errors of X, M and Y are u, v and w. Each has
/// mean zero and variance one. The terms name every earlier variable, with a zero where the graph has no arrow.
let private reference name =
    let moments order mean covariance = { Names = order; Mean = mean; Covariance = array2D covariance }

    match name with
    | "chain" ->
        // X = 1 + u, M = 1 + 2u + v, Y = 5 + 6u + 3v + w
        chain,
        82501,
        moments [| "X"; "M"; "Y" |] [| 1.; 1.; 5. |] [ [ 1.; 2.; 6. ]; [ 2.; 5.; 15. ]; [ 6.; 15.; 46. ] ],
        [ equation "X" 1. []; equation "M" -1. [ ("X", 2.) ]; equation "Y" 2. [ ("X", 0.); ("M", 3.) ] ]
    | "fork" ->
        // M = 1 + v, X = 1 + 2v + u, Y = 5 + 3v + w
        fork,
        82502,
        moments [| "M"; "X"; "Y" |] [| 1.; 1.; 5. |] [ [ 1.; 2.; 3. ]; [ 2.; 5.; 6. ]; [ 3.; 6.; 10. ] ],
        [ equation "M" 1. []; equation "X" -1. [ ("M", 2.) ]; equation "Y" 2. [ ("M", 3.); ("X", 0.) ] ]
    | "collider" ->
        // X = 1 + u, Y = 2 + w, M = 7 + 2u + 3w + v
        collider,
        82503,
        moments [| "X"; "Y"; "M" |] [| 1.; 2.; 7. |] [ [ 1.; 0.; 2. ]; [ 0.; 1.; 3. ]; [ 2.; 3.; 14. ] ],
        [ equation "X" 1. []; equation "Y" 2. [ ("X", 0.) ]; equation "M" -1. [ ("X", 2.); ("Y", 3.) ] ]
    | "cancellation" ->
        // X = 1 + u, M = 1 + 2u + v, Y = -1 + 3v + w. The two effects of u on Y sum to 2 * 3 - 6 = 0.
        cancellation,
        82504,
        moments [| "X"; "M"; "Y" |] [| 1.; 1.; -1. |] [ [ 1.; 2.; 0. ]; [ 2.; 5.; 3. ]; [ 0.; 3.; 10. ] ],
        [ equation "X" 1. []; equation "M" -1. [ ("X", 2.) ]; equation "Y" 2. [ ("X", -6.); ("M", 3.) ] ]
    | _ -> raise (ArgumentOutOfRangeException(nameof name))

[<Theory>]
[<InlineData("chain")>]
[<InlineData("fork")>]
[<InlineData("collider")>]
[<InlineData("cancellation")>]
let ``Sums of the errors give the moments and the regressions give back the equations`` name =
    let network, _, expected, equations = reference name
    let actual = joint network
    Assert.Equal<string>(expected.Names, actual.Names)
    closeAll expected.Mean actual.Mean
    closeAll (Seq.cast<float> expected.Covariance) (Seq.cast<float> actual.Covariance)

    // Start from the hand-worked moments, so an error in the joint calculation cannot cancel here.
    let recovered = expected |> regressions (List.ofArray expected.Names)

    for expected, actual in List.zip equations recovered do
        Assert.Equal(expected.Name, actual.Name)
        close expected.Intercept actual.Intercept
        close expected.Variance actual.Variance
        Assert.Equal<string>(List.map fst expected.Terms, List.map fst actual.Terms)
        closeAll (List.map snd expected.Terms) (List.map snd actual.Terms)

[<Theory>]
[<InlineData("chain", 6., false, 0., true)>]
[<InlineData("fork", 6., false, 0., true)>]
[<InlineData("collider", 0., true, -0.42857142857142855, false)>]
[<InlineData("cancellation", 0., false, -1.2, false)>]
let ``Observing M changes the dependence between X and Y`` name before blocked after blockedByM =
    let network, _, _, _ = reference name
    let joint = joint network
    joint |> covarianceOf "X" "Y" |> close before
    joint |> given "M" 4. |> covarianceOf "X" "Y" |> close after
    Assert.Equal(blocked, separates "X" "Y" [] network)
    Assert.Equal(blockedByM, separates "X" "Y" [ "M" ] network)

// Each row gives the two other variables, in the order of the network: their means, variances and covariance.
[<Theory>]
[<InlineData("chain", "M", 4., 2.2, 14., 0.2, 1., 0.)>]
[<InlineData("chain", "Y", 28., 4., 8.5, 0.21739130434782608, 0.10869565217391304, 0.043478260869565216)>]
[<InlineData("fork", "M", 4., 7., 14., 1., 1., 0.)>]
[<InlineData("fork", "X", 3., 1.8, 7.4, 0.2, 2.8, 0.6)>]
[<InlineData("collider", "M", 21., 3., 5., 0.7142857142857143, 0.35714285714285715, -0.42857142857142855)>]
[<InlineData("cancellation", "M", 4., 2.2, 0.8, 0.2, 8.2, -1.2)>]
[<InlineData("cancellation", "Y", 9., 1., 4., 1., 4.1, 2.)>]
let ``The library gives the hand-worked answer after one observation``
    (name, observed, value, firstMean, secondMean, firstVariance, secondVariance, covariance)
    =
    let _, _, joint, _ = reference name

    for updated in [ joint |> observe [ observed, value ]; joint |> given observed value ] do
        Assert.Equal<string>(joint.Names |> Array.except [ observed ], updated.Names)
        closeAll [ firstMean; secondMean ] updated.Mean
        closeAll [ firstVariance; covariance; covariance; secondVariance ] (Seq.cast<float> updated.Covariance)

[<Fact>]
let ``The equation of the common effect gives the same answer as the joint covariance`` () =
    // M = 2X + 3Y - 1 + v has the form y = Hx + b + e. X and Y start independent, with variance one.
    let prior = NumericMatrix(array2D [ [ 1.; 0. ]; [ 0.; 1. ] ]).AsReadOnlyTensorSpan()
    let slopes = NumericMatrix(array2D [ [ 2.; 3. ] ]).AsReadOnlyTensorSpan()
    let error = NumericMatrix(array2D [ [ 1. ] ]).AsReadOnlyTensorSpan()
    let mean = ReadOnlySpan [| 1.; 2. |]
    let offset = ReadOnlySpan [| -1. |]
    let result = GaussianConditioning.Linear(mean, &prior, &slopes, offset, &error, ReadOnlySpan [| 21. |])
    let expected = joint collider |> observe [ "M", 21. ]
    closeAll expected.Mean (result.Mean.ToArray())
    closeAll (Seq.cast<float> expected.Covariance) (Matrix.Create(result.Covariance).ToArray() |> Seq.cast<float>)

[<Fact>]
let ``The order of two observations does not matter`` () =
    let joint = joint collider

    for known in
        [
            joint |> observe [ "M", 21.; "X", 1. ]
            joint |> observe [ "X", 1.; "M", 21. ]
            joint |> observe [ "M", 21. ] |> observe [ "X", 1. ]
            joint |> observe [ "X", 1. ] |> observe [ "M", 21. ]
        ] do
        closeAll [ 6.2 ] known.Mean
        known |> covarianceOf "Y" "Y" |> close 0.1

// The errors of X, M and Y are 1, -2 and 3. The regressions multiply their densities, whatever the network.
[<Theory>]
[<InlineData("chain", 2., 1., 8.)>]
[<InlineData("fork", -1., -2., 2.)>]
[<InlineData("collider", 2., 5., 16.)>]
[<InlineData("cancellation", 2., 1., -4.)>]
let ``The joint density is the product of the regression densities`` name first second third =
    let _, _, joint, _ = reference name
    let covariance = NumericMatrix(joint.Covariance).AsReadOnlyTensorSpan()
    let values: float array = [| first; second; third |]
    let result = GaussianConditioning.Joint(joint.Mean, &covariance, &covariance, joint.Mean, &covariance, values)
    close (-(3. * log (2. * Math.PI) + 1. + 4. + 9.) / 2.) result.LogDensity
    closeAll values (result.Mean.ToArray())

[<Fact>]
let ``Observing X in the fork informs about Y but setting it does not`` () =
    let observed = joint fork |> given "X" 3.
    observed |> meanOf "Y" |> close 7.4
    observed |> covarianceOf "Y" "Y" |> close 2.8

    let changed = fork |> set "X" 3.
    let dag, variables = graph changed
    Assert.Empty(dag.Parents variables["X"])
    joint changed |> meanOf "X" |> close 3.
    joint changed |> covarianceOf "X" "X" |> close 0.
    joint changed |> meanOf "Y" |> close 5.
    joint changed |> covarianceOf "Y" "Y" |> close 10.

[<Fact>]
let ``After setting X we can still observe M but cannot observe X again`` () =
    // X stays at 3. Given M = 4, Y = 3 × 4 + 2 + w.
    let changed = fork |> set "X" 3. |> joint
    let observed = changed |> given "M" 4.
    Assert.Equal<string>([| "X"; "Y" |], observed.Names)
    closeAll [ 3.; 14. ] observed.Mean
    closeAll [ 0.; 0.; 0.; 1. ] (Seq.cast<float> observed.Covariance)
    Assert.Throws<InvalidOperationException>(fun () -> changed |> given "X" 3. |> ignore) |> ignore

[<Fact>]
let ``A fixed variable has no standardized error`` () =
    let changed = fork |> set "X" 3.
    let draws = draw 2 82502 changed
    Assert.Throws<InvalidOperationException>(fun () -> joint changed |> largestErrors draws |> ignore) |> ignore

[<Theory>]
[<InlineData(0)>]
[<InlineData(1)>]
let ``Sample covariance needs at least two draws`` count =
    let draws = draw count 82502 fork
    Assert.Throws<ArgumentException>("draws", fun () -> joint fork |> largestErrors draws |> ignore) |> ignore

[<Fact>]
let ``An intervention must name an existing variable`` () =
    Assert.Throws<ArgumentException>("name", fun () -> fork |> set "x" 3. |> ignore) |> ignore

[<Fact>]
let ``Observing and setting the start of the chain agree`` () =
    // X has no arrow to remove. Y = 3(2 * 3 - 1) + 2 + 3v + w.
    for joint in [ joint chain |> given "X" 3.; chain |> set "X" 3. |> joint ] do
        joint |> meanOf "Y" |> close 17.
        joint |> covarianceOf "Y" "Y" |> close 10.

[<Fact>]
let ``Evidence about a common effect updates both causes`` () =
    // M = 21 is 14 above its mean, equal to its variance. With X = 1 as well, the rest is 3Y + v = 20.
    let observed = joint collider |> given "M" 21.
    closeAll [ 3.; 5. ] observed.Mean
    closeAll [ 5. / 7.; -3. / 7.; -3. / 7.; 5. / 14. ] (Seq.cast<float> observed.Covariance)
    let known = observed |> given "X" 1.
    closeAll [ 6.2 ] known.Mean
    known |> covarianceOf "Y" "Y" |> close 0.1

[<Fact>]
let ``The same joint distribution can hide a different effect`` () =
    let reordered = joint fork |> regressions [ "X"; "M"; "Y" ]
    closeAll [ 1.; 0.6; 2. ] (reordered |> List.map _.Intercept)
    closeAll [ 5.; 0.2; 1. ] (reordered |> List.map _.Variance)
    closeAll [ 0.4; 0.; 3. ] (reordered |> List.collect _.Terms |> List.map snd)
    reordered |> set "X" 3. |> joint |> meanOf "Y" |> close 7.4
    fork |> set "X" 3. |> joint |> meanOf "Y" |> close 5.

[<Fact>]
let ``Unequal error variances enter the covariances and come back`` () =
    let network = List.map2 (fun variance equation -> { equation with Variance = variance }) [ 4.; 9.; 16. ] chain
    let joint = joint network
    closeAll [ 4.; 8.; 24.; 8.; 25.; 75.; 24.; 75.; 241. ] (Seq.cast<float> joint.Covariance)
    closeAll [ 4.; 9.; 16. ] (joint |> regressions [ "X"; "M"; "Y" ] |> List.map _.Variance)

[<Fact>]
let ``An equation cannot use a later variable`` () =
    let reversed = [ equation "Y" 0. [ "X", 1. ]; equation "X" 0. [] ]
    Assert.Throws<ArgumentException>("equations", fun () -> joint reversed |> ignore) |> ignore
    Assert.Throws<ArgumentException>("equations", fun () -> draw 1 82501 reversed |> ignore) |> ignore

[<Theory; Trait("Tier", "Slow")>]
[<InlineData("chain")>]
[<InlineData("fork")>]
[<InlineData("collider")>]
[<InlineData("cancellation")>]
let ``Ancestral draws match the hand-worked moments and replay`` name =
    let network, seed, expected, _ = reference name
    let draws = draw 262_144 seed network
    let struct (mean, covariance) = largestErrors draws expected
    Assert.True(mean < 0.02, $"Seed {seed} gave a mean error of {mean}.")
    Assert.True(covariance < 0.02, $"Seed {seed} gave a covariance error of {covariance}.")
    Assert.True((draws = draw 262_144 seed network), $"Seed {seed} did not replay.")
