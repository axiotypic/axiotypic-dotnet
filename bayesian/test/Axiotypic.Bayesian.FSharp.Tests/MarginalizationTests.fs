// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.MarginalizationTests

open System
open System.IO
open System.Numerics.Tensors
open System.Text.Json
open Axiotypic.Modeling
open Axiotypic.Bayesian
open type Axiotypic.Bayesian.Functions
open Xunit

let changeYear (observed: int array) (earlier: int array) =
    let model = Model()
    let before = model.Parameter("before", Exponential(1.))
    let after = model.Parameter("after", Exponential(1.))
    let counts = Response.Poisson(ReadOnlySpan<int> observed)
    let early = Poisson(before).LogProbabilities(counts)
    let late = Poisson(after).LogProbabilities(counts)
    let changes = CumulativeSum(Concat(Expr.FromDouble 0., early - late))
    let joint = Sum late + Gather(changes, ReadOnlySpan earlier) - log (float earlier.Length)
    let total = LogSumExp joint
    model.AddLogDensity(total)
    model.Deterministic("year", Exp(joint - total)) |> ignore
    model

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``The coal mining rate changes in a single year`` () =
    let path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "coal.json")
    let data = JsonElement.Parse(File.ReadAllText(path))
    let start = data.GetProperty("firstYear").GetInt32()
    let observed = ResizeArray<int>()
    let earlier =
        [|
            for row in data.GetProperty("counts").EnumerateArray() do
                yield observed.Count
                if row.ValueKind <> JsonValueKind.Null then observed.Add(row.GetInt32())
        |]

    let model = changeYear (observed.ToArray()) earlier
    let fit = model.Sample(NutsOptions(279UL))
    let probability = fit["year"].Summaries() |> Seq.map _.Mean |> Seq.toArray
    let mean = probability |> Array.mapi (fun i p -> p * float (start + i)) |> Array.sum
    Assert.Equal(111, probability.Length)
    Assert.Equal(1., Array.sum probability, 1e-12)
    // The C# test integrates out both rates for each candidate year.
    Assert.Equal(1890.78409869266, mean, 0.18)
    Assert.Equal(3.08704231614, fit["before"].Summary().Mean, 0.05)
    Assert.Equal(0.93173276005, fit["after"].Summary().Mean, 0.025)

let instruments (readings: float array) =
    let model = Model()
    let p = model.Parameter("p", Beta(1., 1.))
    let precise = Log p + Normal(0., 1.).LogDensities(readings)
    let coarse = Log(1. - p) + Normal(0., 5.).LogDensities(readings)
    let rows = LogAddExp(precise, coarse)
    model.AddLogDensity(Sum rows)
    model.Deterministic("precise", Exp(precise - rows)) |> ignore
    model

[<Fact>]
let ``Each reading has its own posterior probability of coming from the precise instrument`` () =
    let readings = [| 0.1; -0.2; 4. |]
    let model = instruments readings
    let fit = model.Sample(NutsOptions(279UL, Chains = 2, Draws = 300))
    let probability = fit["precise"].Summaries() |> Seq.map _.Mean |> Seq.toArray
    let weights = fit.Weights()
    let p = fit["p"].Draws()
    readings
    |> Array.iteri (fun i x ->
        let ratio = exp (x * x / 2. - x * x / 50.) / 5.
        let expected = Array.map2 (fun w q -> w * q / (q + (1. - q) * ratio)) weights p |> Array.sum
        Assert.Equal(expected, probability[i], 1e-12))

[<Fact>]
let ``The other observation types also return one term per row`` () =
    let values = ReadOnlySpan [| 1m; 2m |]
    let ranges = ReadOnlySpan [| CountRange 0; CountRange(1, 2) |]
    let trials = Response.Binomial(ReadOnlySpan<int>([| 1; 2 |]), 3)
    let counts = Response.Multinomial(ReadOnlySpan<int array>([| [| 1; 2 |]; [| 0; 0 |] |]))
    let shapes = [| 1.; 2. |] |> Array.map DistributionInput.FromDouble
    let loadings = [| [| Expr.FromDouble 1. |]; [| Expr.FromDouble 2. |] |]
    let joint = MultivariateNormal.FromFactors(Expr.FromDouble 0., ReadOnlySpan loadings, Expr.FromDouble 1.)
    let matrix = ReadOnlyTensorSpan<float>([| 1.; nan; 0.; -1. |], ReadOnlySpan [| 2n; 2n |])
    Assert.Equal(2, Normal(0., 1.).LogDensities(values).Length)
    Assert.Equal(2, Poisson(1.).LogProbabilities(ranges).Length)
    Assert.Equal(2, Binomial(0.5).LogProbabilities(trials).Length)
    Assert.Equal(2, DirichletMultinomial(shapes).LogProbabilities(counts).Length)
    Assert.Equal(2, joint.LogDensities(matrix).Length)
