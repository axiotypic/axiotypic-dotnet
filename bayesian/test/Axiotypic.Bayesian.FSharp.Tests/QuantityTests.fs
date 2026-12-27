// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.QuantityTests

open System
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Xunit

/// QuantityTests.cs makes the same choices with LINQ, and expects the same names and positions.
[<Fact>]
let ``Seq chooses quantities`` () =
    let school = Dimension("school", [| "A"; "B"; "C" |])

    let model =
        bayes {
            let! mu = parameter "mu" (Normal(0., 1.))
            let! theta = parameterOn "theta" school (Normal(mu, 1.))
            let! shift = parameterOn "shift" (Dimension("item", 2)) (HalfNormal 1.)
            let! _ = deterministic "double" (2. * theta)
            let mean = theta + Functions.Sum shift
            do! observeValues "y" (Normal(mean, 1.)) [| 0.4; -0.7; 0.2 |]
        }
        |> build

    let draws = model.SamplePrior(5, 1UL, TestContext.Current.CancellationToken)
    let named names (quantity: ElementDraws) = List.contains quantity.Variable.Name names
    let chosen = draws.Quantities |> Seq.filter (named [ "mu"; "theta" ]) |> Seq.toList

    Assert.Equal<(string * int) list>(
        [ "mu", 0; "theta[A]", 0; "theta[B]", 1; "theta[C]", 2 ],
        chosen |> List.map (fun quantity -> quantity.Name, quantity.Element)
    )

    let one = draws.Quantities |> Seq.find (fun quantity -> quantity.Name = "theta[B]")
    Assert.Same(draws, one.Source)
    Assert.Equal<double>(draws["theta"].Draws 1, one.Draws())
    let borrowed = Array.zeroCreate 5
    one.ChainValues(0).FlattenTo(Span borrowed)
    Assert.Equal<double>(one.Draws(), borrowed)

    let rest =
        draws.Quantities
        |> Seq.except chosen
        |> Seq.filter (fun quantity -> not quantity.Variable.IsDeterministic)
        |> Seq.map _.Name

    Assert.Equal<string>([ "shift[0]"; "shift[1]" ], rest)

[<Fact>]
let ``A sequence and a variable print the same summary table`` () =
    let model = Model()
    model.Parameter("rate", Beta(1., 1.), Dimension("site", [| "A"; "B" |])) |> ignore
    let draws = model.SamplePrior(50, 13UL, TestContext.Current.CancellationToken)
    let selected = draws.Quantities |> Seq.filter (fun q -> q.Variable.Name = "rate")
    let table: SummaryTable = draws.Summary()
    let printed = sprintf "%O" table
    Assert.StartsWith("90% central interval", printed, StringComparison.Ordinal)
    Assert.Equal(printed, selected.Summary().ToString())
    Assert.Equal(printed, draws["rate"].Summaries(level = 0.9).ToString())
    Assert.Equal("rate[A]", table[0].Name)
    Assert.Equal(2, table.ToDataFrame().Rows.Count)

    let options = SummaryOptions(0.8, SummaryInterval.Shortest)
    let shortest = selected.Summary(options)
    Assert.Equal(draws.Summary(options).ToString(), shortest.ToString())
    Assert.Equal(draws["rate"].Summaries(options).ToString(), shortest.ToString())
    let interval = draws["rate"].ShortestInterval(0.8, 1)
    Assert.Equal(interval.Lower, shortest[1].Lower)
    Assert.Equal(interval.Upper, shortest[1].Upper)

[<Fact>]
let ``Sampler findings point to the quantity and use the pooled ESS limit`` () =
    let model = Model()
    model.Parameter("mu", Normal(0., 1.)) |> ignore
    let fit = model.Sample(NutsOptions(682UL, Chains = 2, Warmup = 50, Draws = 20))
    let check = fit.CheckSampling()
    Assert.False(check.Passed)
    Assert.Empty(check.Unavailable)

    let bulk (result: SamplingCheck) =
        result.Findings |> Seq.find (fun f -> f.Diagnostic = SamplingDiagnostic.BulkEffectiveSampleSize)

    let warning = bulk check
    Assert.Same(fit.Quantities[0], warning.Quantity)
    let summary = fit.Summary()
    Assert.Equal(summary[0].BulkEffectiveSampleSize, warning.Value)
    Assert.Equal(200., warning.Limit)
    Assert.Contains("bulk ESS", sprintf "%O" warning)
    let custom = fit.CheckSampling(SamplingCheckOptions(minEssPerChain = 150))
    Assert.Equal(300., (bulk custom).Limit)
