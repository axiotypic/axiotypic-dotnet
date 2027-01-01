// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ModelDistributionTests

open System
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

// Each case gives the function and the constructor the same inputs, which use two positive parameters. The pairs of
// inputs differ, so a function that swaps them fails.
let private same (observe: Model -> 'Distribution -> unit) cases =
    for name, actual, expected in cases do
        let density (distribution: Expr -> Expr -> 'Distribution) =
            let model = Model()
            let a = model.Parameter("a", LogNormal(0., 1.))
            let b = model.Parameter("b", LogNormal(0., 1.))
            observe model (distribution a b)
            evaluate model [| 0.3; -0.4 |]
        let value, gradient = density expected
        Assert.True(Double.IsFinite value, name)
        Assert.True((value, gradient) = density actual, name)

let private sameValues = same (fun model (law: RealDistribution) -> model.Observe("y", law, [| 0.2; 0.7 |]))

let private sameSuccesses =
    let counts = Response.Binomial([| 3; 7 |], 10)
    same (fun model (law: SuccessDistribution) -> model.Observe("y", law, counts))

let private sameCounts =
    let counts = Response.Poisson(ReadOnlySpan<int>([| 2; 5 |]))
    same (fun model (law: CountDistribution) -> model.Observe("y", law, counts))

[<Fact>]
let ``Functions of one input match the constructors for floats and expressions`` () =
    sameValues
        [
            "halfNormal float", (fun _ _ -> halfNormal 1.5), (fun _ _ -> HalfNormal 1.5)
            "halfNormal expression", (fun a b -> halfNormal (a + b)), (fun a b -> let sum = a + b in HalfNormal sum)
            "exponential float", (fun _ _ -> exponential 1.5), (fun _ _ -> Exponential 1.5)
            "exponential expression", (fun a b -> exponential (a + b)), (fun a b -> let sum = a + b in Exponential sum)
        ]
    sameSuccesses
        [
            "binomial float", (fun _ _ -> binomial 0.4), (fun _ _ -> Binomial 0.4)
            "binomial expression",
            (fun a b -> binomial (a / (a + b))),
            (fun a b -> let share = a / (a + b) in Binomial share)
        ]
    sameCounts
        [
            "poisson float", (fun _ _ -> poisson 1.5), (fun _ _ -> Poisson 1.5)
            "poisson expression", (fun a b -> poisson (a + b)), (fun a b -> let sum = a + b in Poisson sum)
        ]

[<Fact>]
let ``Functions of several inputs match the constructors for any mix of floats and expressions`` () =
    sameValues
        [
            "normal floats", (fun _ _ -> normal 0.5 1.5), (fun _ _ -> Normal(0.5, 1.5))
            "normal expressions", (fun a b -> normal (a + b) b), (fun a b -> let sum = a + b in Normal(sum, b))
            "normal first", (fun a b -> normal (a + b) 1.5), (fun a b -> let sum = a + b in Normal(sum, 1.5))
            "normal second", (fun a b -> normal 0.5 (a + b)), (fun a b -> let sum = a + b in Normal(0.5, sum))

            "logNormal floats", (fun _ _ -> logNormal 0.5 1.5), (fun _ _ -> LogNormal(0.5, 1.5))
            "logNormal expressions", (fun a b -> logNormal (a + b) b), (fun a b -> let sum = a + b in LogNormal(sum, b))
            "logNormal first", (fun a b -> logNormal (a + b) 1.5), (fun a b -> let sum = a + b in LogNormal(sum, 1.5))
            "logNormal second", (fun a b -> logNormal 0.5 (a + b)), (fun a b -> let sum = a + b in LogNormal(0.5, sum))

            "gamma floats", (fun _ _ -> gamma 0.5 1.5), (fun _ _ -> Gamma(0.5, 1.5))
            "gamma expressions", (fun a b -> gamma (a + b) b), (fun a b -> let sum = a + b in Gamma(sum, b))
            "gamma first", (fun a b -> gamma (a + b) 1.5), (fun a b -> let sum = a + b in Gamma(sum, 1.5))
            "gamma second", (fun a b -> gamma 0.5 (a + b)), (fun a b -> let sum = a + b in Gamma(0.5, sum))

            "inverseGamma floats", (fun _ _ -> inverseGamma 0.5 1.5), (fun _ _ -> InverseGamma(0.5, 1.5))
            "inverseGamma expressions",
            (fun a b -> inverseGamma (a + b) b),
            (fun a b -> let sum = a + b in InverseGamma(sum, b))
            "inverseGamma first",
            (fun a b -> inverseGamma (a + b) 1.5),
            (fun a b -> let sum = a + b in InverseGamma(sum, 1.5))
            "inverseGamma second",
            (fun a b -> inverseGamma 0.5 (a + b)),
            (fun a b -> let sum = a + b in InverseGamma(0.5, sum))

            "beta floats", (fun _ _ -> beta 0.5 1.5), (fun _ _ -> Beta(0.5, 1.5))
            "beta expressions", (fun a b -> beta (a + b) b), (fun a b -> let sum = a + b in Beta(sum, b))
            "beta first", (fun a b -> beta (a + b) 1.5), (fun a b -> let sum = a + b in Beta(sum, 1.5))
            "beta second", (fun a b -> beta 0.5 (a + b)), (fun a b -> let sum = a + b in Beta(0.5, sum))

            "halfStudentT floats", (fun _ _ -> halfStudentT 4. 1.5), (fun _ _ -> HalfStudentT(4., 1.5))
            "halfStudentT expressions",
            (fun a b -> halfStudentT (a + b) b),
            (fun a b -> let sum = a + b in HalfStudentT(sum, b))
            "halfStudentT first",
            (fun a b -> halfStudentT (a + b) 1.5),
            (fun a b -> let sum = a + b in HalfStudentT(sum, 1.5))
            "halfStudentT second",
            (fun a b -> halfStudentT 4. (a + b)),
            (fun a b -> let sum = a + b in HalfStudentT(4., sum))

            "studentT floats", (fun _ _ -> studentT 4. 0.5 1.5), (fun _ _ -> StudentT(4., 0.5, 1.5))
            "studentT expressions",
            (fun a b -> studentT (a + b) a b),
            (fun a b -> let sum = a + b in StudentT(sum, a, b))
            "studentT location",
            (fun a b -> studentT 4. (a + b) 1.5),
            (fun a b -> let sum = a + b in StudentT(4., sum, 1.5))
            "studentT others",
            (fun a b -> studentT (a + b) 0.5 b),
            (fun a b -> let sum = a + b in StudentT(sum, 0.5, b))
        ]
    sameSuccesses
        [
            "betaBinomial floats", (fun _ _ -> betaBinomial 0.5 1.5), (fun _ _ -> BetaBinomial(0.5, 1.5))
            "betaBinomial expressions",
            (fun a b -> betaBinomial (a + b) b),
            (fun a b -> let sum = a + b in BetaBinomial(sum, b))
            "betaBinomial first",
            (fun a b -> betaBinomial (a + b) 1.5),
            (fun a b -> let sum = a + b in BetaBinomial(sum, 1.5))
            "betaBinomial second",
            (fun a b -> betaBinomial 0.5 (a + b)),
            (fun a b -> let sum = a + b in BetaBinomial(0.5, sum))
        ]
    sameCounts
        [
            "negativeBinomial floats", (fun _ _ -> negativeBinomial 0.5 1.5), (fun _ _ -> NegativeBinomial(0.5, 1.5))
            "negativeBinomial expressions",
            (fun a b -> negativeBinomial (a + b) b),
            (fun a b -> let sum = a + b in NegativeBinomial(sum, b))
            "negativeBinomial first",
            (fun a b -> negativeBinomial (a + b) 1.5),
            (fun a b -> let sum = a + b in NegativeBinomial(sum, 1.5))
            "negativeBinomial second",
            (fun a b -> negativeBinomial 0.5 (a + b)),
            (fun a b -> let sum = a + b in NegativeBinomial(0.5, sum))
        ]

[<Fact>]
let ``A bad input raises the error of the constructor`` () =
    let refuses name (action: unit -> obj) =
        Assert.Throws<ArgumentOutOfRangeException>(name, Func<obj>(action)) |> ignore
    refuses "mean" (fun () -> normal nan 1.)
    refuses "standardDeviation" (fun () -> normal 0. -1.)
    refuses "beta" (fun () -> betaBinomial 1. 0.)
    Assert.Throws<ArgumentNullException>("rate", fun () -> poisson (Unchecked.defaultof<Expr>) |> ignore) |> ignore

[<Fact>]
let ``A gamma scale is the reciprocal of its rate for floats, expressions and calculations`` () =
    sameValues
        [
            "floats",
            (fun _ _ -> Gamma.FromShapeAndScale(shape = 2., scale = 0.25)),
            (fun _ _ -> Gamma(shape = 2., rate = 4.))
            "expressions",
            (fun a b -> Gamma.FromShapeAndScale(shape = a, scale = b)),
            (fun a b -> let rate = 1. / b in Gamma(shape = a, rate = rate))
            "calculation",
            (fun a b -> Gamma.FromShapeAndScale(a, DistributionInput.FromExpr(a * b))),
            (fun a b -> let rate = 1. / (a * b) in Gamma(a, rate))
        ]
    // With shape 2 and scale 1/4, the density at 1/2 is 8 exp(-2). Passing 1/4 as the rate gives exp(-1/8) / 32.
    let density (law: Gamma) =
        let model = Model()
        // A model needs a parameter that its density uses. At zero this one adds nothing.
        let x = model.FreeParameter "x"
        model.AddLogDensity(-x * x)
        model.Observe("wait", law, [| 0.5 |])
        fst (evaluate model [| 0. |])
    Assert.Equal(log 8. - 2., density (Gamma.FromShapeAndScale(shape = 2., scale = 0.25)), 12)
    Assert.Equal(-log 32. - 0.125, density (Gamma(shape = 2., rate = 0.25)), 12)
    Assert.Throws<ArgumentOutOfRangeException>("scale", fun () -> Gamma.FromShapeAndScale(2., 0.) |> ignore) |> ignore

// An inline helper keeps both kinds of input.
let inline private spread scale = halfNormal scale

[<Fact>]
let ``An inline helper takes a float or an expression`` () =
    sameValues
        [
            "float", (fun _ _ -> spread 1.5), (fun _ _ -> HalfNormal 1.5)
            "expression", (fun a b -> spread (a + b)), (fun a b -> let sum = a + b in HalfNormal sum)
        ]

[<Fact>]
let ``The module name reaches a function that a parameter hides`` () =
    let model =
        bayes {
            let! beta = parameter "beta" (normal 0. 1.)
            let! rate = parameter "rate" (ModelDistributions.beta 2. 8.)
            do! observeValues "y" (normal (beta + rate) 1.) [| 0.5 |]
        }
        |> build
    let reference = Model()
    let slope = reference.Parameter("beta", Normal(0., 1.))
    let rate = reference.Parameter("rate", Beta(2., 8.))
    let mean = slope + rate
    reference.Observe("y", Normal(mean, 1.), [| 0.5 |])
    Assert.Equal<float * float array>(evaluate reference [| 0.3; -0.4 |], evaluate model [| 0.3; -0.4 |])
