// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.WelchTestTests

open System
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

[<Fact>]
let ``Welch's test takes arrays, lists and series`` () =
    let a, b, c = [| 6.; 8.; 4.; 5.; 3.; 4. |], [| 8.; 12.; 9.; 11.; 6.; 8. |], [| 13.; 9.; 11.; 8.; 7.; 12. |]
    let test = WelchTest.IndependentSamples [| a; b; c |]
    Assert.Equal(9.93905024, test.Statistic, 1e-8)
    Assert.Equal(2, test.NumeratorDegreesOfFreedom)
    Assert.Equal(9.85061315, test.DenominatorDegreesOfFreedom, 1e-8)
    Assert.Equal(0.00433777605, test.PValue, 1e-11)
    Assert.Equal(test, WelchTest.IndependentSamples [ a; b; c ])

    let columns: IReadOnlySeries<float> list = [ Series.Create a; Series.Create b; Series.Create c ]
    Assert.Equal(test, WelchTest.IndependentSamples columns)

[<Fact>]
let ``Welch's test refuses a sample without spread and a missing value`` () =
    let refuses (samples: float array array) =
        Assert.Throws<NumericsArgumentException>(fun () -> WelchTest.IndependentSamples samples |> ignore) |> ignore

    refuses [| [| 1.; 2. |]; [| 3.; 3. |] |]
    refuses [| [| 1.; 2. |]; [| 3.; nan |] |]

// The guide shows this calculation.
let private levene (samples: float array array) =
    let distances =
        samples
        |> Array.collect (fun sample ->
            let median = Stats.Median<float>(ReadOnlySpan sample)
            sample |> Array.map (fun value -> abs (value - median)))

    let indexes = samples |> Array.mapi (fun i sample -> Array.replicate sample.Length i) |> Array.concat
    let distance = Series.Create(distances, name = "distance")
    let group = Series.Create(indexes, name = "sample")
    let groups = Categorical(group, levels = [| 0 .. samples.Length - 1 |])
    let fit = GeneralizedLinearModel.FitGaussian(Gaussian(distance).On(Intercept + groups)).GetFitOrThrow()
    fit.OverallTest.Value

[<Fact>]
let ``The regression in the guide gives Levene's test`` () =
    let two = levene [| [| 1.; 2.; 3.; 4.; 5. |]; [| 2.; 4.; 6.; 8.; 10. |] |]
    Assert.Equal(72. / 35., two.Statistic, 1e-12)
    Assert.Equal((1, 8), (two.NumeratorDegreesOfFreedom, two.DenominatorDegreesOfFreedom))
    Assert.Equal(0.189403661, two.PValue, 1e-9)

    let three =
        levene [| [| 6.; 8.; 4.; 5.; 3.; 4. |]; [| 8.; 12.; 9.; 11.; 6.; 8. |]; [| 13.; 9.; 11.; 8.; 7.; 12. |] |]

    Assert.Equal(30. / 59., three.Statistic, 1e-12)
    Assert.Equal((2, 15), (three.NumeratorDegreesOfFreedom, three.DenominatorDegreesOfFreedom))
    Assert.Equal(0.611414827, three.PValue, 1e-9)
