#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "BuildSimulations.fs"

#I "../bin"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.Modeling.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Simulations.dll"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Samples.Simulations
open Axiotypic.Statistics.Modeling

let rate successes trials ignoreData omitJacobian =
    let model = Model()

    let p =
        if omitJacobian then
            // Broken control. The logit needs an extra log p + log (1 - p).
            let z = model.FreeParameter("logit")
            let p = model.Deterministic("p", Functions.Logistic(z))
            model.AddLogDensity(Functions.LogLogistic(z) + 5.0 * Functions.LogLogistic(-z))
            p
        else
            model.Parameter("p", Beta(2.0, 6.0))

    if not ignoreData then
        let counts = Response.Binomial(ReadOnlySpan<int>([| successes |]), ReadOnlySpan<int>([| trials |]))
        model.Observe("successes", Binomial(p), counts)

    model

let tutoring (successes: int[]) (trials: int[]) flexible =
    let model = Model()
    let coefficient name = model.Parameter(name, Normal(0.0, 2.0))
    let intercept = coefficient "intercept"
    let slope = coefficient "slope"
    let treatment = coefficient "treatment"
    let interaction = coefficient "interaction"
    let zero = Expr.Constant(0.0)
    let bend = if flexible then coefficient "bend" else zero

    let rates =
        Array.init 6 (fun i ->
            let x = float (i / 2 - 1)
            let baseline = intercept + slope * x + (if x = 0.0 then bend else zero)
            Functions.Logistic(baseline + (treatment + interaction * x) * float (i % 2)))

    let q = model.Deterministic("q", Functions.Concat(rates))
    let gain = ((rates[1] - rates[0]) + (rates[3] - rates[2]) + (rates[5] - rates[4])) / 3.0
    model.Deterministic("gain", gain) |> ignore
    let counts = Response.Binomial(ReadOnlySpan<int>(successes), ReadOnlySpan<int>(trials))
    model.Observe("passed", Binomial(q), counts)
    model

let status =
    use page = new ConsoleContentWriter(Console.Out)
    SimulationExample.Print(
        page,
        fsi.CommandLineArgs[1..],
        Func<int, int, bool, bool, Model>(rate),
        Func<int[], int[], bool, Model>(tutoring)
    )

if status <> 0 then exit status
