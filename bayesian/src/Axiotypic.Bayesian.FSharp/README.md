# Axiotypic.Bayesian.FSharp

Use `bayes` to compose reusable F# model fragments over the
[Bayesian graph](../Axiotypic.Bayesian/README.md). Reference this project from source.
Packaging remains disabled. The core has no dependency on F#.

```fsharp
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp

let location name =
    bayes {
        let! mu = parameter "mu" (Normal(0., 2.))
        let! sd = halfNormal "sd" 1.
        return Normal(mu, sd)
    }
    |> scope name

let program =
    bayes {
        let! distribution = location "sensor"
        do! observeValues "readings" distribution [| 0.1; -0.2; 0.4 |]
    }

let model = build program
let posterior = model.Sample(NutsOptions(42UL))
let means = posterior["sensor.mu"].Draws()
```

A `Step<'T>` runs in a `ModelScope`. Each `build` creates a fresh model. Bind once with
`let!` to share a parameter. Run the same step under different scopes to declare
independent parameters with qualified names. Use `return!` to delegate to another
component and `do!` to register a likelihood. A construction-time `if` can control an
optional declaration. Symbolic expressions belong to one graph.

`observeValues` copies the input array when the step is created. Inside a delayed
`bayes` body this happens at build time. Copy mutable data before creating the program
if subsequent builds should see the same values. Sampling is always explicit.

`observeValues` takes an array of floats. Use `observeNumeric` for an array of another number type, such as `int` or
`decimal`. It converts each value to a float when the program is built, which can round. See
[other number types](../Axiotypic.Bayesian/README.md#pass-other-number-types).

```fsharp
let counts =
    bayes {
        let! mean = parameter "mean" (Normal(0., 10.))
        do! observeNumeric "counts" (Normal(mean, Expr.FromDouble 1.)) [| 3; 5; 4 |]
    }
```

## Estimated half-normal scales

`halfNormal` takes a fixed scale and declares one value. Use `halfNormalExpr` to estimate the scale of one
value. Use `halfNormalOn` to declare one value per element of a named dimension.

```fsharp
let spreads =
    bayes {
        let! common = halfNormal "common" 1.
        return! halfNormalOn "spread" (Dimension("site", 3)) common
    }
```

For a fixed scale on a dimension, pass `Expr.FromDouble 1.`.

To show names in a summary, give the dimension one name per element, such as
`Dimension("site", [| "Leeds"; "York"; "Hull" |])`. The first line for `spread` is then `spread[Leeds]`. `parameterBy`
shows the group keys. See
[Name the elements in a summary](../Axiotypic.Bayesian/README.md#name-the-elements-in-a-summary).

## Log-normal and beta priors

`logNormal` declares a positive value from the mean and standard deviation of its logarithm. `beta` declares a value
between 0 and 1 from its shapes α and β. Both have an `Expr` and an `On` form, like `halfNormal`.
`observeBetaBinomial` fits counts of successes that vary more than a binomial allows.

```fsharp
open Axiotypic.Modeling

let passes (counts: BinomialResponse) =
    bayes {
        let! rate = beta "rate" 2. 2.
        let! size = logNormal "size" 1. 1.
        do! observeBetaBinomial "passes" (BetaBinomial(rate * size, (Expr.FromDouble 1. - rate) * size)) counts
    }
```

See the core README for the
[mean and variance](../Axiotypic.Bayesian/README.md#use-log-normal-and-beta-priors) of each prior and for the
[beta-binomial](../Axiotypic.Bayesian/README.md#fit-counts-that-vary-more-than-a-binomial) distribution.

## Binomial counts with any probability

`observe` takes the probability of a count from a regression specification. `observeBinomial` takes it from any
expression. Pass the log odds if you have them, because they stay accurate near 0 and 1.

```fsharp
let cures (doses: Expr) (counts: BinomialResponse) =
    bayes {
        let! middle = parameter "middle" (Normal(2., 1.))
        let! slope = logNormal "slope" 0. 0.5
        do! observeBinomial "cured" (BinomialLikelihood.FromLogit(slope * (doses - middle))) counts
    }
```

Use `BinomialLikelihood.FromProbability` for a probability. The core README explains the
[limits at 0 and 1](../Axiotypic.Bayesian/README.md#fit-counts-with-any-probability).

## Smooth curves

`approximateGaussianProcess` declares a smooth curve for any likelihood. The basis gives the interval and the number of
functions.

```fsharp
open Axiotypic.Numerics.GaussianProcesses

let basis = HilbertSpaceBasis(center = 5., halfWidth = 19., count = 16)
let curve =
    bayes {
        let! length = logNormal "length" (log 4.) 0.25
        let! sd = halfNormal "sd" 1.
        let! trend = approximateGaussianProcess "trend" [| 0.; 2.; 2.; 4.; 10. |] basis length (sd * sd)
        do! observeValues "y" (Normal(trend.Values, Expr.Constant 1.)) [| 0.2; 0.5; 0.1; 1.1; 0.4 |]
    }
```

`draws.PredictCurve("trend", [| 1.; 3. |])` evaluates the curve at new inputs, and `FittedCurve` gives it to an
[update](../Axiotypic.Bayesian/README.md#predict-and-update-from-a-fitted-curve).

See [how to choose the basis](../Axiotypic.Bayesian/README.md#choose-the-interval-and-the-number-of-functions).

## Varying intercepts and slopes

Given a binomial or Poisson specification with one correlated intercept and slope,
use one scale prior per local column and a joint correlation prior.

```fsharp
open Axiotypic.Modeling

let schools (spec: RegressionSpec) =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let scales = [| HalfNormal(1.); HalfNormal(0.5) |]
        let prior = GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2.))
        let! school = groupEffects "school" spec.Varying[0] prior
        do! observeMixed "y" spec beta [| school |]
    }
```

For Gaussian responses bind an observation scale with `halfNormal` and call
`observeGaussianMixed "y" spec beta sd [| school |]`. For a hand-built contribution,
use a population-only specification and `observeWithEffects` or
`observeGaussianWithEffects`. The core adds any fixed offset once.

See the [full school example](../../../docs/bayesian-fsharp-api.md),
[public signatures](Bayes.fsi) and [executable checks](../../test/Axiotypic.Bayesian.FSharp.Tests/BayesTests.fs).
Use `Step.ofFunc` and `Step.toFunc` to share components with C# as `Func<ModelScope, 'T>`.

## Check the sampler

F# reads the diagnostics of a run from the same members as C#. A low `Ebfmi` means that a chain reaches the edges of the
posterior slowly:

```fsharp
for chain in 0 .. posterior.Chains - 1 do
    printfn $"Chain {chain}: E-BFMI = {posterior.Ebfmi chain:F2}"
```

The core README says
[what to try](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/README.md#check-that-the-chains-reach-the-edges).

## Save and reload draws

F# saves and loads draws with the same members as C#, and each language can read the files of the other:

```fsharp
let save (path: string) (draws: ParameterDraws) =
    use file = File.Create path
    draws.Save file

let load (path: string) =
    use file = File.OpenRead path
    ParameterDraws.Load<Posterior> file
```

To use LOO or WAIC after a reload, [save the log
likelihoods](../Axiotypic.Bayesian/README.md#save-log-likelihoods-for-loo-and-waic) with the draws. The file then has values
that can reveal the responses:

```fsharp
let saveScored path (model: Model) (fit: Posterior) =
    save path (fit.WithLogLikelihoods(model.LogLikelihood(fit, "y")))

let score path = (load path).LogLikelihood("y").Loo()
```

Use `byRow` and `designColumn` with `loaded.BeginUpdate()` to
[predict without the model](../Axiotypic.Bayesian/README.md#save-and-reload-draws). Or build the model again and use it
with the reloaded draws. It must match the file:

```fsharp
let predict (build: unit -> Model) (loaded: Posterior) =
    let model = build ()
    model.PredictGaussianProcess("y", loaded, ReadOnlySpan [| 0.25; 3. |], seed = Nullable 5UL)
```
