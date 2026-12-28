// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The examples of docs/bayesian-fsharp-api.md, in the same order. They must compile against the packages, so change
/// them here when the guide changes.
module SchoolModel

open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let readings (observed: float array) =
    bayes {
        let! mu = parameter "mu" (Normal(0., 2.))
        let! sd = parameter "sd" (HalfNormal 1.)
        do! observeValues "reading" (Normal(mu, sd)) observed
    }

let simple = readings [| 0.1; -0.2; 0.4 |] |> build

let age10 = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age10")
let levels = CategorySet<string>([| "C"; "A"; "B" |])

let school = Series.Create([| "B"; "A"; "C"; "B"; "C"; "A" |], name = "school", categories = levels)

let successes = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
let trials = Series.Create(Array.create 6 10, name = "trials")

let spec = Binomial(successes, trials).On(Intercept + Effect age10, Link.Logit)
let schools = GroupIndex.Create(school)
let x = designColumn spec.Design spec.Design.Schema.Columns[1]

type VaryingEffect = { Scale: Expr; ByGroup: Expr; ByRow: Expr }

let varyingAtScale groups (scale: Expr) =
    bayes {
        let! z = parameterBy "z" groups (Normal(0., 1.))
        let! effect = deterministic "effect" (scale * z)

        return { Scale = scale; ByGroup = effect; ByRow = byRow groups effect }
    }

let varying groups (priorScale: float) =
    bayes {
        let! scale = parameter "scale" (HalfNormal priorScale)
        return! varyingAtScale groups scale
    }

let schoolEffects groups (age: Expr) =
    bayes {
        let! a = scope "intercept" (varying groups 1.)
        let! b = scope "slope" (varying groups 0.5)
        return a.ByRow + age * b.ByRow
    }

let hierarchical =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! delta = scope "school" (schoolEffects schools x)
        do! observeWithEffects "successes" spec beta delta
    }

let model = build hierarchical

let pairedEffects groups =
    bayes {
        let! scale = parameter "scale" (HalfNormal 1.)
        let part = varyingAtScale groups scale
        let! first = scope "first" part
        let! second = scope "second" part
        return first, second
    }

let twoFactors firstIndex secondIndex =
    bayes {
        let! first = scope "first" (varying firstIndex 1.)
        let! second = scope "second" (varying secondIndex 1.)
        return first.ByRow + second.ByRow
    }

let centered groups (priorScale: float) =
    bayes {
        let! scale = parameter "scale" (HalfNormal priorScale)
        let! effect = parameterBy "effect" groups (Normal(0., scale))

        return { Scale = scale; ByGroup = effect; ByRow = byRow groups effect }
    }

let recordIf enabled name value =
    bayes {
        if enabled then
            let! _ = deterministic name value
            return ()

        return value
    }
