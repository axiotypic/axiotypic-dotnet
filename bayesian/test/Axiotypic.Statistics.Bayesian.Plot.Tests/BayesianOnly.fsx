// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "Axiotypic.Statistics.Bayesian.dll"

open System
open Axiotypic.Statistics.Bayesian

let model = Model()
let mu = model.Parameter("mu", Normal(0., 1.))
model.Outcome("next", Normal(mu, Expr.FromDouble 1.), 1)
let fit = model.Sample(NutsOptions(717UL, Chains = 2, Warmup = 20, Draws = 10))
let prediction = (model.PredictExpectedResponse fit).Quantities |> Seq.exactlyOne
let trace = fit.Trace prediction
if Seq.length trace.Rows <> 20 then failwith "Expected one prediction per retained transition."

let draws = model.SamplePrior(10, 689UL)
printfn "%s" (draws.Summary().ToString())

// Keyed paired contributions must remain usable without the optional figure adapter.
let target = ObservationTarget("y", ReadOnlySpan [| "a"; "b" |], "measurement", "known age")
let score noise =
    let fitModel = Model()
    let mean = fitModel.Parameter("mu", Normal(0., 1.))
    fitModel.Observe("y", Normal(mean, Expr.FromDouble noise), [| 1.; 2. |])
    fitModel.IdentifyObservations target
    let fit = fitModel.Sample(NutsOptions(716UL, Chains = 2, Warmup = 50, Draws = 50))
    fitModel.LogLikelihood(fit, "y").Loo()

let comparison = ModelComparison.Compare(score 1., score 2.)
let rows = comparison.ByUnit<float>(readOnlyDict [ "b", 5.; "a", 5. ])
if rows.Count <> 2 then failwith "Lost a tied observation."
printfn "%d paired rows" rows.Count

for assembly in AppDomain.CurrentDomain.GetAssemblies() do
    let name = assembly.GetName().Name |> nonNull
    for family in [ "Axiotypic.Plot"; "Axiotypic.Drawing"; "Axiotypic.Typography" ] do
        if name.StartsWith(family, StringComparison.Ordinal) then failwith $"The Bayesian program loaded {name}."
