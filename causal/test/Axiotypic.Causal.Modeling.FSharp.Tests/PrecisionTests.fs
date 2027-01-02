// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Modeling.FSharp.Tests.PrecisionTests

open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Xunit

let private builder = DagBuilder()
let private offered = builder.AddObservedVariable "offered"
let private prior = builder.AddObservedVariable "prior"
let private tutoring = builder.AddObservedVariable "tutoring"
let private score = builder.AddObservedVariable "score"

builder.AddArrow(offered, tutoring)
builder.AddArrow(prior, score)
builder.AddArrow(tutoring, score)
let private question = builder.Build().TotalEffect(tutoring, score)

let private t = Formula.Continuous<int>("tutoring")
let private o = Formula.Continuous<int>("offered")
let private p = Formula.Continuous<int>("prior")

let private students =
    let frame = DataFrame()
    frame.Add(Series.Create([| 0; 0; 1; 1 |], name = "offered"))
    frame.Add(Series.Create([| 0; 1; 0; 1 |], name = "prior"))
    frame.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
    frame.Add(Series.Create([| 0; 1; 1; 0 |], name = "score"))
    frame

let private check (terms: TermSet) =
    question.CheckOutcome(Formula.Gaussian<int>("score").On(Formula.Intercept + terms).Bind(students))

[<Fact>]
let ``The advice names each input that costs precision and each variable that could add it`` () =
    let report = check (Formula.Include(t, o))
    Assert.True report.Passed

    Assert.Equal<(ModelCode * ModelSeverity * string) array>(
        [|
            ModelCode.PrecisionCost, ModelSeverity.Advisory, "offered"
            ModelCode.PrecisionGain, ModelSeverity.Advisory, "prior"
        |],
        [| for finding in report.Diagnostics -> finding.Code, finding.Severity, (Seq.exactlyOne finding.Variables).Id |]
    )

    Assert.Empty (check (Formula.Include(t, p))).Diagnostics

[<Fact>]
let ``A treatment interaction or a Bernoulli outcome gets no advice on precision`` () =
    let interaction = check (Formula.Cross(t, o))
    Assert.Equal(ModelCode.TreatmentInteraction, (Assert.Single interaction.Diagnostics).Code)

    let odds = question.CheckOutcome(Formula.Bernoulli("score").On(Formula.Intercept + t + o).Bind(students))

    Assert.Equal(ModelCode.ConditionalOddsRatio, (Assert.Single odds.Diagnostics).Code)
