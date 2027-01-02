# Axiotypic.Statistics.Bayesian.FSharp

Use `bayes` to describe a statistical model in F#. A **prior** describes plausible values of an unknown quantity
before you see the data. A **likelihood** tells you how well each choice of values explains the observations.
Combine them to get the **posterior**, the distribution of the unknowns given the observations.

A model can have several unknowns. One **draw** gives a value for each of them together. To estimate the
probability that one exceeds another, compare them within each draw. For equally weighted draws, use the
fraction in which the first is larger.

This package brings in the [core library][core], `Axiotypic.Statistics.Bayesian`, which has no dependency on F#.
Versions 0.23.0 and 0.24.0 call the two packages `Axiotypic.Bayesian.FSharp` and `Axiotypic.Bayesian`. Earlier versions
do not include them.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Predict the next nine tosses

In [the globe example][core-globe], you catch a globe nine times. Your finger lands on water six times.
How many hits should you expect in nine more tosses? Assume independent tosses given a fixed probability p
of hitting water. Start with a uniform prior on p, so intervals of equal width have equal probability.

The `bayes { ... }` block is an F# computation expression. It describes steps to run when you build the model.

| F# code | What happens |
| --- | --- |
| `let! p = parameter "p" (beta 1. 1.)` | Declares the unknown and binds a symbolic expression for it. |
| `let hits = binomial p` | Gives the observation distribution a local name. |
| `do! observeSuccesses "water" hits counts` | Adds the observed count to the likelihood. |
| `build` | Runs the declarations in a fresh model. |
| `model.Sample(options)` | Generates approximate draws from the posterior. |

```fsharp
open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let counts = Response.Binomial(ReadOnlySpan<int>([| 6 |]), 9)
let model =
    bayes {
        let! p = parameter "p" (beta 1. 1.)
        let hits = binomial p
        do! observeSuccesses "water" hits counts
    }
    |> build

let prior = model.SamplePrior(20000, 1UL)
let before = model.Simulate(prior, 2UL).["water"].Summary()
let options = NutsOptions(3UL, Chains = 4, Draws = 2000)
let fit = model.Sample(options)
printfn "%O" (fit.CheckSampling())
let summary = fit["p"].Summary()
let expected = model.PredictExpectedResponse(fit).["water"].Summary()
let after = model.Simulate(fit, 4UL).["water"].Summary()
printfn "Divergences %d, R-hat %f, mean p %f" fit.Divergences summary.RankNormalizedRHat summary.Mean
printfn "Mean hits before observing the data %.2f" before.Mean
printfn "Posterior mean of 9p %.2f, mean replicated hits %.2f" expected.Mean after.Mean
```

The numbers ending in `UL` are random seeds. `SamplePrior` ignores the observed count. In `before`, all ten counts
from 0 through 9 are equally likely. Their mean is 4.5.

Six hits and three misses give a likelihood proportional to p⁶(1 − p)³. Each hit contributes a factor of p and
each miss a factor of 1 − p. Starting with Beta(1, 1), add six to the first shape and three to the second.
The result is Beta(7, 4), with mean 7 / (7 + 4) = 7/11. This gives a check on the sampled mean of p.

For each draw of `p`, `PredictExpectedResponse` gives the mean number of hits, 9p. `Simulate` gives a whole number from
nine new tosses at that probability. The means in `expected` and `after` should both be about 63/11, but `after` also
includes the variation from one set of tosses to the next. `Summary()` uses the weight of each draw. The weights are equal
here, but [an update changes them][core-update], and `ToArray() |> Array.average` would ignore them.

The No-U-Turn Sampler (NUTS) uses the slope of the log density to explore the posterior. This example runs
four sequences called chains. Each retains 2,000 draws after warm-up. Check [sampling diagnostics][core-convergence]
before interpreting them. The example prints this check before any estimate from the fit. The [target
acceptance](#choose-a-target-acceptance) defaults to 0.9.

Continue with the same fit. How much uncertainty remains about p, and how likely is it that p exceeds 0.5?

```fsharp
printfn "90%% credible interval %.3f to %.3f" summary.Lower summary.Upper
let chance = fit["p"].ProbabilityPrecision(fun p -> p > 0.5)
printfn "Probability %.3f, Monte Carlo standard error %.3f" chance.Estimate chance.MonteCarloStandardError
```

In one run, the 5th and 95th percentiles were about 0.401 and 0.849. This interval contains about 90% of the
posterior probability for p. The fraction of draws above 0.5 was 0.832. Its Monte Carlo standard error of 0.007
describes the variation in that estimate across repeated runs. More effective draws can reduce this error while
the uncertainty about p remains. Run the [Globe sample][globe] or see the [executable checks][globe-tests].

The examples below reuse the four `open` declarations above. Start each model in a separate module or F# Interactive
session unless a section refers to an earlier example. Keep expressions such as `p` with the model that declared them.

### Run a complete sample

The [multilevel QuickStart][quickstart] compares [four success rates][group-rates]. Compare the first fitted group's
`rate[0]` with `zeroRate` at the average log odds. For `newRate`, draw one new group per posterior draw. For
`populationRate`, average over groups within each draw before taking the interval. The program also averages the rates
over [a population of trials that you choose][reference-population]. Last, it compares the prior and posterior chances
of zero or ten successes in ten trials in the same new group.

[GrowthCurve][growth-curve] fits a smooth curve to test scores. [Updating][updating] predicts a new child's
score after each visit and compares the last update with a joint refit. [CustomDistribution][custom] estimates a
sensor's bias and the noise in a single reading. [Rethinking][rethinking] translates models from *Statistical
Rethinking*. [BehaviorModels][behavior-models] has models of forgetting, signal detection and learning from rewards.

[ItemResponse][item-response] estimates how hard each word is, how well it separates children and how able each child is.
It scores new children and looks for pairs of words that the model does not explain.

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

Suppose a sensor reads zero. Give its unknown mean a normal prior with mean zero and standard deviation 1.
Compare two possible measurement standard deviations, 10 and 0.1. Which matters more, the prior or the reading?

The posterior mean is zero in both cases. With a normal prior and a normal measurement, add the prior and
measurement precisions (reciprocals of variances). If the measurement standard deviation is s, the posterior
variance is 1 / (1 + 1/s²). That gives about 0.99 for the noisy reading and 0.0099 for the precise one.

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

The short runs illustrate the calculation. Check sampling before interpreting a fit. `Sensitivity` raises the
prior density and the likelihood in turn to powers of 0.99 and 1.01. The lower power weakens the influence of
that part of the model and the higher power strengthens it. The method reuses the original draws with different
weights. Check that `Passed` is true for all four sets of weights before interpreting the scores.

A larger score means that the posterior distribution changes more. With a measurement standard deviation of 10, the
prior score should exceed 0.05 and the likelihood score should be below 0.01. With 0.1 the scores switch places.
If both are high, check whether the prior and the data disagree. See the
[C# example and interpretation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#how-much-does-the-prior-matter).

Use `let logs = model.LogPrior(fit)` to get the log densities on the declared scale. For the first draw of the first
chain, set `let index = System.ReadOnlySpan<nativeint>([| 0n; 0n |])` and read `logs.Total[index]` or `logs["mu"][index]`.
Omit `priorNames` to scale all priors or select a subset from `logs.Names` to leave group effects unchanged.

## Fit several measurements together

Give each person one row and each measurement one column. The model below estimates the means, standard deviations
and correlation of two measurements. Here `nan` marks a missing reading. The second row contributes only the
density of the first measurement. Three rows illustrate how to specify the model. Estimating a correlation
reliably needs more complete pairs.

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

For two measurements, a positive correlation means that when the first reading is above its mean, the second
tends to be above its mean too. The LKJ prior with shape 2 favors correlations near zero. The covariance is the
correlation times the two standard deviations.

`observeMultivariateNormal` copies the matrix when it creates the step. `LogLikelihood` gives one value per row.
`Simulate` draws complete rows, with both measurements of the first person followed by both of the second and so on.
For a factor model use [loadings and residual variances](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-several-measurements-together).

## Simulate a mediator and an outcome

In [Mediation][mediation], raising A can change the outcome D directly and through a mediator M. Use the
sample's `fit`, `simulate` and `meanD` below. The fit uses the observed M. With `None`, the simulation generates
M once per joint draw of the coefficients and uses it to generate D. With `Some 1.`, it fixes M at 1. Reusing
the seed pairs the outcome noise across scenarios.

```fsharp
let low = simulate fit 0. 2 None
let high = simulate fit 1. 2 None
let heldLow = simulate fit 0. 2 (Some 1.)
let heldHigh = simulate fit 1. 2 (Some 1.)
let total = meanD high - meanD low
let direct = meanD heldHigh - meanD heldLow
```

The total change lets M respond to the new input. The direct change holds M fixed. See the
[equations and causal assumptions][core-mediation] for the difference between setting M and observing it.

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
let means = posterior["sensor.mu"].ToArray()
let next = model.Simulate(posterior, 43UL).["future.reading"].ToArray()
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
when the program is built, which can round. Here the integers are lengths measured to the nearest centimeter.
For a model of event counts, use `observeExactCounts`. See [other number types][core-numbers].

```fsharp
let lengths =
    bayes {
        let! mean = parameter "mean" (normal 0. 10.)
        do! observeNumeric "length" (normal mean 1.) [| 3; 5; 4 |]
    }
    |> build
```

### Repeat a declaration and use the results after the fit

Use `for` inside `bayes` to repeat a body that returns `unit`. End the body with `do!` or `return ()`.
Use `Step.traverse` to keep an array of the results in input order. It collects the items when you call
`Step.traverse` and runs the steps at build time. Inside `bayes` both happen at build time.

Here two sensors share a baseline and a noise level. The left and right sensors also have their own shifts.
Predict a reading with the shift set to zero.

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
let expected = model.PredictExpectedResponse(fit).["usual reading"].ToArray()
```

The `struct` pattern unpacks the pair returned by `buildWith`. Its first item is the model. Its second is the
ordinary F# pair of expressions returned by the program. Adding an `Outcome` leaves the fitted density unchanged.
Here `expected` contains the same values as `fit["usual"].ToArray()`. Use `Simulate` to include measurement noise.
See an [example in both languages][loops].

## Priors

`parameter` takes any continuous distribution and declares one value. The built-in distributions are `Normal`, `HalfNormal`,
`LogNormal`, `Beta`, `Uniform`, `Gamma`, `InverseGamma`, `Exponential`, `StudentT` and `HalfStudentT`. `parameterOn`
declares one value per element of a named dimension, and `parameterBy` one per fitted group. Inputs can be floats or
expressions, except that `Uniform` takes two fixed finite floats in increasing order. Use
`parameter "sigma" (Uniform(0., 50.))` for a scale between 0 and 50. With `observeValues`, both endpoints are allowed.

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
  `level[order]`. `coefficients` checks the order of prior inputs against one another and pairs them with design
  columns by position, without checking column names. See [Pair the inputs of a distribution][core-pairs].
- To choose between two kinds of prior, give the result a common type, as in
  `let prior: RealDistribution = if wide then HalfNormal 5. else LogNormal(0., 1.)`.
- The sampler needs continuous parameters. Use count distributions such as `BetaBinomial` for observations and
  predictions. For an unknown probability, use a continuous prior such as `beta 2. 6.`.

### Use arithmetic in a distribution

The distributions that take floats or expressions also have functions with lowercase names, such as `normal`,
`halfNormal` and `poisson`. Each argument can be a float, an expression or a calculation, in any mix.
For example, the line below has mean a + b x and residual standard deviation twice the parameter `sd`.

```fsharp
let line (x: float array) (y: float array) =
    bayes {
        let! a = parameter "a" (normal 0. 1.)
        let! b = parameter "b" (normal 0. 1.)
        let! sd = parameter "sd" (halfNormal 1.)
        do! observeValues "y" (normal (a + b * x) (2. * sd)) y
    }
```

- Prefer `normal (a + b) 1.` for arithmetic. In `Normal(a + b, 1.)`, F# can look for an addition that returns
  `DistributionInput`. You can also bind `let mean = a + b` first and call `Normal(mean, 1.)`.
- Write numeric constants as floats, for example `0.` and `1.`.
- To pass a calculation to another method that takes a `DistributionInput`, convert it, as in
  `Beta.FromMeanAndConcentration(DistributionInput.FromExpr(a / b), 8.)`.
- A helper such as `let spread scale = halfNormal scale` takes either floats or expressions, whichever its first call
  uses. Write `let inline spread scale = halfNormal scale` to accept both.
- A parameter that you name `beta` or `gamma` hides the function of that name for the rest of the block. Write
  `ModelDistributions.beta 2. 8.` to reach it.

### Choose the parameters of a distribution

| Example | How to read it |
| --- | --- |
| `normal 10. 2.` | Mean 10 and standard deviation 2 give variance 4. |
| `halfNormal 2.` | Take the absolute value of a normal draw with mean zero and standard deviation 2. |
| `logNormal 0. 1.` | The natural logarithm has mean zero and standard deviation 1. The median on the original scale is 1. |
| `studentT 4. 0. 1.` | Four degrees of freedom, center zero and scale 1 give variance 2 and heavier tails than a normal. |
| `halfStudentT 4. 1.` | Take the absolute value of a centered t draw. Large values are more plausible than with `halfNormal 1.`. |
| `gamma 6. 2.` | Divide shape 6 by rate 2 for a mean of 3. |
| `inverseGamma 3. 1.` | Take the reciprocal of a gamma draw with shape 3 and rate 1. The mean is 1 / (3 − 1) = 0.5. |
| `exponential 4.` | With four events per hour, the average wait is 1/4 hour. |
| `beta 2. 6.` | A probability with mean 2 / (2 + 6) = 0.25. |
| `binomial 0.25` | Each trial has probability 0.25 of success. The response supplies the number of trials. |
| `betaBinomial 2. 6.` | Each row has its own probability drawn from Beta(2, 6). Trials within that row share it. |
| `poisson 6.` | The expected count and the variance are both 6. |
| `negativeBinomial 6. 3.` | Mean 6 and precision 3 give variance 6 + 6² / 3 = 18. |

## Define a distribution

The [sensor sample][custom] uses a custom normal distribution for both the bias and the measurement errors. It
also defines an exponential prior for the noise standard deviation. Run it from the repository root and compare
the `Expected` and `Simulated` rows in [the output][custom-guide].

```shell
dotnet fsi bayesian/samples/CustomDistribution/CustomDistribution.fsx
```

Use `CustomDistribution` with `parameter`, `observeValues` and `outcomeValues`. The formula gives the log density of
one value, including constants. With rate 1 the exponential density at x is exp(−x), so the log density is −x.
Internally the sampler uses z = ln(x) to keep x positive. Since the derivative of exp(z) is exp(z), the model
adds z to the log density to account for this change of variable. Supply just `-x` in the formula. The draw
function uses `ExponentialDistribution` from `Axiotypic.Statistics.Distributions`.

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

See [Define a distribution][core-custom] for a normal distribution in both languages, optional draws and means, and
`observeLogLikelihoods` for an expression with one score per row. If the rows count successes in known numbers of
trials, use `observeLogLikelihoodsWithTrials`, so that you can compare the model with a binomial one. For counts without
a known limit, pass a [`CustomCountDistribution`][core-custom-counts] to `observeExactCounts` and `outcomeCounts`. A
call to `addLogDensity` prevents prior sampling for the whole model. The added factor has no separate observation
scores.

## Log-normal and beta priors

`LogNormal` takes the mean and standard deviation of the logarithm. `Beta` and `BetaBinomial` take shapes α and β.
Their `FromMeanAndConcentration` methods take a mean probability m strictly between 0 and 1 and a positive concentration
k = α + β. The shapes are m k and (1 − m) k, so `Beta.FromMeanAndConcentration(0.25, 8.)` gives `Beta(2., 6.)`.

In this example `rate` is the mean success probability across rows. Each row gets a probability of its own.
The concentration `size` controls how tightly these probabilities cluster around `rate`. Sharing one probability
within a row allows extra variation in success counts. The response holds the number of trials in each row.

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

Suppose each voter chooses one of three options. Each row holds the counts from one poll. The proportions can
vary between polls. The Dirichlet distribution describes the three probabilities, which sum to 1. Given those
probabilities, the counts have a multinomial distribution.

```fsharp
let polls = [| [| 3; 4; 3 |]; [| 5; 1; 4 |] |]
let counts = Response.Multinomial(ReadOnlySpan<int array> polls)
let model =
    bayes {
        let! k = parameter "k" (logNormal 1. 0.5)
        let votes = dirichletMultinomial [| 0.3 * k; 0.4 * k; 0.3 * k |]
        do! observeCategories "polls" votes counts
        do! outcomeCategories "next" votes [| 20 |]
    }
    |> build

let fit = model.Sample(NutsOptions 42UL)
let expected = model.PredictExpectedResponse(fit).["next"]
let simulated = model.Simulate(fit, 43UL).["next"]
let second = simulated.ToArray(1)
```

Divide each shape by the sum k to get its mean proportion. Here these are 0.3, 0.4 and 0.3. The fit estimates
how much proportions vary. Expected counts are 6, 8 and 6. Simulated counts vary but always sum to 20.
`second` holds the counts for the second option. See [how to read several rows][core-categories].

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
response from counts. In a scope where the names overlap, the order of the `open` declarations matters.

- If you open the factory last, write `binomial p` or `poisson rate` for the distribution. `new Binomial(p)` and
  `new Poisson(rate)` also work.
- If you open `Axiotypic.Statistics.Bayesian` last, write `SeriesFormula.Binomial(successes, trials)` or
  `SeriesFormula.Poisson(counts)` for the response.

### Set a prior through probabilities

For a logistic regression, it may be easier to judge success probabilities at two doses than to choose a
prior for a slope in log odds per unit of dose. Choose one profile per coefficient. A profile is a row of
predictors. The rows must be linearly independent so that their log odds determine the coefficients.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics.Distributions

let doses = [| 10.; 20.; 30. |]
let design = DesignMatrixBuilder().Intercept().Continuous<float>("dose", doses, Center.Mean).Build()
let profiles = DataFrame()
profiles.Add(Series.Create([| 10.; 30. |], name = "dose"))
let anchors = design.Schema.Transform profiles
let chances = [| BetaDistribution(2., 5.); BetaDistribution(5., 2.) |]
let prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(anchors, ReadOnlySpan chances))
let response = Response.Binomial(ReadOnlySpan [| 2; 3; 5 |], 6)
let spec = RegressionSpec(design, response, Link.Logit)
let model =
    bayes {
        let! beta = coefficientsFromProbabilities "beta" prior
        do! observe "passed" spec beta
    }
    |> build
```

The two beta distributions describe independent beliefs about the probabilities at 10 and 30. Their means are
2/7 and 5/7. The design subtracts 20 from each dose. For any pair of probabilities, the intercept is the average
of their log odds. The slope is the change in log odds divided by 20. The observations still have six trials
each. The priors add no rows.

## Counts with any rate

Use `observeExactCounts` for an array of counts with no fixed upper limit. If you already have a `PoissonResponse`, use
`observeCounts`. Both give the same model, and the distribution you pass chooses the likelihood. For successes in a known
number of trials, use `observeSuccesses`, because a count cannot exceed its trials.

Supply a nonnegative expected count for each row. Multiply a rate per hour by the number of hours. If you have the
logarithm `x` of the expected count, use `Functions.Exp x` to recover it. The example below assumes nonnegative signal
strength.

```fsharp
let detections (strength: Expr) (counts: int array) =
    bayes {
        let! background = parameter "background" (HalfNormal 5.)
        let! gain = parameter "gain" (HalfNormal 5.)
        do! observeExactCounts "events" (poisson (background + gain * strength)) counts
    }
```

For counts that vary more than a Poisson model allows, use `NegativeBinomial(mean, precision)` with the same
counts. Its variance is `mean + mean² / precision`. `Gamma` takes a rate. For a scale, use `Gamma.FromShapeAndScale`. See
[how the names compare with PyMC, R and SciPy][core-rate-or-scale].

```fsharp
let visits (events: int array) =
    bayes {
        let! mean = parameter "mean" (Gamma(shape = 2., rate = 1.))
        let! precision = parameter "precision" (Exponential(rate = 0.5))
        do! observeExactCounts "events" (NegativeBinomial(mean = mean, precision = precision)) events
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

// Inputs from 0 to 10, and length scales from 2.5 to 6.5
let basis = HilbertSpaceBasis.ForLengthScales(0., 10., 2.5, 6.5)
let curve =
    bayes {
        let! length = parameter "length" (inverseGamma 17. 65.)
        let! sd = parameter "sd" (HalfNormal 1.)
        let! trend = approximateGaussianProcess "trend" [| 0.; 2.; 2.; 4.; 10. |] basis length (sd * sd)
        do! observeValues "y" (Normal(trend.Values, Expr.Constant 1.)) [| 0.2; 0.5; 0.1; 1.1; 0.4 |]
    }

let draws = (build curve).Sample(NutsOptions(42UL))
let predictions = draws.PredictCurve("trend", ReadOnlySpan<float> [| 1.; 3. |])
let atOne = predictions["trend"].ToArray(0)
```

`atOne` holds the curve value at time 1 for each draw, without new measurement noise. Use `FittedCurve` for an
[update][core-curve-update]. See [how to choose the basis][core-basis].

## Varying intercepts and slopes

Suppose each school has its own intercept and slope. The intercept is the starting level and the slope is the
change per unit of the predictor, both on the scale of the linear predictor. A positive correlation means schools
with higher intercepts tend to have steeper slopes.

This component takes a binomial or Poisson specification with a single block of correlated school effects. Give
the intercept and slope deviations one scale prior each and use a joint prior for their correlation. The schools
share a distribution of deviations, so a school with little data borrows information from the others. This is
called partial pooling.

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

Try the component on six illustrative rows. The ages are measured in years from a reference age. The same
line appears twice, once for the population and once for the deviations by school. Inspect the prior before fitting.

```fsharp
open Axiotypic.DataFrames
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let levels = CategorySet<string>([| "A"; "B"; "C" |])
let school = Series.Create([| "B"; "A"; "C"; "B"; "C"; "A" |], name = "school", categories = levels)
let age = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age")
let hits = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "hits")
let line = Intercept + Effect age
let spec = Binomial(hits, 10).On(line + Varying(line, school))
let model = schools spec |> build
let prior = model.SamplePrior(1000, 42UL)
let slopes = prior["school.slope.effect"].ToArray(0)
```

The declared order starts with school A, even though the first row is for B. The values in `slopes` are A's deviations
from the common slope on the log odds scale. Add them to the corresponding draws of the common slope to get A's slopes.
Three schools give little information about a correlation. With many rows per school, use `groupEffectsWith` to [sample
the coefficients of each school][group-means]. If the data hold every group that you want to describe, use
`zeroSumEffects` to [make the effects add up to zero][zero-sum]. With two groupings, such as year and age group, use
`zeroSumTable` for a [table of effects][zero-sum-table].

Use a prior for a positive scale. Give an array that you bind to a name the type `RealDistribution array`,
as above. An array written inside a call to `Correlated` needs no type.
`Diagonal` takes the priors as separate arguments, as in `GaussianGroupPrior.Diagonal(HalfNormal 1., HalfNormal 0.5)`.

For Gaussian responses bind an observation scale with `parameter` and call
`observeGaussianMixed "y" spec beta sd [| school |]`. For a hand-built contribution, use a population-only specification
and `observeWithEffects` or `observeGaussianWithEffects`. The core adds any fixed offset once.

To use group effects and your own contribution together, call `observeWith` with an `ObservationOptions` record. It also
holds the standard deviation of a Gaussian response. The following component uses a **different** specification
with just a varying intercept. Supply one dose per row and leave dose out of the design.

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

Reuse the school and count columns above. Here all schools share one dose slope.

```fsharp
let intercepts = Binomial(hits, 10).On(Intercept + Varying(Intercept, school))
let dose = [| 0.; 1.; 0.; 2.; 1.; 2. |]
let withDose = schoolsWithDose intercepts dose |> build
```

See the [full school example][schools], [public signatures][signatures] and [executable checks][tests]. Use
`Step.ofFunc` and `Step.toFunc` to share components with C# as `Func<ModelScope, 'T>`.

## Choose a target acceptance

During warmup, the sampler adjusts its step size to approach a target acceptance rate. Start at 0.9. A divergence
means that a numerical trajectory became unreliable. If divergences occur after warmup, [look at the model
first][core-warning]. If its group effects are already noncentered and no prior has very heavy tails, try 0.95. A higher
target usually gives smaller steps, which can take longer and hit the depth limit more often. If fits are consistently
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
try noncentered effects. `parameterOnWith` and `parameterByWith` [take this choice][core-form] as
`ParameterCoordinates.Standardized`. `coefficientsWith` takes it [for slopes with an estimated scale][core-slopes]. The
[C# guide][core-target] links to the experiments. Pin the target for an existing analysis, for example
`TargetAcceptance = 0.8` for the former default. Changing the target can change the draws even with the same seed. Saved
fits record the setting.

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
differences in location and spread. With `Chains = 1` it can compare only the two halves of that chain, so `Unavailable`
lists it and `Passed` is false. A value above 1.01 calls for investigation. It does not say how far your estimate
is from the truth. Checking many quantities gives more chances for a warning, especially if they move independently.

With fewer than 20 warm-up steps, the sampler cannot learn a scale for each parameter. `Findings` says so and `Passed` is
false, unless you set `AdaptMass` to false.

If R-hat is the only warning, **run longer first** with several independent starts. Compare chain ranks, estimates
and tail probabilities. If disagreement persists, inspect the starts, scales and parameterization. Investigate
divergences, depth hits and low E-BFMI separately. Even chains that agree can miss the same mode.

Successive draws can be correlated. The effective sample size (ESS) estimates how many independent draws would give
similar precision. Bulk ESS measures sampling in the main part of the distribution. Tail ESS focuses on the extremes.
By default, both must reach 100 times the number of chains, or 400 for four chains. Monte Carlo error measures
the uncertainty in an estimate from using a finite number of draws.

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

Continue with `posterior` from the [sensor example](#compose-model-fragments). Suppose an independent
instrument measures the same sensor mean as 0.5 with a known standard deviation of 1. Give `Reweight` the
log likelihood of this new reading as a function of one joint draw.

```fsharp
let updated =
    posterior.Reweight(fun draw ->
        let error = 0.5 - draw["sensor.mu"]
        -0.5 * error * error)

let check = updated.UpdateDiagnostics.WeightCheck
printfn "Weight ESS %.1f, largest weight %.4f" check.EffectiveSampleSize check.MaximumWeight
if updated.UpdateDiagnostics.RefitRecommended then
    printfn "Fit the model again with both sets of readings."
else
    printfn "Updated mean %.3f" (updated["sensor.mu"].Summary().Mean)
```

For normal noise with standard deviation 1, the log likelihood is −½ times the squared error plus a constant.
The common constant cancels when normalizing the weights. A draw near 0.5 gains weight relative to one far
from 0.5. Use `Summary()` for the weighted mean. Averaging the array of values would ignore the weights.

Here the effective sample size measures how concentrated the weights are. A few large weights can make the
estimate unstable. The refit flag records a failed weight check in this or an earlier update. It has no minimum
ESS requirement. If the new data favor values barely covered by the original draws, refit with all the data.

If you already have a tensor of log ratios in chain and draw order, pass it to `ReweightLogRatios`. Both methods
accept `smooth = false` and a `cancellationToken`. See the [weight checks][core-weights] before using the result.

## Supply log likelihoods and check calibration

Leave-one-out cross-validation (LOO) asks how well a model predicts each unit when fitted without it. A unit can be
a single observation or a whole group, depending on what you want to predict. The widely applicable information
criterion (WAIC) also estimates predictive accuracy from the fitted draws.

If the model already supplies the likelihood, ask for it by name. In the sensor example, the three readings
share a mean and standard deviation. Leaving out one reading means predicting it from the other two.

```fsharp
let readings = model.LogLikelihood(posterior, "readings")
let loo = readings.Loo()
let waic = readings.Waic()
printfn "LOO %.2f, WAIC %.2f" loo.Elpd waic.Elpd
for row in loo.Pointwise do
    if row.HasWarning then
        printfn "Check reading at index %d" row.Unit
```

Both scores estimate the sum of log predictive densities. Higher is better for the same criterion and data.
With only three readings these estimates can be unstable. In one run LOO flagged reading 2 (the third reading).
The approximation reweights the draws to estimate the effect of leaving out a reading. If the weights are
unreliable, refit without that reading and score it with the new fit. Also check `waic.WarningCount` before using WAIC.

To score a new group, let `LogLikelihood` [average over one or two normal effects][core-groups] that all of its rows
share, such as a level and a slope. For other effects, calculate the averages yourself and use
`PointwiseLogLikelihood.FromValues` with finite log likelihoods in chain, draw and unit order. Pass one joint term per
group in first-appearance order and the original data and group keys in row order.

```fsharp
open System
open System.Numerics.Tensors

let scoreGroups (fit: Posterior) (y: float[]) (keys: int[]) (terms: float[]) (refits: (int * float) list) =
    let groups = Array.distinct keys |> Array.length
    let shape = ReadOnlySpan [| nativeint fit.Chains; nativeint fit.DrawsPerChain; nativeint groups |]
    let joint = ReadOnlyTensorSpan<float>(terms, shape)
    let likelihood =
        PointwiseLogLikelihood.FromValues(
            fit, "y", LikelihoodKind.Density, joint, ReadOnlySpan y, groups = ReadOnlySpan keys)
    likelihood.Loo().WithExactRefits(readOnlyDict refits), likelihood.Waic()

let compare (reference: PredictiveScore) (candidate: PredictiveScore) =
    let result = ModelComparison.Compare(reference, candidate)
    result.ElpdDifference, result.HasExactRefits
```

Keys [2, 1, 2] give two terms per draw. The first scores rows 0 and 2 together. The second scores row 1.
Each refit pairs a group key with its log predictive density under a fit without that group. Check `IsExactRefit`
on each pointwise score. A positive `ElpdDifference` favors the candidate.

The [leave-one-out probability integral transform (LOO-PIT)][core-pit] locates each observed value within its
predictive distribution as a percentile. For well-calibrated predictions, about 10% of the values should fall
in the lowest 10%. Use individual observations and simulated responses in the same order as the likelihoods.
For counts, randomize ties with an independent uniform draw per row.

```fsharp
let calibration (rows: PointwiseLogLikelihood) (simulated: float[]) (uniforms: float[]) =
    let shape = ReadOnlySpan [| nativeint rows.Source.Chains; nativeint rows.Source.DrawsPerChain; nativeint rows.Units.Count |]
    let predictions = ReadOnlyTensorSpan<float>(simulated, shape)
    let pit = rows.LooPit(predictions, ReadOnlySpan uniforms)
    pit |> Seq.map (fun row -> row.Unit, row.Value, row.HasWarning)
```

Pass an empty array for `uniforms` with continuous data. Check warnings before interpreting the percentiles.

To compare several models, [rank them][core-ranking] and mix their predictions. The weights describe the
combination that best predicts the left-out observations. They are different from posterior model probabilities.

```fsharp
let rank (scores: (string * PredictiveScore) list) (predictions: (string * Predictions) list) =
    let ranking = ModelRanking.Create(dict scores)
    printfn $"{ranking}"
    ranking.MixPredictions(dict predictions, 3UL)
```

Each mixed draw comes from one model, so related outcomes stay together. The `Models` property on the
result gives one model name per draw in draw order. Check sampling diagnostics on each original fit.

## Save and reload draws

F# and C# can read each other's files. These helpers write and read a fitted `Posterior`. Choose a fresh
file name because `File.Create` overwrites an existing file.

```fsharp
open System.IO

let save (path: string) (draws: Posterior) =
    use file = File.Create path
    draws.Save file

let load (path: string) =
    use file = File.OpenRead path
    ParameterDraws.Load<Posterior> file
```

To use LOO or WAIC after reloading, [save the log likelihoods][core-scores] with the original fit. You cannot
recompute them from a reloaded posterior using `model.LogLikelihood`. They can reveal the responses, so consider
what the file contains before sharing it. Continue with `model` and `posterior` from the sensor example.

```fsharp
let path = "sensor.axiotypic"
let scored = posterior.WithLogLikelihoods(model.LogLikelihood(posterior, "readings"))
save path scored
let loaded = load path
let score = loaded.LogLikelihood("readings").Loo()
let replay = (build program).Simulate(loaded, 43UL).["future.reading"].ToArray()
```

The file contains the draws. Keep the model code and data too. Here `build program` recreates the sensor
model. Using the same seed, library version and platform, `replay` reproduces the earlier `next` readings.

For a grouped model, use `effect[groups]` and `designColumn` with `loaded.BeginUpdate()` to
[predict without the model][core-saving].
Saved group indices keep the fitted keys. Call `Map` on the typed index, such as a `GroupIndex<string>`, to associate
new rows with those keys before using `effect[groups]` or `byRow groups effect`. Each new row must use a known key.

For a separate example, suppose you saved a fit from `observeGaussianProcess "y"` with zero mean.
Pass two arguments, a function that rebuilds that model and the matching reloaded posterior. The seed
requests a draw of the underlying curve and a noisy measurement at each query input.

```fsharp
open System

let predict (rebuild: unit -> Model) (loaded: Posterior) =
    let model = rebuild ()
    model.PredictGaussianProcess("y", loaded, ReadOnlySpan [| 0.25; 3. |], seed = Nullable 5UL)
```

[core]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md
[core-globe]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md#predict-the-next-nine-tosses
[core-warning]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md#choose-what-to-change-after-a-warning
[core-slopes]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#estimate-the-scale-of-several-slopes
[core-form]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#make-the-same-choice-for-any-normal-or-student-t-prior
[core-target]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Sampling.md#choose-a-target-acceptance
[core-update]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Updates.md
[core-convergence]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Convergence.md
[globe]: https://github.com/axiotypic/axiotypic-dotnet/tree/main/bayesian/samples/Globe
[globe-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/test/Axiotypic.Statistics.Bayesian.FSharp.Tests/GlobeTests.fs
[quickstart]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/QuickStart/QuickStart.fsx
[group-means]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#choose-what-the-sampler-moves
[group-rates]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#which-group-does-the-rate-describe
[zero-sum]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#make-the-effects-add-up-to-zero
[zero-sum-table]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#use-a-table-for-two-groupings
[reference-population]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#average-over-a-reference-population
[growth-curve]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/GrowthCurve/GrowthCurve.fsx
[updating]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Updating/Updating.fsx
[mediation]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Mediation/Mediation.fsx
[item-response]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/ItemResponse/README.md
[rethinking]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/Rethinking/README.md
[behavior-models]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/samples/BehaviorModels/README.md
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
[core-rate-or-scale]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Priors.md#choose-a-rate-or-a-scale
[core-beta-binomial]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-counts-that-vary-more-than-a-binomial
[core-categories]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#divide-a-total-among-categories
[core-probability]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#fit-counts-with-any-probability
[modeling]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/write-a-formula.html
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
