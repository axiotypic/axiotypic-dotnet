// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.DistributionFitTests

open System
open Axiotypic.Numerics
open Axiotypic.Statistics.Distributions
open Xunit

[<Fact>]
let ``maximum likelihood fits a normal, an exponential and a Poisson distribution`` () =
    let values = [| 1.; 2.; 3. |]

    let normal = NormalDistribution.Fit values
    Assert.Equal(DistributionFitStatus.Success, normal.Status)
    Assert.Equal(3, normal.Count)
    Assert.Equal(2., normal.Distribution.Mean)
    Assert.Equal(2. / 3., normal.Distribution.Variance, 1e-15)
    Assert.Equal(values |> Array.sumBy normal.Distribution.LogDensity, normal.LogLikelihood, 1e-13)

    let waits = ExponentialDistribution.Fit values
    Assert.Equal(0.5, waits.Distribution.Rate)
    Assert.Equal(-3. * log 2. - 3., waits.LogLikelihood, 1e-14)

    let counts = PoissonDistribution.Fit(ReadOnlySpan [| 1; 2; 3 |])
    Assert.Equal(2., counts.Distribution.Mean)
    Assert.Equal(log (16. / 3.) - 6., counts.LogLikelihood, 1e-14)

    // Whole numbers stored as floats give the same fit.
    let stored = PoissonDistribution.Fit values
    Assert.Equal(counts.LogLikelihood, stored.LogLikelihood)

[<Fact>]
let ``a fit says why there is no distribution`` () =
    Assert.Equal(DistributionFitStatus.NoMaximum, NormalDistribution.Fit(ReadOnlySpan [| 4.; 4. |]).Status)
    Assert.Equal(DistributionFitStatus.OutsideSupport, ExponentialDistribution.Fit(ReadOnlySpan [| 2.; -1. |]).Status)
    Assert.Equal(DistributionFitStatus.OutsideSupport, PoissonDistribution.Fit(ReadOnlySpan [| 2.; 0.5 |]).Status)

    let failed = ExponentialDistribution.Fit(ReadOnlySpan [| 0.; 0. |])
    Assert.False failed.Succeeded
    Assert.Throws<InvalidOperationException>(fun () -> failed.Distribution |> ignore) |> ignore
    Assert.Throws<InvalidOperationException>(fun () -> failed.LogLikelihood |> ignore) |> ignore

    let none = PoissonDistribution.Fit(ReadOnlySpan [| 0; 0; 0 |])
    Assert.Equal(DistributionFitStatus.Boundary, none.Status)
    Assert.True none.Succeeded
    Assert.Equal(0., none.Distribution.Mean)

[<Fact>]
let ``a sample must have values, and they must be finite`` () =
    let empty: float array = [||]
    Assert.Throws<EmptySequenceException>(fun () -> NormalDistribution.Fit empty |> ignore) |> ignore
    Assert.Throws<NumericsArgumentException>(fun () -> NormalDistribution.Fit(ReadOnlySpan [| 1.; nan |]) |> ignore)
    |> ignore
