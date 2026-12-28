// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.MonteCarloPrecisionTests

open System
open System.IO
open System.Text.Json
open Axiotypic.Bayesian
open Xunit

let private variable (item: JsonElement) =
    let chains = item.GetProperty("chains")
    let draws = VariableDraws(chains.GetArrayLength(), chains[0].GetArrayLength(), "x", 1, null, null, false)

    for c in 0 .. draws.Chains - 1 do
        let row = chains[c]
        for d in 0 .. draws.DrawsPerChain - 1 do
            let value = row[d].GetDouble() / 10000.0
            draws.Store(c, d, ReadOnlySpan<float>([| value |]), ParameterTransform.Identity)

    draws

[<Fact>]
let ``Fixed chains match ArviZ`` () =
    let path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "precision.json")
    use document = JsonDocument.Parse(File.ReadAllText path)

    for item in document.RootElement.GetProperty("cases").EnumerateArray() do
        let x = variable item

        let check (name: string) (actual: MonteCarloPrecision) =
            let expected = item.GetProperty(name)
            Assert.False(actual.Failure.HasValue)
            Assert.Equal(expected[0].GetDouble(), actual.Estimate, 1e-12)
            let size = expected[1].GetDouble()
            Assert.Equal(size, actual.EffectiveSampleSize, 1e-10 * size)
            Assert.Equal(expected[2].GetDouble(), actual.MonteCarloStandardError, 1e-12)
            Assert.True(actual.MeetsTolerance(actual.MonteCarloStandardError))

        check "aboveHalf" (x.ProbabilityPrecision(fun draw -> draw > 0.5))
        check "lower" (x.QuantilePrecision 0.1)
        check "median" (x.QuantilePrecision 0.5)
        check "upper" (x.QuantilePrecision 0.9)
        check "sd" (x.StandardDeviationPrecision())

        let missing = x.ProbabilityPrecision(fun _ -> false)
        Assert.Equal(Nullable PrecisionFailure.InsufficientEvents, missing.Failure)
        Assert.False(missing.MeetsTolerance 1.0)
