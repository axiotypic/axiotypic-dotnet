# Axiotypic.Bayesian.FSharp

Use `bayes` to compose reusable F# model fragments over the [Bayesian graph](../Axiotypic.Bayesian/README.md). Reference
this project from source. Packaging remains disabled. The core has no dependency on F#.

```fsharp
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp

let location name =
    bayes {
        let! mu = parameter "mu" (Normal(0., 2.))
        let! sd = parameter "sd" (HalfNormal 1.)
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

A `Step<'T>` runs in a `ModelScope`. Each `build` creates a fresh model. Bind once with `let!` to share a parameter. Run
the same step under different scopes to declare independent parameters with qualified names. Use `return!` to delegate
to another component and `do!` to register a likelihood. A construction-time `if` can control an optional declaration.
Symbolic expressions belong to one graph.

A function that takes an array, such as `observeValues` or `outcomeSuccesses`, copies it when the step is created.
Inside a delayed `bayes` body this happens at build time. Copy mutable data before creating the program if subsequent
builds should see the same values. Sampling is always explicit.

`observeValues` takes any continuous distribution and an array of floats. Each value must be one that the distribution can
give. For example, a `Beta` value is more than 0 and less than 1. See the
[limits of each distribution](../Axiotypic.Bayesian/README.md#fit-continuous-data).

Use `observeNumeric` for an array of another number type, such as `int` or
`decimal`. It converts each value to a float when the program is built, which can round. See
[other number types](../Axiotypic.Bayesian/README.md#pass-other-number-types).

```fsharp
let counts =
    bayes {
        let! mean = parameter "mean" (Normal(0., 10.))
        do! observeNumeric "counts" (Normal(mean, Expr.FromDouble 1.)) [| 3; 5; 4 |]
    }
```

## Priors

`parameter` takes any continuous distribution and declares one value. The distributions are `Normal`, `HalfNormal`,
`LogNormal` and `Beta`. `parameterOn` declares one value per element of a named dimension, and `parameterBy` one per
fitted group. Each input of a distribution is a float or an expression, so a model can estimate it.

```fsharp
let spreads =
    bayes {
        let! common = parameter "common" (HalfNormal 1.)
        return! parameterOn "spread" (Dimension("site", 3)) (HalfNormal common)
    }
```

To show names in a summary, give the dimension one name per element, such as
`Dimension("site", [| "Leeds"; "York"; "Hull" |])`. The first line for `spread` is then `spread[Leeds]`. `parameterBy`
shows the group keys. See
[Name the elements in a summary](../Axiotypic.Bayesian/README.md#name-the-elements-in-a-summary).

- If an input has the same element names as the new parameter in another order, building the model throws an
  `ArgumentException`. Group keys count as names. To change the order, use `Functions.Gather`. `coefficients` pairs
  inputs with the columns by position and compares no names. See
  [Pair the inputs of a distribution](../Axiotypic.Bayesian/README.md#pair-the-inputs-of-a-distribution).
- Give the type of an argument that you pass on to a distribution, as in `let spread (scale: float) = ...`. `HalfNormal`
  takes a float or an `Expr`, and F# cannot choose between them without the type (FS0041).
- To choose between two kinds of prior, give the type of the result:
  `let prior: RealDistribution = if wide then HalfNormal 5. else LogNormal(0., 1.)`. The same applies to data.
- A distribution of counts, such as `BetaBinomial`, cannot be a prior. That does not compile.

## Log-normal and beta priors

`LogNormal` takes the mean and standard deviation of the logarithm. `Beta` takes the shapes α and β. In this example
`observeSuccesses` fits counts of successes that vary more than a binomial allows.

```fsharp
open Axiotypic.Modeling

let passes (counts: BinomialResponse) =
    bayes {
        let! rate = parameter "rate" (Beta(2., 2.))
        let! size = parameter "size" (LogNormal(1., 1.))
        do! observeSuccesses "passes" (BetaBinomial(rate * size, (1. - rate) * size)) counts
    }
```

See the core README for the
[mean and variance](../Axiotypic.Bayesian/README.md#use-log-normal-and-beta-priors) of each prior and for the
[beta-binomial](../Axiotypic.Bayesian/README.md#fit-counts-that-vary-more-than-a-binomial) distribution.

## Binomial counts with any probability

`observe` takes the probability of a success from a regression specification. `observeSuccesses` with a `Binomial` takes
it from any expression. If you have the log odds, pass `Functions.Logistic` of them, because they stay accurate near 0
and 1.

```fsharp
let cures (doses: Expr) (counts: BinomialResponse) =
    bayes {
        let! middle = parameter "middle" (Normal(2., 1.))
        let! slope = parameter "slope" (LogNormal(0., 0.5))
        do! observeSuccesses "cured" (Binomial(Functions.Logistic(slope * (doses - middle)))) counts
    }
```

The core README explains the [limits at 0 and 1](../Axiotypic.Bayesian/README.md#fit-counts-with-any-probability).

The [formula factories](../../../numerics/src/Axiotypic.Modeling/README.md) `Formula` and `SeriesFormula` also have a
`Binomial` and a `Poisson`, which make a response from counts. F# uses the ones that you open last:

- If you open the factory last, write `new Binomial(p)` or `new Poisson(rate)` for the distribution.
- If you open `Axiotypic.Bayesian` last, write `SeriesFormula.Binomial(successes, trials)` or
  `SeriesFormula.Poisson(counts)` for the response.

## Counts with any rate

`observeCounts` fits counts that have no known upper limit. The expected number of a row is any expression. If you
have its logarithm, pass `Functions.Exp` of it.

```fsharp
let detections (strength: Expr) (counts: PoissonResponse) =
    bayes {
        let! background = parameter "background" (HalfNormal 5.)
        let! gain = parameter "gain" (HalfNormal 5.)
        do! observeCounts "events" (Poisson(background + gain * strength)) counts
    }
```

The core README explains [rates of 0 and below](../Axiotypic.Bayesian/README.md#fit-counts-with-any-rate).

## Smooth curves

`approximateGaussianProcess` declares a smooth curve for any likelihood. The basis gives the interval and the number of
functions. Name the arguments of the `CurvePrior`. The length scale and the variance have the same type, so no error shows
that they are swapped.

```fsharp
open Axiotypic.Numerics.GaussianProcesses

let basis = HilbertSpaceBasis(center = 5., halfWidth = 19., count = 16)
let curve =
    bayes {
        let! length = parameter "length" (LogNormal(log 4., 0.25))
        let! sd = parameter "sd" (HalfNormal 1.)
        let prior = CurvePrior(lengthScale = length, variance = sd * sd)
        let! trend = approximateGaussianProcess "trend" [| 0.; 2.; 2.; 4.; 10. |] basis prior
        do! observeValues "y" (Normal(trend.Values, Expr.Constant 1.)) [| 0.2; 0.5; 0.1; 1.1; 0.4 |]
    }
```

The approximation has a mean of zero and a squared exponential kernel. It refuses a `CurvePrior` with a mean, another kernel
or jitter. To give the curve a level, add it to `trend.Values`. For another kernel, use an
[exact curve](#predictions-and-custom-densities).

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
        let scales: RealDistribution array = [| HalfNormal 1.; LogNormal(-1., 0.5) |]
        let prior = GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2.))
        let! school = groupEffects "school" spec.Varying[0] prior
        do! observeMixed "y" spec beta [| school |]
    }
```

A scale prior can be any continuous distribution that gives only positive values. Give an array that you bind to a
name the type `RealDistribution array`, as above. An array written inside a call to `Correlated` needs no type.
`Diagonal` takes the priors as separate arguments, as in `GaussianGroupPrior.Diagonal(HalfNormal 1., HalfNormal 0.5)`.

For Gaussian responses bind an observation scale with `parameter` and call
`observeGaussianMixed "y" spec beta sd [| school |]`. For a hand-built contribution, use a population-only specification
and `observeWithEffects` or `observeGaussianWithEffects`. The core adds any fixed offset once.

## Predictions and custom densities

A component can declare its own prediction. Under two scopes it gives two predictions with different names.

```fsharp
let sensor readings =
    bayes {
        let! mean = parameter "mean" (Normal(0., 1.))
        let! sd = parameter "sd" (HalfNormal 1.)
        do! observeValues "reading" (Normal(mean, sd)) readings
        do! outcomeValues "next" (Normal(mean, sd)) 1
    }

let sensors =
    bayes {
        do! scope "north" (sensor [| 0.1; -0.2; 0.4 |])
        do! scope "south" (sensor [| 1.3; 0.9; 1.1 |])
    }
    |> build

let north = sensors.Simulate(sensors.Sample(NutsOptions(1UL)), 2UL).["north.next"].Summary()
```

`outcomeSuccesses` predicts successes and takes the trials of each new row. `outcomeCounts` predicts counts with no known
upper limit and takes the number of rows.

For new rows of a regression, use `outcome`. A `PredictionRows` holds the design of the rows and what else they need:

| Argument | When to give it |
| --- | --- |
| `trials` | Binomial data |
| `offset` | The training data have an offset |
| `standardDeviation` | Gaussian data |
| `additionalPredictor` | Your own deviations, to add to the linear predictor |
| `varying` | The specification has varying blocks. Map each fitted effect to the new rows with `ForRows` |

```fsharp
open Axiotypic.Modeling

let forecast (spec: RegressionSpec) (rows: DesignMatrix) =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! sd = parameter "sd" (HalfNormal 1.)
        do! observeGaussian "y" spec beta sd
        do! outcome "next" spec (PredictionRows(rows, standardDeviation = sd)) beta
    }
```

For groups that the data do not have, use `outcomeWithNewGroups`. It takes the effects as its last argument. Map them with
`ForPrediction`.

If no distribution fits, declare a value with `freeParameter` and add its log density yourself.

```fsharp
let custom =
    bayes {
        let! logRate = freeParameter "logRate"
        // An exponential rate with mean one, on the log scale. The first term is the change of variables.
        do! addLogDensity (logRate - Functions.Exp logRate)
        do! outcomeValues "error" (HalfNormal(Functions.Exp logRate)) 3
    }
    |> build
```

Such a model can be fitted but cannot draw from its prior.

`gaussianProcess` and `observeGaussianProcess` declare
[exact Gaussian processes](../Axiotypic.Bayesian/README.md#fit-exact-gaussian-processes) in a program. Both take a
`CurvePrior`, as an [approximate curve](#smooth-curves) does. It can also hold a mean, a kernel and jitter. A latent curve
has a mean of zero, so `gaussianProcess` refuses a mean.

```fsharp
let trend (days: float array) (levels: float array) =
    bayes {
        let! mean = parameter "mean" (Normal(0., 1.))
        let! length = parameter "length" (LogNormal(0., 1.))
        let! variance = parameter "variance" (HalfNormal 1.)
        let! noise = parameter "noise" (HalfNormal 0.5)
        let prior = CurvePrior(lengthScale = length, variance = variance, mean = mean)
        do! observeGaussianProcess "level" days levels prior noise
    }
```

See the [full school example](../../../docs/bayesian-fsharp-api.md), public signatures of [models](Bayes.fsi),
[curves](Curves.fsi) and [predictions](Predictions.fsi), and
[executable checks](../../test/Axiotypic.Bayesian.FSharp.Tests/BayesTests.fs).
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
open System.IO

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
open System

let predict (build: unit -> Model) (loaded: Posterior) =
    let model = build ()
    model.PredictGaussianProcess("y", loaded, ReadOnlySpan [| 0.25; 3. |], seed = Nullable 5UL)
```
