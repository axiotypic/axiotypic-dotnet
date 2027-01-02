// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the F# code in bayesian/Custom-models.md, under "Find the best-fit estimates" and "Find the peak of the posterior",
/// and calls FitMaximumLikelihood from F#.
module Axiotypic.Statistics.Bayesian.FSharp.Tests.BestFitTests

open System
open System.Numerics.Tensors
open Xunit
open Axiotypic.Numerics.Optimization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

[<Fact>]
let ``The recall example prints the estimates in the guide`` () =
    let days = [| 0.; 1.; 3.; 7.; 14. |]
    let recalled = [| 51; 44; 35; 22; 12 |] // Out of 60 people on each day.

    let model =
        bayes {
            let! start = parameter "start" (Uniform(0., 1.))
            let! rate = parameter "rate" (Exponential 1.)
            let share = start * Exp(-rate * days)
            do! observeSuccesses "recalled" (Binomial share) (Response.Binomial(recalled, 60))
        }
        |> build

    let options = BestFitOptions 1UL
    let token = TestContext.Current.CancellationToken
    let result = model.FitMaximumLikelihood(options = options, initialPositions = null, cancellationToken = token)
    let fit = result.GetFitOrThrow()

    Assert.Equal<string list>(
        [ "start: 0.834 ± 0.039"; "rate: 0.110 ± 0.016" ],
        [ for estimate in fit.Estimates -> $"{estimate.Name}: {estimate.Value:F3} ± {estimate.StandardError:F3}" ]
    )

    Assert.Equal(-10.9194, fit.LogLikelihood, 0.00005)
    Assert.Equal((32, 32), (fit.SearchesThatAgree, fit.Searches))

[<Fact>]
let ``The two models without an ordinary fit give the reasons in the guide`` () =
    let certain =
        bayes {
            let! p = parameter "p" (Uniform(0., 1.))
            do! observeSuccesses "hits" (Binomial p) (Response.Binomial([| 20 |], 20))
        }
        |> build

    let groups =
        bayes {
            let! mean = parameter "mean" (Normal(0., 1.5))
            let! spread = parameter "spread" (HalfNormal 1.)
            let! z = parameterOn "z" (Dimension("group", 3)) (Normal(0., 1.))
            let logOdds = mean + spread * z
            do! observeSuccesses "hits" (Binomial(Logistic logOdds)) (Response.Binomial([| 12; 17; 6 |], 20))
        }
        |> build

    let describe (model: Model) =
        match model.FitMaximumLikelihood(BestFitOptions 1UL).Value with
        | :? BestFit as fit ->
            fit.Estimates |> Seq.map (fun e -> $"{e.Name} = {e.Value} ({e.Position})") |> String.concat ", "
        | :? FlatLikelihood -> "The data do not settle every parameter."
        | :? SeveralBestFits as several -> $"{several.Fits.Count} different fits are equally good."
        | _ -> "No search ended at a clear best fit."

    Assert.Equal("p = 1 (AtEdge)", describe certain)
    Assert.Equal("The data do not settle every parameter.", describe groups)

[<Fact>]
let ``The best fit and the peaks on two scales are the fractions in the guide`` () =
    let model =
        bayes {
            let! chance = parameter "chance" (Beta(2., 2.))
            do! observeSuccesses "successes" (Binomial chance) (Response.Binomial([| 6 |], 9))
        }
        |> build

    let byHand =
        bayes {
            let! logOdds = freeParameter "logOdds"
            let share = Logistic logOdds
            do! addLogDensity (Log share + Log(1. - share)) // Beta(2, 2), without its constant.
            do! observeSuccesses "successes" (Binomial share) (Response.Binomial([| 6 |], 9))
        }
        |> build

    // Climbs from log odds of zero, and converts the peak to a chance.
    let peak (model: Model) =
        let target = model.Compile()

        let objective =
            ObjectiveGradient(fun point gradient ->
                // Lbfgs looks for the lowest point, so turn the density upside down.
                let value = target.Evaluate(point, gradient)
                TensorPrimitives.Negate<float>(gradient, gradient)
                -value)

        let search = Lbfgs.Minimize(objective, ReadOnlySpan [| 0. |])

        if not search.Converged then failwith $"The search stopped with {search.Status}."

        1. / (1. + exp -search.Point.Span[0])

    // The C# test says where the fractions come from.
    let fit = model.FitMaximumLikelihood(BestFitOptions 1UL).GetFitOrThrow()
    Assert.Equal(6. / 9., fit["chance"].Value, 1e-5)
    Assert.Equal(7. / 11., peak byHand, 1e-5)
    Assert.Equal(8. / 13., peak model, 1e-5)

let private name (model: Model) =
    match model.FitMaximumLikelihood(BestFitOptions 1434UL).Value with
    | :? BestFit as fit ->
        let estimate = fit.Estimates[0]

        match estimate.Position with
        | RangePosition.AtEdge -> $"{estimate.Name} is at {estimate.Value}"
        | _ -> $"{estimate.Name} is {estimate.Value:F2} ± {estimate.StandardError.Value:F2}"
    | :? FlatLikelihood -> "flat"
    | :? SeveralBestFits as several -> $"{several.Fits.Count} fits"
    | :? SearchStopped -> "stopped"
    | _ -> "empty"

[<Fact>]
let ``The searches start at values on the scales of the model`` () =
    let days = [| 0.; 1.; 3.; 7.; 14. |]
    let free = Model()
    let share = free.Parameter("start", Uniform(0., 1.)) * Exp(-free.FreeParameter("rate") * days)
    free.Observe("recalled", Binomial share, Response.Binomial([| 51; 44; 35; 22; 12 |], 60))

    let first = readOnlyDict [ "rate", [| 0.1 |] ]
    let fit = free.FitMaximumLikelihood(BestFitOptions 1UL, [| first |]).GetFitOrThrow()
    let rate = fit["rate"]
    Assert.Equal("0.110 ± 0.016", $"{rate.Value:F3} ± {rate.StandardError:F3}")
    Assert.Equal((32, 32), (fit.SearchesThatAgree, fit.Searches))

    let own = [| for value in [ 0.05; 0.2 ] -> readOnlyDict [ "rate", [| value |] ] |]
    let again = free.Compile().FitMaximumLikelihood(BestFitOptions(1UL, Searches = 2), own).GetFitOrThrow()
    Assert.Equal(rate.Value, again["rate"].Value, 1e-5)

    // A null by position still means no starting positions, and then a parameter without a prior has nowhere to start.
    let error =
        Assert.Throws<System.InvalidOperationException>(fun () ->
            free.FitMaximumLikelihood(BestFitOptions 1UL, null, TestContext.Current.CancellationToken) |> ignore)

    Assert.StartsWith("'rate' has no prior", error.Message)

[<Fact>]
let ``FitMaximumLikelihood gives each case of the result`` () =
    let hits (count: int) =
        bayes {
            let! p = parameter "p" (Beta(1., 1.))
            do! observeSuccesses "hits" (Binomial p) (Response.Binomial([| count |], 20))
        }
        |> build

    // By hand, the standard error is the root of 0.6 × 0.4 / 20.
    Assert.Equal("p is 0.60 ± 0.11", name (hits 12))
    Assert.Equal("p is at 1", name (hits 20))

    let twoMeans =
        bayes {
            let! a = parameter "a" (Normal(0., 1.))
            let! b = parameter "b" (Normal(0., 1.))
            do! observeValues "y" (normal (a + b) 1.) [| 1.; 2. |]
        }
        |> build

    Assert.Equal("flat", name twoMeans)

    // Only the size of x matters, not its sign.
    let sign =
        bayes {
            let! x = parameter "x" (Normal(0., 3.))
            do! observeValues "y" (normal (x * x) 1.) [| 3.; 5. |]
        }
        |> build

    Assert.Equal("2 fits", name sign)

    // Every value is the same, so the density has no limit as sd goes to zero.
    let same =
        bayes {
            let! mean = parameter "mean" (Normal(0., 10.))
            let! sd = parameter "sd" (HalfNormal 1.)
            do! observeValues "y" (normal mean sd) [| 5.; 5.; 5. |]
        }
        |> build

    Assert.Equal("stopped", name same)
