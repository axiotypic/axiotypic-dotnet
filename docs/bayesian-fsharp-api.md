# Axiotypic.Statistics.Bayesian.FSharp

The [optional F# companion](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md) uses the public graph. These
examples use synthetic data.

A reusable component is an ordinary F# function returning `Step<'T>`. Its arguments describe what it needs.
Its result tells the caller what it can use in the rest of the model. A component can declare a prior,
return several related expressions or add a likelihood. Only the outer program calls `build`.

The main example fits a binomial model in which both the intercept and the age slope vary by school.
A [formula or builder](statistical-modelling-fsharp.md) supplies the population design. The program adds
two instances of one [varying effect](#a-reusable-varying-effect) and registers a single likelihood.
See the [C# version](bayesian-csharp-api.md) for the same model using methods and delegates.
A [hierarchical formula](hierarchical-formulas.md#f-with-the-same-series) can express the
same independent deviations with `Covariance.Diagonal`.

## Start with the graph

The examples below can share these imports. Only the regression examples need the series factories.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
```

A model can use the public graph directly without a formula or design matrix.

```fsharp
let readings (observed: float array) =
    bayes {
        let! mu = parameter "mu" (Normal(0., 2.))
        let! sd = parameter "sd" (HalfNormal 1.)
        do! observeValues "reading" (Normal(mu, sd)) observed
    }

let simple = readings [| 0.1; -0.2; 0.4 |] |> build
```

`readings` describes how to construct a graph. `let!` binds a symbolic expression in that graph.
`do!` registers the likelihood. Here all three readings share one mean and one standard deviation.
The graph owns the positive transform and its Jacobian. No random numbers are consumed during construction.

### Predict from a reusable component

Give each station a local mean and one future reading. The custom factor supplies a standard normal prior up to a
constant. In ordinary use prefer `parameter "mu" (Normal(0., 1.))`. A free parameter or custom log factor prevents prior
sampling for the whole model.

```fsharp
let station =
    bayes {
        let! mu = freeParameter "mu"
        do! addLogDensity (-0.5 * mu * mu)
        let sd = Expr.FromDouble 1.
        let reading = Normal(mu, sd)
        do! observeValues "y" reading [| 1. |]
        do! outcomeValues "next" reading 1
    }

let sensors =
    build (
        bayes {
            do! scope "left" station
            do! scope "right" station
        }
    )

let fit = sensors.Sample(NutsOptions(11UL))
let means = sensors.PredictExpectedResponse(fit)
let simulatedReadings = sensors.Simulate(fit, 12UL)
```

The two scopes declare `left.next` and `right.next` without adding observations. Each conditional mean uses the
corresponding station's `mu`. Simulated readings include observation noise. Compare the [C#
version](bayesian-csharp-api.md#predict-from-a-reusable-component).

### Loop over predictors and predict after the fit

A kiosk counts the hot drinks that it sells on eight days. The model has one slope for each predictor in a list. After
the fit, it predicts the sales of an average day. The numbers are invented. Temperature and rain are differences from
their averages.

```fsharp
let predictors =
    [ "temperature", [| -6.; -3.; 0.; 2.; 5.; 7.; -4.; -1. |]
      "rain", [| 1.; -1.; 2.; -2.; 0.; -1.; 0.; 1. |] ]
let drinks = [| 121.; 105.; 107.; 91.; 83.; 79.; 110.; 106. |]

let effect (name, x: float array) =
    bayes {
        let! slope = parameter name (normal 0. 5.)
        return slope * x
    }

let struct (kiosk, (usual, noise)) =
    bayes {
        let! usual = parameter "usual" (normal 100. 25.)
        let! effects = Step.traverse effect predictors
        let! noise = parameter "noise" (exponential 0.1)
        do! observeValues "drinks" (normal (Array.fold (+) usual effects) noise) drinks
        return usual, noise
    }
    |> buildWith

let kioskFit = kiosk.Sample(NutsOptions 53UL)
kiosk.Outcome("average day", normal usual noise, 1)
let predicted = kiosk.PredictExpectedResponse kioskFit
```

`Step.traverse` runs `effect` for each predictor in order and returns an array of the results. `Array.fold` adds them to
`usual` one at a time. `buildWith` returns the model with the result of the program, here two expressions. They belong to
this model, so `Outcome` can use them after the fit.

C# declares the same model with an ordinary loop. The parameters and their draws are the same at the same seed.

```csharp
using Axiotypic.Statistics.Bayesian;

(string Name, double[] X)[] predictors =
[
    ("temperature", [-6, -3, 0, 2, 5, 7, -4, -1]),
    ("rain", [1, -1, 2, -2, 0, -1, 0, 1]),
];
double[] drinks = [121, 105, 107, 91, 83, 79, 110, 106];

var model = new Model();
var usual = model.Parameter("usual", new Normal(100, 25));
var mean = usual;
foreach (var (name, x) in predictors)
{
    mean += model.Parameter(name, new Normal(0, 5)) * x;
}

var noise = model.Parameter("noise", new Exponential(0.1));
model.Observe("drinks", new Normal(mean, noise), drinks);

var fit = model.Sample(new NutsOptions(53));
model.Outcome("average day", new Normal(usual, noise), 1);
var predicted = model.PredictExpectedResponse(fit);
```

If the body of a loop returns nothing, write `for` inside `bayes`. End the body with `do!` or `return ()`. This program
gives each shop its own mean.

```fsharp
let shops (readings: (string * float array) list) =
    bayes {
        let! noise = parameter "noise" (exponential 0.1)
        for name, observed in readings do
            let! mean = parameter name (normal 100. 25.)
            do! observeValues $"{name} drinks" (normal mean noise) observed
    }
```

## Bind the school data

Each row records a count of successes in ten trials. The predictor `age10` is age in years minus ten.
The intercept is the log odds at age ten for zero deviations. Each school contributes two rows.

```fsharp
let age10 = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age10")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let school =
    Series.Create([| "B"; "A"; "C"; "B"; "C"; "A" |], name = "school", categories = levels)
let successes = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
let trials = Series.Create(Array.create 6 10, name = "trials")

let spec = Binomial(successes, trials).On(Intercept + Effect age10, Link.Logit)
let schools = GroupIndex.Create(school)
let x = designColumn spec.Design spec.Design.Schema.Columns[1]
```

The design has two columns, the intercept and age. `designColumn` takes a column belonging to this schema
and returns its encoded values as a constant expression. The slope therefore uses exactly the age values
in the population design, even if a later model learns its centering or scaling from the training data.

`GroupIndex.Create` is a **Modeling** operation over a categorical `IReadOnlySeries<'Key>`. It uses the
[same category rules](statistical-modelling.md#coding-categorical-inputs) as the formula. Here the unordered string keys
resolve to A, B, C. No school serves as a reference level. Each school gets one deviation for each varying coefficient.
Adding `Effect school` to the formula would also fit fixed school differences and would change the model.

| Row | School | Index | Age minus ten | Successes | Trials |
| --- | --- | --- | --- | --- | --- |
| 0 | B | 1 | −1 | 3 | 10 |
| 1 | A | 0 | −1 | 4 | 10 |
| 2 | C | 2 | 0 | 5 | 10 |
| 3 | B | 1 | 1 | 7 | 10 |
| 4 | C | 2 | 1 | 8 | 10 |
| 5 | A | 0 | 0 | 5 | 10 |

The trial count sets the denominator for a single observation. The school index says which rows share
an effect. This example has 60 trials, six likelihood contributions and three schools.

## A reusable varying effect

Write the component in application code first. Its caller can supply a scale or ask the component to
declare one. The record gives names to quantities on different dimensions.

```fsharp
type VaryingEffect =
    { Scale: Expr
      ByGroup: Expr
      ByRow: Expr }

let varyingAtScale groups (scale: Expr) =
    bayes {
        let! z = parameterBy "z" groups (Normal(0., 1.))
        let! effect = deterministic "effect" (scale * z)
        return { Scale = scale; ByGroup = effect; ByRow = effect[groups] }
    }

let varying groups (priorScale: float) =
    bayes {
        let! scale = parameter "scale" (HalfNormal priorScale)
        return! varyingAtScale groups scale
    }
```

| Value | Dimension | Meaning |
| --- | --- | --- |
| `Scale` | Scalar | Standard deviation of the population of deviations |
| `z` | School | One independent standard normal per school |
| `ByGroup` | School | Deviation `scale * z` for each school, recorded as `effect` |
| `ByRow` | Observation | The deviation for the school of each row, including repeated schools |

`effect[groups]` gathers from a symbolic vector. Rows 0 and 3 both use element 1. During differentiation their
contributions accumulate at the same element. A vectorized gather avoids a parameter per observation
and a dense indicator matrix. `deterministic` records the three effects once. Returning the record alone
would make its fields available during construction without requesting additional posterior storage.

## Fit a hierarchical model

```fsharp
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
```

For row *i* in school *j* with centered age *x*, the log odds are

```text
ηᵢ = β₀ + β₁ xᵢ + aⱼ + bⱼ xᵢ
aⱼ = σₐ zₐⱼ                       σₐ ~ HalfNormal(1)
bⱼ = σᵦ zᵦⱼ                       σᵦ ~ HalfNormal(0.5)
pᵢ = logistic(ηᵢ)                yᵢ ~ Binomial(nᵢ, pᵢ)
```

The two population coefficients and both sets of standardized deviations have independent standard
normal priors. Schools inform each other's estimates through the population coefficients and the two
shared scales. The model allows partial pooling. It assumes independent intercept and slope deviations
in the population, conditional on the scales. Their posterior estimates can still be associated.

`observeWithEffects` adds `delta` on the linear predictor scale. The core computes `Xβ + offset + delta`,
includes any fixed offset once and evaluates the stable binomial log likelihood from the logits.
`observe` in the [simpler model](statistical-modelling-fsharp.md#bayesian-model) omits `delta`.
The priors are illustrative. Inspect prior predictions over the intended age range before fitting real data.

```fsharp
let posterior = model.Sample(NutsOptions(1UL))
let intercepts = posterior["school.intercept.effect"]
```

`intercepts` holds deviations from the population intercept. For the age-ten log odds in B, add element 1 of this
variable to element 0 of `beta` **within each joint draw**. Apply the inverse link to that sum to get the probability.
Preserve chain, draw and weight alignment. Sampling and diagnostics use the ordinary Bayesian package.

## Sharing and independence

Reuse a **step** to declare separate parameters. Reuse a **bound value** to share the same parameter.
For two outcomes on comparable scales, a common scale with separate deviations might be appropriate.

```fsharp
let pairedEffects groups =
    bayes {
        let! scale = parameter "scale" (HalfNormal 1.)
        let part = varyingAtScale groups scale
        let! first = scope "first" part
        let! second = scope "second" part
        return first, second
    }
```

With three groups this fragment introduces seven scalar coordinates. The two vectors have independent
priors conditional on one scale. To share the deviations as well, bind `varying` once and pass the same
`ByRow` to both likelihoods. For separate scales, run `varying` twice under distinct scopes as in
`schoolEffects`. The three choices give different joint models.

### Crossed and nested groups

```fsharp
let twoFactors firstIndex secondIndex =
    bayes {
        let! first = scope "first" (varying firstIndex 1.)
        let! second = scope "second" (varying secondIndex 1.)
        return first.ByRow + second.ByRow
    }
```

For schools and examiners who work across schools, construct one index per factor in the same observation order. The
same examiner key shares a deviation wherever it occurs. For classes nested in schools, use the school index and an
index with a distinct key for each *(school, class)* pair. Class 1 in school A and class 1 in B must have different
keys. A name scope alone cannot establish nesting. This example uses a single class scale across all schools.

### Change the parameterization

`varying` uses the [non-centered parameterization](https://doi.org/10.1214/088342307000000014).
The same caller can use a centered component with the same result type.

```fsharp
let centered groups (priorScale: float) =
    bayes {
        let! scale = parameter "scale" (HalfNormal priorScale)
        let! effect = parameterBy "effect" groups (Normal(0., scale))
        return { Scale = scale; ByGroup = effect; ByRow = effect[groups] }
    }
```

Here `effect` is a parameter. In the non-centered version it is a deterministic transformation of `z`.
Both specify the same conditional distribution for the deviations. Compare predictions and diagnostics
across fits. Unconstrained coordinates, gradients and seed-by-seed trajectories can differ. Keep the
[choice of parameterization](https://mc-stan.org/docs/stan-users-guide/efficiency-tuning.html) explicit. For a
correlated pair, see the [formula with scale and correlation priors](bayesian-correlated-effects.md#f-formula) and the
[explicit joint component](bayesian-correlated-effects.md#f-component). The companion functions delegate to the core,
which differentiates the joint transformation.

## Public surface

Open the namespace `Axiotypic.Statistics.Bayesian.FSharp` so a single `open` brings the functions into scope.
See the signatures for [model declarations](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/Bayes.fsi) and
[curves](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/Curves.fsi). Generic group keys follow the constraints of
`IReadOnlySeries<'Key>`. `Step<'T>`, `BayesBuilder`, `ObservationOptions` and `OutcomeOptions` live in the companion.
Other domain types come from the public .NET API shared with C#. The [distribution
functions](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/Distributions.fsi) are in the list below, where `input`
stands for a float or an expression.

```text
bayes                     : BayesBuilder
build                     : Step<unit> -> Model
buildWith                 : Step<'T> -> struct (Model * 'T)
Step.traverse             : ('T -> Step<'U>) -> 'T seq -> Step<'U array>
scope                     : string -> Step<'T> -> Step<'T>

normal                    : input -> input -> Normal
halfNormal                : input -> HalfNormal
logNormal                 : input -> input -> LogNormal
studentT                  : input -> input -> input -> StudentT
halfStudentT              : input -> input -> HalfStudentT
gamma                     : input -> input -> Gamma
inverseGamma              : input -> input -> InverseGamma
exponential               : input -> Exponential
beta                      : input -> input -> Beta
binomial                  : input -> Binomial
betaBinomial              : input -> input -> BetaBinomial
poisson                   : input -> Poisson
negativeBinomial          : input -> input -> NegativeBinomial

freeParameter             : string -> Step<Expr>
freeParameterOn           : string -> Dimension -> Step<Expr>
addLogDensity             : Expr -> Step<unit>
parameter                 : string -> RealDistribution -> Step<Expr>
parameterOn               : string -> Dimension -> RealDistribution -> Step<Expr>
parameterBy               : string -> GroupIndex -> RealDistribution -> Step<Expr>
deterministic             : string -> Expr -> Step<Expr>
observeValues             : string -> RealDistribution -> float array -> Step<unit>
observeLogLikelihoods     : string -> Expr -> LikelihoodKind -> float array -> Step<unit>
observeLogLikelihoodsWithTrials : string -> Expr -> LikelihoodKind -> float array -> int array -> Step<unit>
observeMultivariateNormal : string -> MultivariateNormal -> float[,] -> Step<unit>
observeNumeric            : string -> RealDistribution -> 'T array -> Step<unit>
observeSuccesses          : string -> SuccessDistribution -> BinomialResponse -> Step<unit>
observeCounts             : string -> CountDistribution -> PoissonResponse -> Step<unit>
observeCountRanges        : string -> CountDistribution -> CountRange array -> Step<unit>
dirichletMultinomial      : Expr array -> DirichletMultinomial
observeCategories         : string -> DirichletMultinomial -> MultinomialResponse -> Step<unit>
outcomeValues             : string -> RealDistribution -> int -> Step<unit>
outcomeMultivariateNormal : string -> MultivariateNormal -> int -> Step<unit>
outcomeSuccesses          : string -> SuccessDistribution -> int array -> Step<unit>
outcomeCounts             : string -> CountDistribution -> int -> Step<unit>
outcomeCategories         : string -> DirichletMultinomial -> int array -> Step<unit>
outcome                   : string -> RegressionSpec -> DesignMatrix -> CoefficientExpr -> OutcomeOptions -> Step<unit>

gaussianProcess           : string -> float array -> Expr -> Expr -> Step<GaussianProcess>
observeGaussianProcess    : string -> float array -> float array -> Expr -> Expr -> Expr -> Step<unit>
approximateGaussianProcess: string -> float array -> HilbertSpaceBasis -> Expr -> Expr -> Step<ApproximateGaussianProcess>

coefficients              : string -> DesignSchema -> RealDistribution -> Step<CoefficientExpr>
coefficientsFromProbabilities : string -> InducedPrior -> Step<CoefficientExpr>
coefficientsByColumn      : string -> DesignSchema -> (DesignColumn * RealDistribution) array
                            -> RealDistribution option -> Step<CoefficientExpr>
designColumn              : DesignMatrix -> DesignColumn -> Expr
byRow                     : GroupIndex -> Expr -> Expr

correlationMatrix         : string -> int -> CorrelationPrior -> Step<CorrelationExpr>
groupEffects              : string -> VaryingBlock -> GaussianGroupPrior -> Step<GroupEffect>
observeMixed              : string -> RegressionSpec -> CoefficientExpr -> GroupEffect[] -> Step<unit>
observeGaussianMixed      : string -> RegressionSpec -> CoefficientExpr -> Expr -> GroupEffect[] -> Step<unit>

observe                   : string -> RegressionSpec -> CoefficientExpr -> Step<unit>
observeWithEffects        : string -> RegressionSpec -> CoefficientExpr -> Expr -> Step<unit>
observeGaussian           : string -> RegressionSpec -> CoefficientExpr -> Expr -> Step<unit>
observeGaussianWithEffects: string -> RegressionSpec -> CoefficientExpr -> Expr -> Expr -> Step<unit>
observeWith               : string -> RegressionSpec -> CoefficientExpr -> ObservationOptions -> Step<unit>
```

- `parameter` declares a scalar. `parameterOn` declares a vector on a named dimension. `parameterBy` takes that
  dimension from the group's ordered keys. A scalar prior on a vector means a separate variate per coordinate. The core
  checks vector priors against the dimension. For a learned Gaussian scale use `Normal(0., scale)`.
- These functions take any `RealDistribution`, including a
  [custom distribution](../bayesian/Custom-models.md#define-a-distribution). The model chooses the
  [coordinate](../bayesian/Priors.md#choose-a-prior) from the values the distribution allows.
  Each input has one value for all elements or one for each.
- An operator takes a float or an array of floats on either side of an expression, as in `1. - rate` or `b * dose`. A
  function such as `observeGaussian` needs an expression, so pass `Expr.FromDouble 1.`.
- A method that takes an expression also accepts a finite float, as in `Functions.Clip(x, 0., 1.)`. Bind a calculated float
  first, as in `let upper = 2. * limit`, because `Functions.Clip(x, 0., 2. * limit)` does not compile. For a value, write
  `let start = Expr.FromDouble 0.`, because `let start: Expr = 0.` gives warning FS3391. NaN and the infinities throw, and
  [the error cannot name the argument](bayesian-csharp-api.md#pass-a-number-as-an-expression).
- `a[groups]` is the same as `byRow groups a`. `a[2]` gives one element and `a[codes]` gives those at an array of
  positions, both counted from zero. `Array.sum`, `List.sum` and `Array.sumBy` add up expressions.
- Each argument of a distribution function is a float or an expression, in any mix. It can be a calculation, as in
  `normal (a + b * x) 1.` or `beta 2. (3. * shape)`. Write a whole number as a float, `0.` and not `0`. A bad number
  raises an error naming its argument.
- The constructors take the same inputs, as in `Beta(2., shape)`. They do not take a calculation. In `Normal(a + b, 1.)`,
  F# looks for an addition that returns a `DistributionInput`, and the code does not compile.
- To pass a calculation to another method that takes a `DistributionInput`, convert it, as in
  `Beta.FromMeanAndConcentration(DistributionInput.FromExpr(a / b), 8.)`.
- A helper such as `let spread scale = halfNormal scale` takes either floats or expressions, whichever its first call
  uses. Write `let inline spread scale = halfNormal scale` to accept both.
- A parameter that you name `beta` or `gamma` hides the function of that name for the rest of the block. Write
  `ModelDistributions.beta 2. 8.` to reach it. `Uniform` takes two fixed floats, so it has no function.
- `SuccessDistribution` and `CountDistribution` describe data. A prior requires a continuous distribution.
  `SeriesFormula` also has a `Binomial` and a `Poisson`. After `open type` of `SeriesFormula`, write `binomial p` and
  `poisson rate` for the distributions, or use `new` with the constructors.
- `observeSuccesses` takes any `SuccessDistribution`: a `Binomial` whose probability is [any
  expression](../bayesian/Likelihoods.md#fit-counts-with-any-probability), or a `BetaBinomial` for
  [counts that vary more](../bayesian/Likelihoods.md#fit-counts-that-vary-more-than-a-binomial).
- `observeCounts` takes a `Poisson`, a `NegativeBinomial` or [your own
  distribution](../bayesian/Custom-models.md#define-a-distribution-of-counts) for counts with no known upper limit. The
  first two also work with `observeCountRanges` for [exact counts and inclusive
  ranges](../bayesian/Likelihoods.md#fit-counts-reported-as-ranges).
- `observeCategories` takes [totals that are divided among
  categories](../bayesian/Likelihoods.md#divide-a-total-among-categories). `dirichletMultinomial`
  makes its distribution from one shape per category. The array can hold arithmetic, such as `0.3 * size`.
- `deterministic` registers a quantity with the posterior and returns the expression. `observeValues`
  snapshots the array at step creation and delegates to `Model.Observe`. It takes any `RealDistribution`. The core
  refuses a value that the [distribution cannot give](../bayesian/Likelihoods.md#fit-continuous-data).
  `observeNumeric` does the same for an array of [another number
  type](../bayesian/Likelihoods.md#pass-other-number-types).
- `observeMultivariateNormal` takes a matrix with one joint likelihood per row. Use `nan` for missing measurements.
  `outcomeMultivariateNormal` takes a row count and predicts complete rows.
- `observeLogLikelihoods` takes one log probability or log density per observation, including all constants.
  This supports fitting and scoring. Simulation and expected responses require a distribution.
  `observeLogLikelihoodsWithTrials` also takes the number of trials per row, for a [comparison with a binomial
  model](../bayesian/Custom-models.md#supply-log-likelihoods-directly).
- `coefficients` takes any `RealDistribution`. Use `coefficientsByColumn` to assign different scalar priors to
  design columns. Pass `None` if every column has a prior or `Some prior` to cover omitted columns.
  Use `coefficientsFromProbabilities` to [set the prior through
  probabilities](../bayesian/Priors.md#set-the-prior-through-probabilities).
  The core `CoefficientExpr` carries
  `Schema` and symbolic `Values`. A numerical [`CoefficientVector`](statistical-modelling.md#contrasts-and-hypotheses)
  holds fixed values. The core rejects a vector from another schema, even if its width matches.
- `groupEffects` binds a prior to one varying block. `observeMixed` takes one contribution per block for a response such
  as binomial with no extra scale. Keep `observeWithEffects` for a population-only specification with a manually
  constructed additional predictor. To use both, call [`observeWith`](#combine-group-effects-with-your-own-predictor).
- `observe` and `observeWithEffects` accept families fully specified by the response and link.
  Gaussian variants require an explicit standard deviation after the coefficients, followed by the
  additional predictor if present. Pass a positive constant or a symbolic scale. The core rejects a missing or
  inapplicable scale. An additional predictor can have one common value or one value per observation.
- `designColumn` and `byRow` are ordinary graph expressions. They declare no variables. Components such as `varying` and
  `schoolEffects` are your own code.

### Combine group effects with your own predictor

`observeWith` takes the standard deviation, the additional predictor and the group effects in one record. Start with
`ObservationOptions.Default` and set what the model needs. Here each school has its own intercept, and `dose` has a slope
outside the design.

```fsharp
let dosed (spec: RegressionSpec) (dose: float array) =
    bayes {
        let! coefficients = coefficients "beta" spec.Design.Schema (normal 0. 1.)
        let! slope = parameter "dose" (normal 0. 1.)
        let! school = groupEffects "school" spec.Varying[0] (GaussianGroupPrior.Diagonal(halfNormal 1.))
        let options =
            { ObservationOptions.Default with
                AdditionalPredictor = Some(slope * dose)
                Varying = [| school |] }
        do! observeWith "successes" spec coefficients options
    }
```

For a Gaussian response, also set `StandardDeviation = Some sd`. The step copies the array of group effects when you
create it. In C#, pass the same values to
`model.Observe("successes", spec, coefficients, additionalPredictor: slope * dose, varying: [school])`.

### Predict new rows

Use `outcomeValues` or `outcomeCounts` with the number of prediction rows. For successes, pass a trial count per row to
`outcomeSuccesses`. For divided totals, pass a total per row to `outcomeCategories`. Both copy the array when you create
the step.

For regression rows call `outcome "next" spec rows beta options`. Start with `OutcomeOptions.Default`. For two binomial
rows write `let options = { OutcomeOptions.Default with Trials = [| 5; 10 |] }`. For a Gaussian response set
`StandardDeviation = Some sd`. Supply `Offset`, `AdditionalPredictor` and `Varying` as needed for the new rows. The step
copies the trials and group effects arrays when you create it.

Both records match an options class in the core. `observeWith` and `outcome` copy the fields to a
`RegressionObservationOptions` or `RegressionOutcomeOptions` and call `ObserveWithOptions` or `OutcomeWithOptions` on the
scope. An error therefore names the field, such as `options.Trials`. The guide shows [which inputs each response
needs](../bayesian/Likelihoods.md#choose-the-inputs-of-a-regression).

### Curves

`gaussianProcess` declares an exact latent curve. `observeGaussianProcess` integrates out a curve with zero mean and
adds its joint likelihood. Both copy their data and use the squared exponential kernel with no jitter. Use
`gaussianProcessWith` or `observeGaussianProcessWith` for another kernel or jitter. The latter also takes an optional
mean. The noise argument is a variance.

### Construction and naming

An opaque `Step<'T>` wraps a function from `ModelScope` to `'T`. The
[shared scope](bayesian-csharp-api.md#a-shared-scope-for-c-and-f) holds the graph and immutable
prefix. Start each build at `model.Root`. Use `Step.ofFunc` and `Step.toFunc` in the companion to
[exchange components with C#](bayesian-csharp-api.md#exchange-components-across-languages).
The builder has the following operations.

```text
Bind       : Step<'T> * ('T -> Step<'U>) -> Step<'U>
Return     : 'T -> Step<'T>
ReturnFrom : Step<'T> -> Step<'T>
Zero       : unit -> Step<unit>
Delay      : (unit -> Step<'T>) -> Step<'T>
Combine    : Step<unit> * Step<'T> -> Step<'T>
For        : 'T seq * ('T -> Step<unit>) -> Step<unit>
```

`Delay` postpones the body until construction. `Bind` evaluates the first step once, then runs its
continuation in the same context. `Return` passes an ordinary value back to the caller. `ReturnFrom`
delegates to another step. `Zero` and `Combine` support an optional operation followed by more code. `For` runs its body
for each item in order. `Step.traverse` does the same and keeps the results.

```fsharp
let recordIf enabled name value =
    bayes {
        if enabled then
            let! _ = deterministic name value
            return ()
        return value
    }
```

Here `enabled` is a known Boolean. Symbolic parameters cannot control an F# branch at construction time.

- `build` accepts a complete `Step<unit>`. Each call allocates a fresh core `Model` and runs the program
  once at the root. A failure discards that model. Keep immutable inputs outside and all graph-owned
  parameters inside the program. Capturing mutable F# state can change subsequent builds.
- `buildWith` does the same for a program that returns a value. It returns a struct tuple of the model and the value. Use
  expressions from the value only with that model.
- `scope "school"` gives its child a longer prefix. Returning restores the caller's prefix even if the
  child returns a record containing symbols. Scope does not allocate a model or change a prior.
- Use explicit nonblank segments without dots or control characters. Join them with `.`. The core checks full names with
  ordinal equality across parameters, recorded quantities and observations. A second declaration of `school.slope.scale`
  fails with that path. These rules apply to scoped declarations in both languages. Category keys may contain dots.
- The core checks ownership, names and dimensions. It rejects an expression from another build before sampling. `build`
  returns an ordinary model. A C# caller can extend it using the public graph API, then sample it without referencing
  the companion.

## Contracts shared with C#

### Group membership

Modeling has an immutable `GroupIndex<'Key>`. `GroupIndex.Create(series)` snapshots the source name,
ordered keys, equality policy and zero-based codes. It exposes `Name`, `Keys`, `Count` (number of keys),
`RowCount` and a read-only `Codes` view. It keeps declared but unused keys, whose deviations receive
no direct likelihood contribution. Use `GroupIndex.Create(series, levels)` when metadata is absent.
It rejects missing keys, ambiguous levels and values outside the declared set.

A group index has no dependency on the graph. `Dimension.ForGroups` makes a named dimension with the fitted key order.
Scalar multiplication and `Deterministic` keep it. Both languages use the following public operations.

| Companion call | Core operation |
| --- | --- |
| `parameterBy name groups prior` | `model.ParameterBy(name, prior, groups)` |
| `byRow groups effect` | `Functions.ByRow(groups, effect)`, or `effect[groups]` |
| `designColumn design column` | `Functions.DesignColumn(design, column)` |
| `observeWithEffects name spec beta delta` | `model.Observe(name, spec, beta, additionalPredictor: delta)` |

`byRow` and `effect[groups]` check the identity of the group dimension, including key order. Two factors of the same
length can encode different groups. A length-one group dimension still carries its key. Gathering produces the row
dimension even for a single group. The core checks row counts when you register a likelihood. Like the
[series formula](statistical-modelling.md#use-series-directly), these inputs align by position.
Callers must join independently collected series first. Equal lengths cannot detect a row permutation.
Apply filtering and resampling to every row input together.

### Prediction and persistence

[Saved draws](../bayesian/Saved-draws.md) include the ordered group keys, how
to compare them, the design schema and the named dimensions. They leave out the training row codes and the F# closure.
Given new rows, the caller must supply the prediction calculation or reuse application code that constructs it. A model
built again by that code accepts reloaded draws if its parameters, designs and groups match the file. A saved design
alone cannot reconstruct arbitrary F# computations.

1. Transform predictors with the training schema. Map school keys to the saved dimension, even for a subset
   in a different order. Use the same posterior draw for `beta` and both sets of school deviations.
2. The mapping rejects unknown keys by default. A declared but unused level already has a coordinate. For a genuinely new
   school, use `GroupEffect.ForPrediction` and register `ModelScope.OutcomeWithNewGroups` via `Step.ofFunc`.
   [Seeded prediction](../bayesian/Groups.md#predict-for-previously-unseen-groups) reuses the
   same pair of deviations for each distinct new key and joint draw, using that draw's scales and correlation factor.
3. For binomial rows, `PredictMean` gives the probability per trial and `PredictExpectedResponse` gives the
   expected number of successes. `Simulate` draws counts. Learning from new counts requires an update or refit.

## Known answers

These values are for the school model above. The
[F# tests](../bayesian/test/Axiotypic.Statistics.Bayesian.FSharp.Tests/BayesTests.fs) build it by hand and with the
diagonal formula, and check the log density of both.

- The keys are `[A, B, C]` and the row codes are `[1, 0, 2, 1, 2, 0]`.
- In order, the parameters are `beta` (2), `school.intercept.scale` (1), `school.intercept.z` (3),
  `school.slope.scale` (1) and `school.slope.z` (3). The two `effect` vectors add six saved values and no parameters.
- Set `β = [0.25, 0.5]`, `σₐ = 0.5`, `zₐ = [1, −1, 0]`, `σᵦ = 0.25` and `zᵦ = [−1, 0, 1]`. The logits are
  `[−0.75, 0.5, 0.25, 0.25, 1, 0.75]`. The log density is approximately `−21.937618887830`. It uses log scales as
  coordinates and includes both log Jacobians, all normalizing constants and the binomial coefficients.
