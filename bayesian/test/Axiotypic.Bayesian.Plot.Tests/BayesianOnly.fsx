// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "Axiotypic.Bayesian.dll"

open System
open Axiotypic.Bayesian

let model = Model()
model.Parameter("mu", Normal(0., 1.)) |> ignore
let draws = model.SamplePrior(10, 689UL)
printfn "%s" (draws.Summary().ToString())

for assembly in AppDomain.CurrentDomain.GetAssemblies() do
    let name = assembly.GetName().Name |> nonNull
    for family in [ "Axiotypic.Plot"; "Axiotypic.Drawing"; "Axiotypic.Typography" ] do
        if name.StartsWith(family, StringComparison.Ordinal) then failwith $"The Bayesian program loaded {name}."
