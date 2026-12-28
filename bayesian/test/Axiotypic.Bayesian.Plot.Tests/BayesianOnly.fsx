// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "Axiotypic.Bayesian.dll"

open System
open Axiotypic.Bayesian

let model = Model()
let mu = model.Parameter("mu", Normal(0., 1.))
model.Outcome("next", Normal(mu, Expr.FromDouble 1.), 1)
let fit = model.Sample(NutsOptions(717UL, Chains = 2, Warmup = 20, Draws = 10))
let prediction = (model.PredictExpectedResponse fit).Quantities |> Seq.exactlyOne
let trace = fit.Trace prediction
if Seq.length trace.Rows <> 20 then failwith "Expected one prediction per retained transition."

let draws = model.SamplePrior(10, 689UL)
printfn "%s" (draws.Summary().ToString())

for assembly in AppDomain.CurrentDomain.GetAssemblies() do
    let name = assembly.GetName().Name |> nonNull
    for family in [ "Axiotypic.Plot"; "Axiotypic.Drawing"; "Axiotypic.Typography" ] do
        if name.StartsWith(family, StringComparison.Ordinal) then failwith $"The Bayesian program loaded {name}."
