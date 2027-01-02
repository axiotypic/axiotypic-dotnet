// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.IntegrationTests

open System
open Axiotypic.Numerics.Integration
open Xunit

[<Fact>]
let ``sample integrals accept spans and a caller supplied destination`` () =
    let x = ReadOnlySpan<float>([| 0.0; 0.5; 2.0 |])
    let y = ReadOnlySpan<float>([| 0.0; 0.25; 4.0 |])
    let areas = Array.zeroCreate<float> 3
    Integrate.WriteCumulativeSimpson(y, x, Span<float>(areas))
    Assert.Equal(1.0 / 24.0, areas[1], 1e-14)
    Assert.Equal(8.0 / 3.0, Integrate.Simpson(y, x), 1e-14)
    Assert.Equal(Integrate.Simpson(y, x), areas[2])

    let uniform = Array.zeroCreate<float> 3
    Integrate.WriteCumulativeTrapezoid(y, Span<float>(uniform))
    Assert.Equal(Integrate.CumulativeTrapezoid(y), uniform)
    Integrate.WriteCumulativeSimpson(y, destination = Span<float>(uniform), dx = 2.0)
    Assert.Equal(Integrate.CumulativeSimpson(y, 2.0), uniform)
    Integrate.WriteCumulativeTrapezoid(
        y,
        x = ReadOnlySpan<float>([| 2.0; 1.0; 0.0 |]),
        destination = Span<float>(areas)
    )
    Assert.Equal(Integrate.CumulativeTrapezoid(y, [| 2.0; 1.0; 0.0 |]), areas)

[<Fact>]
let ``fixed and adaptive integration accept a function and report estimates`` () =
    let density = Func<float, float>(fun x -> exp (-x))
    let options = IntegrationOptions(AbsoluteTolerance = 1e-12, RelativeTolerance = 1e-12)
    let tail = Integrate.GaussKronrod(density, 0.0, infinity, options)
    Assert.True(tail.Converged)
    Assert.Equal(1.0, tail.Value, 1e-12)
    Assert.InRange(tail.EstimatedAbsoluteError, 0.0, 1.01e-12)
    let finite = Integrate.EstimateGaussLegendre(density, 0.0, 1.0)
    Assert.Equal(1.0 - exp -1.0, finite.Value, 1e-14)
    Assert.Equal(24, finite.Evaluations)

[<Fact>]
let ``breakpoints find a peak that is far from zero`` () =
    let density = Func<float, float>(fun x -> exp (-0.5 * (x - 1000.0) ** 2.0) / sqrt (2.0 * Math.PI))

    let options = IntegrationOptions(Breakpoints = ReadOnlyMemory [| 1000.0 |])
    let result = Integrate.GaussKronrod(density, -infinity, infinity, options)
    Assert.True(result.Converged)
    Assert.Equal(1.0, result.Value, 1e-9)

[<Fact>]
let ``an average over a normal distribution accepts a function and reports an estimate`` () =
    let logistic = Func<float, float>(fun x -> 1.0 / (1.0 + exp -x))
    Assert.Equal(0.5, Integrate.GaussHermite(logistic, mean = 0.0, standardDeviation = 2.0), 1e-15)
    let growth = Integrate.EstimateGaussHermite(Func<float, float>(exp), 1.0, 0.5, order = 12)
    Assert.Equal(exp 1.125, growth.Value, 1e-14)
    Assert.Equal(18, growth.Evaluations)
    Assert.InRange(growth.EstimatedAbsoluteError, 1e-14, 1e-7)
    let mutable mass = 0.0

    for weight in GaussHermiteRule.Create(5).Weights do
        mass <- mass + weight

    Assert.Equal(1.0, mass, 1e-15)
