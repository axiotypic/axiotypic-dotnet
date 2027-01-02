// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ModelProgramTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let private options = NutsOptions(53UL, Chains = 2, Warmup = 100, Draws = 50)
let private sites = [ "north", [| 1.; 2. |]; "south", [| -1.; 0.5 |]; "east", [| 3. |] ]

// The parameters, in the order of the declarations.
let private names (model: Model) = [ for parameter in model.Compile().Parameters -> parameter.Name ]

let private draws (model: Model) (fit: Posterior) = [ for name in names model -> name, fit[name].Draws() ]

let private sameFit expected actual =
    Assert.Equal<(string * float array) list>(
        draws expected (expected.Sample options),
        draws actual (actual.Sample options)
    )

[<Fact>]
let ``A loop declares the same parameters and gives the same draws as the model written out`` () =
    let looped =
        bayes {
            let! sd = parameter "sd" (HalfNormal 1.)
            for name, observed in sites do
                let! mean = parameter name (Normal(0., 2.))
                do! observeValues $"{name} y" (Normal(mean, sd)) observed
            for i in 1..2 do
                do! outcomeValues $"next {i}" (Normal(0., sd)) 1
        }
        |> build
    let written =
        bayes {
            let! sd = parameter "sd" (HalfNormal 1.)
            let! north = parameter "north" (Normal(0., 2.))
            do! observeValues "north y" (Normal(north, sd)) [| 1.; 2. |]
            let! south = parameter "south" (Normal(0., 2.))
            do! observeValues "south y" (Normal(south, sd)) [| -1.; 0.5 |]
            let! east = parameter "east" (Normal(0., 2.))
            do! observeValues "east y" (Normal(east, sd)) [| 3. |]
            do! outcomeValues "next 1" (Normal(0., sd)) 1
            do! outcomeValues "next 2" (Normal(0., sd)) 1
        }
        |> build
    Assert.Equal<string list>([ "sd"; "north"; "south"; "east" ], names looped)
    sameFit written looped

[<Fact>]
let ``Traverse returns the results in order with the same draws as the model written out`` () =
    let effect (name, x: float array) =
        bayes {
            let! slope = parameter name (Normal(0., 2.))
            return slope * x[0]
        }
    let y = [| 1.; 2. |]
    let looped =
        bayes {
            let! effects = Step.traverse effect sites
            do! observeValues "y" (normal (effects[0] - effects[1] + effects[2]) 1.) y
        }
        |> build
    let written =
        bayes {
            let! north = parameter "north" (Normal(0., 2.))
            let! south = parameter "south" (Normal(0., 2.))
            let! east = parameter "east" (Normal(0., 2.))
            let mean = north * 1. - south * -1. + east * 3.
            do! observeValues "y" (Normal(mean, 1.)) y
        }
        |> build
    Assert.Equal<string list>([ "north"; "south"; "east" ], names looped)
    sameFit written looped

[<Fact>]
let ``A loop over nothing declares nothing`` () =
    let struct (model, effects) =
        bayes {
            let! _ = parameter "only" (Normal(0., 1.))
            for name in List.empty<string> do
                let! _ = parameter name (Normal(0., 1.))
                return ()
            return! Step.traverse (fun name -> parameter name (Normal(0., 1.))) Array.empty<string>
        }
        |> buildWith
    Assert.Empty effects
    Assert.Equal<string list>([ "only" ], names model)

[<Fact>]
let ``Traverse copies its items and declares them afresh in each build`` () =
    let items = [| "a"; "b" |]
    let mutable calls = []
    let declare name =
        calls <- name :: calls
        parameter name (Normal(0., 1.))
    let step = Step.traverse declare items
    items[0] <- "changed"
    Assert.Empty calls
    for _ in 1..2 do
        let struct (model, _) = buildWith step
        Assert.Equal<string list>([ "a"; "b" ], names model)
    Assert.Equal<string list>([ "b"; "a"; "b"; "a" ], calls)

[<Fact>]
let ``A null sequence is refused under the name of the argument`` () =
    let missing = Unchecked.defaultof<string seq>
    let declare name = parameter name (Normal(0., 1.))
    Assert.Throws<ArgumentNullException>("items", fun () -> Step.traverse declare missing |> ignore) |> ignore
    let looped =
        bayes {
            for name in missing do
                do! outcomeValues name (Normal(0., 1.)) 1
        }
    Assert.Throws<ArgumentNullException>("items", fun () -> build looped |> ignore) |> ignore

// The kiosk of docs/bayesian-fsharp-api.md.
let private predictors =
    [ "temperature", [| -6.; -3.; 0.; 2.; 5.; 7.; -4.; -1. |]; "rain", [| 1.; -1.; 2.; -2.; 0.; -1.; 0.; 1. |] ]
let private drinks = [| 121.; 105.; 107.; 91.; 83.; 79.; 110.; 106. |]

[<Fact>]
let ``An expression from the program describes an outcome after the fit`` () =
    let effect (name, x: float array) =
        bayes {
            let! slope = parameter name (normal 0. 5.)
            return slope * x
        }
    let struct (model, (usual, noise)) =
        bayes {
            let! usual = parameter "usual" (normal 100. 25.)
            let! effects = Step.traverse effect predictors
            let! noise = parameter "noise" (exponential 0.1)
            do! observeValues "drinks" (normal (Array.fold (+) usual effects) noise) drinks
            return usual, noise
        }
        |> buildWith

    // The same model with the methods that C# calls.
    let reference = Model()
    let level = reference.Parameter("usual", Normal(100., 25.))
    let mutable mean = level
    for name, x in predictors do
        mean <- mean + reference.Parameter(name, Normal(0., 5.)) * x
    let sd = reference.Parameter("noise", Exponential 0.1)
    reference.Observe("drinks", Normal(mean, sd), drinks)

    let predict (model: Model) (usual: Expr) (noise: Expr) =
        let fit = model.Sample options
        model.Outcome("average day", Normal(usual, noise), 1)
        let expected = model.PredictExpectedResponse(fit)
        let simulated = model.Simulate(fit, 2UL)
        fit, expected["average day"].Draws(), simulated["average day"].Draws()
    let fit, expected, simulated = predict model usual noise
    let referenceFit, referenceExpected, referenceSimulated = predict reference level sd
    Assert.Equal<(string * float array) list>(draws reference referenceFit, draws model fit)
    Assert.Equal<float>(fit["usual"].Draws(), expected)
    Assert.Equal<float>(referenceExpected, expected)
    Assert.Equal<float>(referenceSimulated, simulated)

let private site =
    let names = [| "B"; "A"; "C"; "B"; "C"; "A" |]
    Series.Create(names, name = "site", categories = CategorySet<string>([| "A"; "B"; "C" |]))
let private x = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "x")
let private terms = Intercept + Effect x + Varying(Intercept, site)
let private extra = [| 0.5; -0.5; 1.; 0.; 2.; -1. |]
let private groupPrior = GaussianGroupPrior.Diagonal(HalfNormal 1.)

// One slope of your own, one intercept for each site and, for a Gaussian response, a scale.
let private compare (spec: RegressionSpec) (scale: float option) =
    let model =
        bayes {
            let! coefficients = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
            let! slope = parameter "slope" (Normal(0., 1.))
            let! site = groupEffects "site" spec.Varying[0] groupPrior
            let options =
                { ObservationOptions.Default with
                    StandardDeviation = scale |> Option.map Expr.FromDouble
                    AdditionalPredictor = Some(slope * extra)
                    Varying = [| site |]
                }
            do! observeWith "y" spec coefficients options
        }
        |> build
    let reference = Model()
    let coefficients = reference.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
    let slope = reference.Parameter("slope", Normal(0., 1.))
    let effects = reference.GroupEffects("site", spec.Varying[0], groupPrior)
    match scale with
    | Some sd ->
        let sd = Expr.FromDouble sd
        reference.Observe("y", spec, coefficients, sd, additionalPredictor = slope * extra, varying = [| effects |])
    | None -> reference.Observe("y", spec, coefficients, additionalPredictor = slope * extra, varying = [| effects |])

    let position = [| 0.25; 0.5; 0.8; log 0.5; 1.; -1.; 0.3 |]
    Assert.Equal<float * float array>(evaluate reference position, evaluate model position)

[<Fact>]
let ``Group effects and an additional predictor work together for counts`` () =
    let successes = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
    let trials = Series.Create(Array.create 6 10, name = "trials")
    compare (Binomial(successes, trials).On(terms)) None
    compare (Poisson(successes).On(terms)) None

[<Fact>]
let ``Group effects and an additional predictor work together for measurements`` () =
    let y = Series.Create([| 2.; 3.; 4.; 1.; 5.; 4. |], name = "y")
    compare (Gaussian(y).On(terms)) (Some 1.5)

[<Fact>]
let ``Default observation options match observe and leave the checks to the core`` () =
    let successes = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
    let spec = Poisson(successes).On(Intercept + Effect x)
    let program observe =
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
            do! observe spec beta
        }
        |> build
    let position = [| 0.25; 0.5 |]
    let expected = evaluate (program (observe "y")) position
    let withOptions options = program (fun spec beta -> observeWith "y" spec beta options)
    Assert.Equal<float * float array>(expected, evaluate (withOptions ObservationOptions.Default) position)

    let scaled = { ObservationOptions.Default with StandardDeviation = Some(Expr.FromDouble 1.) }
    Assert.Throws<ArgumentException>("options.StandardDeviation", fun () -> withOptions scaled |> ignore) |> ignore

[<Fact>]
let ``The observation step copies the group effects and refuses a null array`` () =
    let y = Series.Create([| 2.; 3.; 4.; 1.; 5.; 4. |], name = "y")
    let spec = Gaussian(y).On(terms)
    let model =
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
            let! site = groupEffects "site" spec.Varying[0] groupPrior
            let varying = [| site |]
            let options =
                { ObservationOptions.Default with StandardDeviation = Some(Expr.FromDouble 1.5); Varying = varying }
            let step = observeWith "y" spec beta options
            Array.Clear varying
            do! step
        }
        |> build
    Assert.Equal(6, model.Compile().CoordinateCount)

    let missing = { ObservationOptions.Default with Varying = Unchecked.defaultof<GroupEffect array> }
    let absent = Unchecked.defaultof<CoefficientExpr>
    Assert.Throws<ArgumentNullException>("options.Varying", fun () -> observeWith "y" spec absent missing |> ignore)
    |> ignore
