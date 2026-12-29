// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.ModelCriteriaTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

[<Fact>]
let ``candidate models are ranked against explicit references`` () =
    let a = TableAxis.Create("rollover", [| 0; 1 |])
    let b = TableAxis.Create("ejection", [| 0; 1 |])
    let c = TableAxis.Create("severity", [| "other"; "severe" |])
    let table = CountTable.Create([| a; b; c |], [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |])

    let fit (terms: Generator list) =
        let spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(List.toArray terms), SamplingPlan.FixedBy(a, b))

        match LogLinear.Fit(spec, LogLinearOptions(), TestContext.Current.CancellationToken) with
        | :? TableFitResult.Regular as ok -> ok.Fit
        | _ -> failwith "Expected a regular fit"

    let smallest = fit [ Generator.Of c ]
    let middle = fit [ Generator.Of(b, c) ]
    let largest = fit [ Generator.Of(a, c); Generator.Of(b, c) ]
    let criteria = ModelCriteria.From(middle, smallest, largest, DispersionEstimator.Deviance)

    // The largest model has one residual degree of freedom, so its deviance is the dispersion.
    Assert.Equal(largest.Deviance, criteria.Dispersion, 1e-10)
    Assert.Equal(middle.Deviance / largest.Deviance - 8.0 + 2.0 * 6.0, criteria.Cp, 1e-8)
    Assert.Equal(1.0 - middle.Deviance / smallest.Deviance, criteria.RSquared, 1e-10)
    Assert.Equal(-2.0 * middle.LogLikelihood + 4.0, criteria.Aic, 1e-10)

    let best = [ smallest; middle; largest ] |> List.minBy (fun x -> ModelCriteria.From(x, smallest).Aic)
    Assert.Same(largest, best)
    Assert.True(Double.IsNaN(ModelCriteria.From(middle, smallest).Cp))

    Assert.Throws<ArgumentException>("smallest", (fun () -> ModelCriteria.From(smallest, middle) |> ignore)) |> ignore
