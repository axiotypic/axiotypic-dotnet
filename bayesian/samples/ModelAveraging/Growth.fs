// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Growth

open System
open Axiotypic.Statistics.Bayesian

let private candidate (lowerCap: float option) batches =
    let model = Model()
    let rate = model.Parameter("rate", Uniform(0.75, 1.25))
    let cap = lowerCap |> Option.map (fun low -> model.Parameter("cap", Uniform(low, low + 2.)))

    let height (time: Expr) =
        match cap with
        | Some limit -> Functions.Min(rate * time, limit)
        | None -> rate * time

    let times (values: float array) = Expr.Constant(ReadOnlySpan values)
    let target name (keys: string array) history = ObservationTarget(name, ReadOnlySpan keys, "cm", history)
    model.Observe("early", Normal(height (times [| 1.; 2. |]), 0.35), [| 1.; 2. |])
    model.IdentifyObservations(target "early" [| "week1"; "week2" |] "baseline")

    if batches = 2 then
        model.Observe("late", Normal(height (times [| 3.; 4. |]), 0.35), [| 3.; 3.2 |])
        model.IdentifyObservations(target "late" [| "week3"; "week4" |] "through week 2")

    let future = times [| 5.; 6. |]
    model.Deterministic("potential", rate * future) |> ignore
    model.Outcome("height", Normal(height future, 0.35), 2)
    let history = if batches = 1 then "through week 2" else "through week 4"
    let output name = target name [| "week5"; "week6" |] history
    let name, seed = if cap.IsSome then "capped", 82302UL else "linear", 82301UL
    ModelCandidate(name, 1., model.Compile(), seed, "identity", [| output "height"; output "potential" |])

let linear batches = candidate None batches
let capped batches lowerCap = candidate (Some lowerCap) batches
