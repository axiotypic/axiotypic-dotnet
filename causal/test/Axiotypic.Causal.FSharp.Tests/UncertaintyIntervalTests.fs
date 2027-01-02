// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.FSharp.Tests.UncertaintyIntervalTests

open System
open Axiotypic.Causal
open Xunit

let private labels = EffectLabels(Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All students")

[<Fact>]
let ``A row returns its labels and the kind, level and limits of its interval`` () =
    let interval = UncertaintyInterval.Confidence(level = 0.95, lower = 0.08, upper = 0.22)

    let row = EffectRow(EffectMeasure.ProbabilityDifference, 0.15, labels, interval)

    Assert.Equal("tutoring = 1", row.Treated)
    Assert.Equal("tutoring = 0", row.Control)
    Assert.Equal("All students", row.Target)

    match row.Uncertainty with
    | null -> Assert.Fail "The row must keep its interval."
    | saved ->
        Assert.Equal(EffectInterval.Confidence, saved.Kind)
        Assert.Equal(Nullable 0.95, saved.Level)
        Assert.Equal(0.08, saved.Lower)
        Assert.Equal(0.22, saved.Upper)

[<Fact>]
let ``A point estimate has no interval and an earlier call has no level`` () =
    Assert.Null(EffectRow(EffectMeasure.MeanDifference, 1., labels).Uncertainty)

    let earlier =
        EffectRow(
            EffectMeasure.MeanDifference,
            1.,
            "A",
            "B",
            "All students",
            EffectInterval.Credible,
            lower = Nullable 0.,
            upper = Nullable 2.
        )

    let interval = nonNull earlier.Uncertainty
    Assert.False interval.Level.HasValue
    Assert.Equal(UncertaintyInterval.WithUnknownLevel(EffectInterval.Credible, lower = 0., upper = 2.), interval)

[<Fact>]
let ``An invalid level or limit names the argument`` () =
    let level =
        Assert.Throws<ArgumentOutOfRangeException>(fun () ->
            UncertaintyInterval.Credible(level = 95., lower = 0., upper = 1.) |> ignore)

    Assert.Equal("level", level.ParamName)

    let upper =
        Assert.Throws<ArgumentException>(fun () ->
            UncertaintyInterval.Confidence(level = 0.95, lower = 1., upper = 0.) |> ignore)

    Assert.Equal("upper", upper.ParamName)
