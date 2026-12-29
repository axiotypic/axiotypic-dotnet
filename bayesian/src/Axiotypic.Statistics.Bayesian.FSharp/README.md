# Axiotypic.Statistics.Bayesian.FSharp

Use `bayes` to describe a statistical model in F#. Declare the quantities you want to estimate, give them prior
distributions and explain how they give rise to the observations. You can then draw samples from the posterior, the
distribution of those quantities after taking the observations into account.

This package brings in the [core library][core], `Axiotypic.Statistics.Bayesian`, which has no dependency on F#.
Versions 0.23.0 and 0.24.0 call the two packages `Axiotypic.Bayesian.FSharp` and `Axiotypic.Bayesian`. Earlier versions
do not include them.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Predict the next nine tosses

In [the globe example][core-globe], six of nine tosses land on water. Start with a uniform prior on the probability of
water. Assume that the tosses are independent given that probability and that it stays the same for the next nine.

Inside `bayes`, use `let!` to bind the result of a model step. Here `p` is an expression for the unknown probability.
Use `do!` to add the observation. The call to `build` runs the steps and returns a model. Sampling starts only when
you call `SamplePrior` or `Sample`.

```fsharp
open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let counts = Response.Binomial(ReadOnlySpan<int>([| 6 |]), 9)
let model =
    bayes {
        let! p = parameter "p" (Beta(1., 1.))
        do! observeSuccesses "water" (new Binomial(p)) counts
    }
    |> build

let prior = model.SamplePrior(20000, 1UL)
let before = model.Simulate(prior, 2UL).["water"].Draws()
let options = NutsOptions(3UL, Chains = 4, Draws = 2000)
let fit = model.Sample(options)
let summary = fit["p"].Summary()
let expected = model.PredictExpectedResponse(fit).["water"].Draws()
let after = model.Simulate(fit, 4UL).["water"].Draws()
printfn "Divergences %d, R-hat %f, mean p %f" fit.Divergences summary.RankNormalizedRHat summary.Mean
printfn "Mean hits before observing the data %.2f" (Array.average before)
printfn "Posterior mean of 9p %.2f, mean replicated hits %.2f" (Array.average expected) (Array.average after)
```

`SamplePrior` ignores the observed count. In `before`, all ten counts from 0 through 9 are equally likely. The fit uses
the observation. Starting from the uniform Beta(1, 1) prior, add six successes to the first shape and three failures to
the second. The posterior is Beta(7, 4), with mean 7 / (7 + 4) = 7/11.

For each draw of `p`, `expected` gives the mean number of hits, 9p. The corresponding entry in `after` is a whole
number from nine new tosses at that probability. Both arrays should average about 63/11, but `after` also includes
the variation from one set of tosses to the next.

The No-U-Turn Sampler (NUTS) explores the posterior by taking a series of small steps. The
[target acceptance](#choose-a-target-acceptance) defaults to 0.9. Check [sampling diagnostics][core-convergence]
before using the draws. Run the [Globe sample][globe] or see the [executable checks][globe-tests].

The examples below reuse the `open` declarations from this example. Each model has its own parameters. Keep expressions
such as `p` in the model that declared them.

The [multilevel QuickStart][quickstart] compares [four success rates][group-rates]. Compare the first fitted group's
`rate[0]` with `zeroRate` at the average log odds. For `newRate`, draw one new group per posterior draw. For
`populationRate`, average over groups within each draw before taking the interval. The program also averages the rates
over [a population of trials that you choose][reference-population]. Last, it compares the prior and posterior chances
of zero or ten successes in ten trials in the same new group.

[GrowthCurve][growth-curve] fits a smooth curve to test scores. [Updating][updating] predicts a new child's
score after each visit and compares the last update with a joint refit. [CustomDistribution][custom] estimates a
sensor's bias and the noise in a single reading. [Rethinking][rethinking] translates models from *Statistical
Rethinking*.

[ChangeYear][change-year] sums over the possible years of a change in the accident rate. [NormalMixture][normal-mixture]
sums over two possible instruments for each reading. Both scripts use `addLogDensity` and record the conditional
probabilities with `deterministic`.

Run the scripts from the root of the repository with F# Interactive, which comes with the .NET SDK. The first run
builds the local libraries. Later runs rebuild them as needed.

```shell
dotnet fsi bayesian/samples/QuickStart/QuickStart.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/QuickStart/QuickStart.fsx` directly.

## How much does the prior matter?

Fit the same zero measurement with two levels of uncertainty. The prior and the measurement agree about the mean.
Changing their relative strength changes the spread of the posterior.

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

for sd in [ 10.; 0.1 ] do
    let model =
        bayes {
            let! mu = parameter "mu" (Normal(0., 1.))
            do! observeValues "y" (Normal(mu, sd)) [| 0. |]
        }
        |> build

    let fit = model.Sample(NutsOptions(435UL, Chains = 2, Warmup = 250, Draws = 200))
    let result = model.Sensitivity(fit, priorNames = [| "mu" |])
    for changed in [ result.WeakerPrior; result.StrongerPrior; result.WeakerLikelihood; result.StrongerLikelihood ] do
        let check = changed.UpdateDiagnostics.WeightCheck
        printfn "Pareto k = %.2f, passed = %b" check.ParetoK check.Passed

    for row in result.Quantities do
        printfn "%s  prior %.3f  likelihood %.3f" row.Name row.Prior row.Likelihood
```

The likelihood measures how well each possible mean explains the measurement. `Sensitivity` raises the prior density
and the likelihood in turn to powers of 0.99 and 1.01. It reuses the original draws, giving them different weights.
Check that `Passed` is true for all four sets of weights before interpreting the scores.

A larger score means that the posterior distribution changes more. With a measurement standard deviation of 10, the
prior score should exceed 0.05 and the likelihood score should be below 0.01. With 0.1 the scores switch places.
If both are high, check whether the prior and the data disagree. See the
[C# example and interpretation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#how-much-does-the-prior-matter).

Use `let logs = model.LogPrior(fit)` to get the log densities on the declared scale. For the first draw of the first
chain, set `let index = System.ReadOnlySpan<nativeint>([| 0n; 0n |])` and read `logs.Total[index]` or `logs["mu"][index]`.
Omit `priorNames` to scale all priors or select a subset from `logs.Names` to leave group effects unchanged.

## Fit several measurements together

Give each person one row and each measurement one column. The model below estimates the means, standard deviations
and correlation of two measurements. The second row contributes only the density of the first measurement.

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let data = array2D [ [ 0.2; 1.1 ]; [ -0.4; nan ]; [ 0.7; 0.3 ] ]
let model =
    bayes {
        let columns = Dimension("measurement", 2)
        let! mean = parameterOn "mean" columns (Normal(0., 2.))
        let! sd = parameterOn "sd" columns (HalfNormal 1.)
        let! r = correlationMatrix "r" 2 (CorrelationPrior.Lkj 2.)
        let pair = MultivariateNormal(mean, r, sd)
        do! observeMultivariateNormal "pair" pair data
        do! outcomeMultivariateNormal "next" pair 1
    }
    |> build
```

`observeMultivariateNormal` copies the matrix when it creates the step. `LogLikelihood` gives one value per row.
`Simulate` draws complete rows, with both measurements of the first person followed by both of the second and so on.
For a factor model use [loadings and residual variances](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-several-measurements-together).

## Simulate a mediator and an outcome

In [Mediation][mediation], raising A can change D directly and through M. The fit uses the measured M. For a new
scenario, take all five coefficients from one `JointDraw`, simulate M once and use it in D. Pass `Some 1.` to set
M to 1 instead. These calls use the sample's `simulate` function and reuse the same outcome noise.

```fsharp
let low = simulate fit 0. 2 None
let high = simulate fit 1. 2 None
let heldLow = simulate fit 0. 2 (Some 1.)
let heldHigh = simulate fit 1. 2 (Some 1.)
let total = meanD high - meanD low
let direct = meanD heldHigh - meanD heldLow
```

See the [equations and causal assumptions][core-mediation] for the difference between setting M and observing it.

## Compose model fragments

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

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
        do! scope "future" (outcomeValues "reading" distribution 1)
    }

let model = build program
let posterior = model.Sample(NutsOptions(42UL))
let means = posterior["sensor.mu"].Draws()
let next = model.Simulate(posterior, 43UL).["future.reading"].Draws()
```

`observeValues` adds evidence. The scoped `outcomeValues` declares a future reading from the same sensor without adding
evidence. Each simulated reading in `next` includes noise around the corresponding value in `means`.

A `Step<'T>` runs in a `ModelScope` and returns a value of type `'T`. Each `build` creates a fresh model. Bind once
with `let!` to share a parameter. Run the same step under different scopes to declare distinct parameters. Scopes
prefix the names, as in `sensor.mu`. Parameters in different scopes can still depend on a shared quantity.

Use `return` to give a component a result and `return!` to pass on another step's result. An ordinary F# `if` can
control an optional declaration at build time. At that point an unknown parameter is still a symbolic expression,
so you cannot use its numerical value in the condition.

Steps that take data arrays, such as `observeValues` and `approximateGaussianProcess`, copy them when the step is
created. Inside a delayed `bayes` body this happens at build time. Copy mutable data before creating the program if
subsequent builds should see the same values.

`observeValues` takes any continuous distribution and an array of floats. Each value must be one that the distribution can
give. For example, a `Beta` value is more than 0 and less than 1. See the [limits of each
distribution][core-continuous].

Use `observeNumeric` for an array of another number type, such as `int` or `decimal`. It converts each value to a float
when the program is built, which can round. See [other number types][core-numbers].

```fsharp
let counts =
    bayes {
        let! mean = parameter "mean" (Normal(0., 10.))
        do! observeNumeric "counts" (Normal(mean, 1.)) [| 3; 5; 4 |]
    }
```

### Repeat a declaration and use the results after the fit

Use `for` inside `bayes` to repeat a body that returns nothing. End the body with `do!` or `return ()`. Use
`Step.traverse` to run a component for each item and get an array of the results. Both run the items in order, so the
model is the same as one written out in full.

```fsharp
let struct (model, (usual, noise)) =
    bayes {
        let! usual = parameter "usual" (normal 0. 2.)
        let! noise = parameter "noise" (halfNormal 1.)
        let! shifts = Step.traverse (fun name -> parameter name (normal 0. 1.)) [ "left"; "right" ]
        for i, observed in [ 0, [| 0.3; 0.1 |]; 1, [| -0.4; 0.2 |] ] do
            do! observeValues $"sensor {i}" (normal (usual + shifts[i]) noise) observed
        return usual, noise
    }
    |> buildWith

let fit = model.Sample(NutsOptions 7UL)
model.Outcome("usual reading", normal usual noise, 1)
let expected = model.PredictExpectedResponse(fit).["usual reading"].Draws()
```

`build` takes a program that returns nothing. `buildWith` also returns the result of the program. Here that is two
expressions, which `Outcome` uses after the fit. See an [example in both languages][loops].

## Priors

`parameter` takes any continuous distribution and declares one value. The built-in distributions are `Normal`, `HalfNormal`,
`LogNormal`, `Beta`, `Uniform`, `Gamma`, `Exponential`, `StudentT` and `HalfStudentT`. `parameterOn` declares one value
per element of a named dimension, and `parameterBy` one per fitted group. Inputs can be floats or expressions, except
that `Uniform` takes two fixed finite floats in increasing order. Use `parameter "sigma" (Uniform(0., 50.))`
for a scale between 0 and 50. With `observeValues`, both endpoints are allowed.

```fsharp
let spreads =
    bayes {
        let! common = parameter "common" (HalfNormal 1.)
        return! parameterOn "spread" (Dimension("site", 3)) (HalfNormal common)
    }
```

To show names in a summary, give the dimension one name per element, such as
`Dimension("site", [| "Leeds"; "York"; "Hull" |])`. The first line for `spread` is then `spread[Leeds]`. `parameterBy`
shows the group keys. See [Name the elements in a summary][core-names].

- If an input has the same element names as the new parameter in another order, building the model throws an
  `ArgumentException`. Group keys count as names. To change the order, look up the elements in the new order, as in
  `level[order]`. `coefficients` pairs inputs with the columns by position and compares no names. See
  [Pair the inputs of a distribution][core-pairs].
- To choose between two kinds of prior, give the type of the result:
  `let prior: RealDistribution = if wide then HalfNormal 5. else LogNormal(0., 1.)`. The same applies to data.
- A distribution of counts, such as `BetaBinomial`, cannot be a prior. That does not compile.

### Use arithmetic in a distribution

The distributions that take floats or expressions also have functions with lowercase names, such as `normal`,
`halfNormal` and `poisson`. Each argument can be a float, an expression or a calculation, in any mix.

```fsharp
let line (x: float array) (y: float array) =
    bayes {
        let! a = parameter "a" (normal 0. 1.)
        let! b = parameter "b" (normal 0. 1.)
        let! sd = parameter "sd" (halfNormal 1.)
        do! observeValues "y" (normal (a + b * x) (2. * sd)) y
    }
```

- The constructors take a float or an expression, as in `Normal(mean, 1.)`, but not a calculation. `Normal(a + b, 1.)`
  does not compile, because F# looks for an addition that returns a `DistributionInput`.
- Write a whole number as a float, `0.` and not `0`.
- To pass a calculation to another method that takes a `DistributionInput`, convert it, as in
  `Beta.FromMeanAndConcentration(DistributionInput.FromExpr(a / b), 8.)`.
- A helper such as `let spread scale = halfNormal scale` takes either floats or expressions, whichever its first call
  uses. Write `let inline spread scale = halfNormal scale` to accept both.
- A parameter that you name `beta` or `gamma` hides the function of that name for the rest of the block. Write
  `ModelDistributions.beta 2. 8.` to reach it.

## Define a distribution

The [sensor sample][custom] uses a custom normal distribution for both the bias and the measurement errors. It
also defines an exponential prior for the noise standard deviation. Run it from the repository root and compare
the `Expected` and `Simulated` rows in [the output][custom-guide].

```shell
dotnet fsi bayesian/samples/CustomDistribution/CustomDistribution.fsx
```

Use `CustomDistribution` with `parameter`, `observeValues` and `outcomeValues`. The formula gives the log density of
one value, including constants. For this exponential prior with rate 1, the model adds the log Jacobian for the
positive support. The draw function uses `ExponentialDistribution` from `Axiotypic.Statistics.Distributions`.

```fsharp
open Axiotypic.Statistics.Distributions

let noisePrior =
    let generator = ExponentialDistribution 1.
    CustomDistribution(
        "My exponential",
        DistributionSupport.Positive,
        [||],
        (fun x _ -> -x),
        draw = (fun _ rng -> generator.Sample(rng)),
        mean = Expr.FromDouble 1.
    )

let example =
    bayes {
        let! sd = parameter "sd" noisePrior
        do! observeValues "y" (Normal(0., sd)) [| 0.2; -0.3; 0.9 |]
    }
    |> build
```

See [Define a distribution][core-custom] for a normal distribution in both languages, optional draws and means,
and `observeLogLikelihoods` for an expression with one score per row. For counts without a known limit, pass a
[`CustomCountDistribution`][core-custom-counts] to `observeCounts` and `outcomeCounts`. A call to `addLogDensity` prevents
prior sampling for the whole model and supplies no scores.

## Log-normal and beta priors

`LogNormal` takes the mean and standard deviation of the logarithm. `Beta` and `BetaBinomial` take shapes α and β.
Their `FromMeanAndConcentration` methods take a mean probability m strictly between 0 and 1 and a positive concentration
k = α + β. The shapes are m k and (1 − m) k, so `Beta.FromMeanAndConcentration(0.25, 8.)` gives `Beta(2., 6.)`.

In this example `observeSuccesses` fits counts of successes that vary more than a binomial allows. The response holds
the number of trials in each row.

```fsharp
open Axiotypic.Statistics.Modeling

let passes (counts: BinomialResponse) =
    bayes {
        let! rate = parameter "rate" (Beta.FromMeanAndConcentration(0.25, 8.))
        let! size = parameter "size" (LogNormal(1., 1.))
        do! observeSuccesses "passes" (BetaBinomial.FromMeanAndConcentration(rate, size)) counts
    }
```

See the guides to [log-normal and beta priors][core-priors] and the [beta-binomial distribution][core-beta-binomial].

## Counts in several categories

Use `dirichletMultinomial` with one shape expression per category. Pass the table to `observeCategories` and the totals
of future rows to `outcomeCategories`. The [C# and F# example][core-categories] shows how to set the mean proportions
and the concentration, then read predictions in row order.

## Binomial counts with any probability

For binomial regression, `observe` calculates the success probability from the predictors and coefficients.
With `observeSuccesses` you can use any expression for that probability. If you have the log odds `x`, use
`Functions.Logistic x` to get 1 / (1 + exp(−x)). This form lets the model use the log odds directly when a probability
is close to 0 or 1.

In this example the probability is 0.5 at the middle dose. The positive slope makes it increase with dose.

```fsharp
let cures (doses: Expr) (counts: BinomialResponse) =
    bayes {
        let! middle = parameter "middle" (Normal(2., 1.))
        let! slope = parameter "slope" (LogNormal(0., 0.5))
        do! observeSuccesses "cured" (Binomial(Functions.Logistic(slope * (doses - middle)))) counts
    }
```

See the [limits at 0 and 1][core-probability].

The [formula factories][modeling] `Formula` and `SeriesFormula` also have a `Binomial` and a `Poisson`, which make a
response from counts. F# uses the ones that you open last:

- If you open the factory last, write `binomial p` or `poisson rate` for the distribution. `new Binomial(p)` and
  `new Poisson(rate)` also work.
- If you open `Axiotypic.Statistics.Bayesian` last, write `SeriesFormula.Binomial(successes, trials)` or
  `SeriesFormula.Poisson(counts)` for the response.

## Counts with any rate

`observeCounts` fits counts that have no fixed upper limit. Supply the expected count for each row. If you have its
logarithm `x`, use `Functions.Exp x` to recover the expected count.

```fsharp
let detections (strength: Expr) (counts: PoissonResponse) =
    bayes {
        let! background = parameter "background" (HalfNormal 5.)
        let! gain = parameter "gain" (HalfNormal 5.)
        do! observeCounts "events" (poisson (background + gain * strength)) counts
    }
```

For counts that vary more than a Poisson model allows, use `NegativeBinomial(mean, precision)` with the same
counts. Its variance is `mean + mean² / precision`.

```fsharp
let visits (events: PoissonResponse) =
    bayes {
        let! mean = parameter "mean" (Gamma(2., 1.))
        let! precision = parameter "precision" (Exponential(rate = 0.5))
        do! observeCounts "events" (NegativeBinomial(mean, precision)) events
    }
```

When a table hides counts from 1 through 9, use `observeCountRanges` with `Poisson` or `NegativeBinomial`. A single
argument to `CountRange` gives an exact count. Each row contributes one log likelihood.

```fsharp
let hidden = CountRange(1, 9)
let districts =
    bayes {
        let! rate = parameter "rate" (LogNormal(1., 1.))
        do! observeCountRanges "cases" (NegativeBinomial(rate, 2.)) [| CountRange 0; hidden; CountRange 12 |]
    }
    |> build
```

`Simulate` draws the count itself. Use `hidden.Contains` to check whether the table would hide a simulated count.
See [rates of 0 and below][core-rate].

## Smooth curves

A Gaussian process gives a prior distribution over curves. The length scale controls how far apart two inputs can be
and still have similar values. The variance describes how much a curve can vary around its mean at one input.

- Use `gaussianProcess` to fit curve values at a set of inputs. Include any prediction points when declaring the curve.
- Use `observeGaussianProcess` for normal measurement errors when you want to average over the possible curves. The
  measurements contribute one joint likelihood. Pass the noise **variance**, so a standard deviation of 0.2 gives 0.04.
- Use `approximateGaussianProcess` to represent the curve with a fixed number of sine waves. Leave room around the
  data and the prediction points because the curve is zero at the ends of the interval.

Here two measurements at time 2 share one curve value. The model gives each its own measurement error with standard
deviation 1. Squaring `sd` gives the variance for the curve.

```fsharp
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.GaussianProcesses

let basis = HilbertSpaceBasis(center = 5., halfWidth = 19., count = 16)
let curve =
    bayes {
        let! length = parameter "length" (logNormal (log 4.) 0.25)
        let! sd = parameter "sd" (HalfNormal 1.)
        let! trend = approximateGaussianProcess "trend" [| 0.; 2.; 2.; 4.; 10. |] basis length (sd * sd)
        do! observeValues "y" (Normal(trend.Values, Expr.Constant 1.)) [| 0.2; 0.5; 0.1; 1.1; 0.4 |]
    }

let draws = (build curve).Sample(NutsOptions(42UL))
let predictions = draws.PredictCurve("trend", ReadOnlySpan<float> [| 1.; 3. |])
let atOne = predictions["trend"].Draws(0)
```

`atOne` holds the curve value at time 1 for each draw, without new measurement noise. Use `FittedCurve` for an
[update][core-curve-update]. See [how to choose the basis][core-basis].

## Varying intercepts and slopes

Suppose each school has its own intercept and slope. The intercept is the starting level and the slope is the
change per unit of the predictor, both on the scale of the linear predictor. A positive correlation means schools
with higher intercepts tend to have steeper slopes.

This component takes a binomial or Poisson specification with a single block of correlated school effects. Give the
intercept and slope deviations one scale prior each and use a joint prior for their correlation.

```fsharp
open Axiotypic.Statistics.Modeling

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

To use group effects and your own contribution together, call `observeWith` with an `ObservationOptions` record. It also
holds the standard deviation of a Gaussian response.

```fsharp
let schoolsWithDose (spec: RegressionSpec) (dose: float array) =
    bayes {
        let! coefficients = coefficients "beta" spec.Design.Schema (normal 0. 1.)
        let! slope = parameter "dose" (normal 0. 1.)
        let! school = groupEffects "school" spec.Varying[0] (GaussianGroupPrior.Diagonal(halfNormal 1.))
        let options =
            { ObservationOptions.Default with
                AdditionalPredictor = Some(slope * dose)
                Varying = [| school |] }
        do! observeWith "y" spec coefficients options
    }
```

See the [full school example][schools], [public signatures][signatures] and [executable checks][tests]. Use
`Step.ofFunc` and `Step.toFunc` to share components with C# as `Func<ModelScope, 'T>`.

## Choose a target acceptance

During warmup, the sampler adjusts its step size to approach a target acceptance rate. Start at 0.9. A divergence
means that a numerical trajectory became unreliable. If divergences occur after warmup, try 0.95. A higher target
usually gives smaller steps, which can take longer and hit the depth limit more often. If fits are consistently
reliable, compare 0.8 for speed. With the model from the globe example, keep the seed and run lengths fixed while
changing the target.

```fsharp
let compareTarget seed target =
    let settings = NutsOptions(seed, Chains = 4, Warmup = 500, Draws = 1000, TargetAcceptance = target)
    let draws = model.Sample(settings)
    printfn "%O" (draws.CheckSampling())
    draws

let original = compareTarget 412UL 0.9
let trial = compareTarget 412UL 0.95
```

Repeat with several matched seeds and starts. Check that divergences fall without new depth, energy, R-hat or ESS
warnings. Compare means and tail probabilities with a reference when possible, allowing for Monte Carlo error.
For reliable fits, compare bulk and tail ESS per second for the quantities you need. The observed acceptance can
differ from the target.

If warnings persist or estimates shift, rescale predictors with very different units. For weakly informed groups,
try noncentered effects, multiplying standard normal deviations by the group scale. The [C# guide][core-target]
links to the experiments. Pin the target for an existing analysis, for example `TargetAcceptance = 0.8` for the
former default. Changing the target can change the draws even with the same seed. Saved fits record the setting.

## Check the sampler

Use `posterior` from the [sensor example](#compose-model-fragments). Start with `CheckSampling()`. Read both the
warnings in `Findings` and the checks that could not run in `Unavailable`.

```fsharp
let standard = posterior.CheckSampling()
standard.Findings |> Seq.iter (printfn "%O")
standard.Unavailable |> Seq.iter (printfn "%O")
let sensitivity = posterior.CheckSampling(SamplingCheckOptions(maxRHat = 1.02))
```

Each chain is a sequence of draws. Rank R-hat splits each chain in half and uses the ranks of the draws to check for
differences in location and spread. A value above 1.01 calls for investigation. It does not say how far your estimate
is from the truth. Checking many quantities gives more chances for a warning, especially if they move independently.

If R-hat is the only warning, **run longer first** with several independent starts. Compare chain ranks, estimates
and tail probabilities. If disagreement persists, inspect the starts, scales and parameterization. Investigate
divergences, depth hits and low E-BFMI separately. Even chains that agree can miss the same mode.

Successive draws can be correlated. The effective sample size (ESS) estimates how many independent draws would give
similar precision. Bulk ESS measures sampling in the main part of the distribution. Tail ESS focuses on the extremes.
The default minimum ESS rises with the number of chains. Monte Carlo error measures the uncertainty in an estimate
from using a finite number of draws.

**Keep the [default of 1.01][rhat-decision] for routine use.** Among [256 NUTS controls][rhat-study], raising
the limit to 1.02 cleared warnings on six accurate fits. It also let five more inaccurate fits pass all checks.

A tighter limit can help when small differences between chains matter. For an exploratory comparison, the second
call above shows which larger discrepancies remain at 1.02. Choose a limit in advance, justify it against the
precision you need and keep the default findings visible.

[rhat-study]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/bayesian-rhat/README.md
[rhat-decision]: https://github.com/axiotypic/axiotypic-dotnet/issues/949

The sampler tracks an energy for each draw. The energy-based fraction of missing information (E-BFMI) compares
changes in energy between successive draws with its variation over the whole chain. A low value can indicate that
the chain explores the tails slowly. By default, `CheckSampling()` warns below 0.3.

```fsharp
for chain in 0 .. posterior.Chains - 1 do
    printfn $"Chain {chain}: E-BFMI = {posterior.Ebfmi chain:F2}"
```

See
[what to try](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md#check-that-the-chains-reach-the-edges).

## Reweight draws

Give `Reweight` a function of one joint draw. For example, suppose another instrument measures the sensor mean as 0.5
with a known standard deviation of 1.

```fsharp
let updated =
    posterior.Reweight(fun draw ->
        let error = 0.5 - draw["sensor.mu"]
        -0.5 * error * error)

let check = updated.UpdateDiagnostics.WeightCheck
```

The function returns the log likelihood of the new reading up to an additive constant. A draw with a mean near 0.5
gets more weight than one with a mean far from 0.5. The constant cancels when the weights are divided by their sum.

If you already have a tensor of log ratios in chain and draw order, pass it to `ReweightLogRatios`. Both methods
accept `smooth = false` and a `cancellationToken`. See the [weight checks][core-weights] before using the result.

## Supply log likelihoods and check calibration

Leave-one-out cross-validation (LOO) asks how well a model predicts each unit when fitted without it. A unit can be
a single observation or a whole group, depending on what you want to predict. The widely applicable information
criterion (WAIC) also estimates predictive accuracy from the fitted draws.

Use `PointwiseLogLikelihood.FromValues` with finite log likelihoods in chain, draw and unit order. For
[integrated scores][core-groups], pass one joint term per group in first-appearance order and the original data and
group keys in row order. The C# example shows how to average over one new effect shared by all rows of a group.

```fsharp
open System
open System.Numerics.Tensors

let scoreGroups (fit: Posterior) (y: float[]) (keys: int[]) (terms: float[]) (refits: (int * float) list) =
    let groups = Array.distinct keys |> Array.length
    let shape = ReadOnlySpan [| nativeint fit.Chains; nativeint fit.Draws; nativeint groups |]
    let joint = ReadOnlyTensorSpan<float>(terms, shape)
    let likelihood =
        PointwiseLogLikelihood.FromValues(
            fit, "y", LikelihoodKind.Density, joint, ReadOnlySpan y, groups = ReadOnlySpan keys)
    likelihood.Loo().WithExactRefits(readOnlyDict refits), likelihood.Waic()

let compare (reference: PredictiveScore) (candidate: PredictiveScore) =
    let result = ModelComparison.Compare(reference, candidate)
    result.ElpdDifference, result.HasExactRefits
```

Each refit pairs a group key with its log predictive density under a fit without that group. Check `IsExactRefit`
on each pointwise score. The [leave-one-out probability integral transform (LOO-PIT)][core-pit] locates each observed
value within its predictive distribution as a percentile. Use individual observations and simulated responses in the
same order as the likelihoods. For counts, randomize ties with an independent uniform draw per row.

```fsharp
let calibration (rows: PointwiseLogLikelihood) (simulated: float[]) (uniforms: float[]) =
    let shape = ReadOnlySpan [| nativeint rows.Source.Chains; nativeint rows.Source.Draws; nativeint rows.Units.Count |]
    let predictions = ReadOnlyTensorSpan<float>(simulated, shape)
    let pit = rows.LooPit(predictions, ReadOnlySpan uniforms)
    pit |> Seq.map (fun row -> row.Unit, row.Value, row.HasWarning)
```

Pass an empty array for `uniforms` with continuous data. Check warnings before interpreting the percentiles.

To compare any number of models, [rank them][core-ranking] and mix their predictions by the weights of the ranking:

```fsharp
let rank (scores: (string * PredictiveScore) list) (predictions: (string * Predictions) list) =
    let ranking = ModelRanking.Create(dict scores)
    printfn $"{ranking}"
    ranking.MixPredictions(dict predictions, 3UL)
```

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

To use LOO or WAIC after a reload, [save the log likelihoods][core-scores] with the draws. The file then has values that
can reveal the responses:

```fsharp
let saveScored path (model: Model) (fit: Posterior) =
    save path (fit.WithLogLikelihoods(model.LogLikelihood(fit, "y")))

let score path = (load path).LogLikelihood("y").Loo()
```

Use `effect[groups]` and `designColumn` with `loaded.BeginUpdate()` to [predict without the model][core-saving].
Saved group indices keep the fitted keys. Call `Map` on the typed index, such as a `GroupIndex<string>`, to associate
new rows with those keys before using `effect[groups]` or `byRow groups effect`. Each new row must use a known key.

You can also rebuild the model and use it with the reloaded draws. It must match the file.

```fsharp
open System

let predict (build: unit -> Model) (loaded: Posterior) =
    let model = build ()
    model.PredictGaussianProcess("y", loaded, ReadOnlySpan [| 0.25; 3. |], seed = Nullable 5UL)
```

[core]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md
[core-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md#predict-the-next-nine-tosses
[core-target]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Sampling.md#choose-a-target-acceptance
[core-convergence]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md
[globe]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Globe
[globe-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.FSharp.Tests/GlobeTests.fs
[quickstart]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/QuickStart.fsx
[group-rates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#which-group-does-the-rate-describe
[reference-population]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#average-over-a-reference-population
[growth-curve]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/GrowthCurve.fsx
[updating]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/Updating.fsx
[mediation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/Mediation.fsx
[rethinking]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Rethinking/README.md
[custom]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/CustomDistribution.fsx
[custom-guide]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/CustomDistribution/README.md#read-the-output
[change-year]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ChangeYear/ChangeYear.fsx
[normal-mixture]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/NormalMixture/NormalMixture.fsx
[core-mediation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Predictions.md#simulate-a-mediator-and-an-outcome
[core-continuous]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-continuous-data
[core-numbers]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#pass-other-number-types
[core-names]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#name-the-elements-in-a-summary
[core-pairs]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#pair-the-inputs-of-a-distribution
[core-custom]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md#define-a-distribution
[core-custom-counts]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md#define-a-distribution-of-counts
[core-priors]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#use-log-normal-and-beta-priors
[core-beta-binomial]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-counts-that-vary-more-than-a-binomial
[core-categories]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#divide-a-total-among-categories
[core-probability]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-counts-with-any-probability
[modeling]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Modeling/README.md
[core-rate]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-counts-with-any-rate
[core-curve-update]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md#predict-and-update-from-a-fitted-curve
[core-basis]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Curves.md#choose-the-interval-and-the-number-of-functions
[loops]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/bayesian-fsharp-api.md#loop-over-predictors-and-predict-after-the-fit
[schools]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/bayesian-fsharp-api.md
[signatures]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/Bayes.fsi
[tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.FSharp.Tests/BayesTests.fs
[core-scores]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Saved-draws.md#save-log-likelihoods-for-loo-and-waic
[core-weights]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Updates.md#supply-log-importance-ratios-directly
[core-groups]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md#score-an-entire-new-group
[core-ranking]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Model-comparison.md#rank-several-models
[core-pit]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Held-out-data.md#check-calibration-with-loo
[core-saving]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Saved-draws.md
