// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ZeroSumEffectsTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private readings = [| 2.1; 3.4; 2.9; 1.8; 3.9; 3.2 |]

let private regions () =
    let region = [| "North"; "South"; "East"; "North"; "South"; "East" |]
    GroupIndex.Create(Series.Create(region, name = "region"), levels = [| "North"; "South"; "East" |])

[<Fact>]
let ``The step in the guide gives the model of the core`` () =
    let regions = regions ()
    let next = regions.Map(ReadOnlySpan [| "East"; "North" |])
    let model =
        bayes {
            let! average = parameter "average" (normal 0. 5.)
            let! scale = parameter "scale" (halfNormal 1.)
            let! effect = zeroSumEffects "region" (Dimension.ForGroups regions) scale
            do! observeValues "y" (normal (average + effect[regions]) 0.5) readings
            do! outcomeValues "next" (normal (average + effect[next]) 0.5) 2
        }
        |> build

    let reference = Model()
    let average = reference.Parameter("average", Normal(0., 5.))
    let scale = reference.Parameter("scale", HalfNormal 1.)
    let effect = reference.ZeroSumEffects("region", scale, Dimension.ForGroups regions)
    let mean = average + effect[regions]
    reference.Observe("y", Normal(mean, 0.5), readings)
    let position = [| 2.5; log 0.8; 0.6; -1.1 |]
    Assert.Equal<float * float array>(evaluate reference position, evaluate model position)
    let fit = model.Sample(NutsOptions(3UL, Chains = 2, Warmup = 50, Draws = 50))
    let expected = Array.map2 (+) (fit["average"].Draws()) (fit["region"].Draws 2)
    let predicted = model.PredictExpectedResponse(fit).["next"].Draws 0
    Assert.All(predicted, fun value i -> Assert.Equal(expected[i], value, 12))

[<Fact>]
let ``The scale can be a number, a parameter or a calculation`` () =
    let dimension = Dimension("wave", [| "first"; "second"; "third" |])
    let factor = sqrt (3. / 2.)
    let model =
        bayes {
            let! sd = parameter "sd" (halfNormal 1.)
            let! _ = zeroSumEffects "number" dimension 2.
            let! _ = zeroSumEffects "parameter" dimension sd
            let! _ = scope "survey" (zeroSumEffects "calculation" dimension (sd * factor))
            return ()
        }
        |> build
    let draws = model.SamplePrior(50, 9UL)
    for draw in 0 .. draws.Draws - 1 do
        let values = draws.GetDraw(0, draw)
        for name, scale in [ "number", 2.; "parameter", values["sd"]; "survey.calculation", factor * values["sd"] ] do
            // The last effect is minus the sum of the sampled values over the square root of the number of groups.
            let last = -scale * (values[name + ".z", 0] + values[name + ".z", 1]) / sqrt 3.
            Assert.Equal(last, values[name, 2], 12)
            Assert.Equal(0., values[name, 0] + values[name, 1] + values[name, 2], 12)
    Assert.Equal("survey.calculation[third]", draws["survey.calculation"].Summary(2).Name)

[<Fact>]
let ``The second step in the guide samples values on the scale of the effects`` () =
    let regions = regions ()
    let program coordinates =
        bayes {
            let! average = parameter "average" (normal 0. 5.)
            let! scale = parameter "scale" (halfNormal 1.)
            let! effect = zeroSumEffectsWith "region" (Dimension.ForGroups regions) scale coordinates
            do! observeValues "y" (normal (average + effect[regions]) 0.5) readings
        }
        |> build
    let reference coordinates =
        let model = Model()
        let average = model.Parameter("average", Normal(0., 5.))
        let scale = model.Parameter("scale", HalfNormal 1.)
        let effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups regions, coordinates)
        let mean = average + effect[regions]
        model.Observe("y", Normal(mean, 0.5), readings)
        model
    let position = [| 2.5; log 0.8; 0.6; -1.1 |]
    for coordinates, sampled in
        [ ZeroSumCoordinates.StandardNormal, "region.z"; ZeroSumCoordinates.EffectScale, "region.contrast" ] do
        let model = program coordinates
        Assert.Equal<float * float array>(evaluate (reference coordinates) position, evaluate model position)
        Assert.Equal(sampled, model.Compile().Parameters[2].Name)

    // The scale can be a number or a calculation here too.
    let draws =
        bayes {
            let! sd = parameter "sd" (halfNormal 1.)
            let! _ = zeroSumEffectsWith "number" (Dimension("wave", 3)) 2. ZeroSumCoordinates.EffectScale
            let! _ =
                scope
                    "survey"
                    (zeroSumEffectsWith "calculation" (Dimension("wave", 3)) (2. * sd) ZeroSumCoordinates.EffectScale)
            return ()
        }
        |> build
        |> fun model -> model.SamplePrior(5, 9UL)
    for draw in 0 .. draws.Draws - 1 do
        let values = draws.GetDraw(0, draw)
        for name in [ "number"; "survey.calculation" ] do
            // The last effect is minus the sum of the sampled values over the square root of the number of groups.
            let last = -(values[name + ".contrast", 0] + values[name + ".contrast", 1]) / sqrt 3.
            Assert.Equal(last, values[name, 2], 12)

[<Fact>]
let ``The step refuses one group and a scale that is not positive`` () =
    let declare (dimension: Dimension) (scale: float) () =
        bayes {
            let! _ = zeroSumEffects "wave" dimension scale
            return ()
        }
        |> build
        |> ignore
    Assert.Throws<ArgumentException>("dimension", declare (Dimension("wave", 1)) 1.) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("scale", declare (Dimension("wave", 2)) 0.) |> ignore
