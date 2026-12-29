# Statistical modeling in F#

For regression in F#, reference [Axiotypic.Statistics.Regression](../numerics/src/Axiotypic.Statistics.Regression/README.md).
F# and C# use the same assembly and return the same fitted models. Follow the examples in order from
[Start with series](#start-with-series) to fit a line for each group, estimate probabilities and compare slopes.
The later [Bayesian examples](#use-either-inference-package) use additional packages.

The [runnable consumer](design-graph.fsx)
checks the builder, formulas, contrasts, graph, custom log density, NUTS, named posterior draws,
prediction and model comparison. The [Gaussian regression sample](../numerics/samples/GaussianRegression/)
fits a formula with offsets and computes nested tests and prediction intervals. The
[logistic sample](../numerics/samples/LogisticRegression/) uses three ways to specify a model for grouped counts.
It compares slopes and predicts probabilities. The [Poisson sample](../numerics/samples/PoissonRegression/)
accounts for unequal observation times. Each folder has a C# app, an F# script and instructions for both.
The [Bayesian computation expression](bayesian-fsharp-api.md) is in the F# companion package.

The builder and formulas produce a `RegressionSpec`. It pairs a response with the columns used to predict it.
You can fit the specification directly or use it in a Bayesian model. The [shared API design](statistical-modelling.md#design-goals)
explains how these pieces fit together.

| When | Start with |
| --- | --- |
| You already hold the series | `Intercept + Cross(age, group)` |
| You want to combine terms algebraically | `Intercept + Effect age * Effect group` |
| You choose the terms at runtime | `DesignMatrixBuilder()` |
| You apply the same model to several training frames | `Formula` descriptors and `Bind` |
| You want to reuse a prior with unknown parameters | A [Bayesian computation expression](#bayesian-model) |
| Intercepts and slopes vary by school | [Hierarchical formulas](hierarchical-formulas.md#f-with-the-same-series) |
| You need a custom prior per group effect | [Scoped components](bayesian-fsharp-api.md#fit-a-hierarchical-model) |

## Which package to reference

| Task | Package |
| --- | --- |
| Construct a design or formula | `Axiotypic.Statistics.Modeling` |
| Fit a frequentist model | `Axiotypic.Statistics.Regression` |
| Build a Bayesian graph using `Model` directly | `Axiotypic.Statistics.Bayesian` |
| Compose Bayesian model fragments with `bayes` | `Axiotypic.Statistics.Bayesian.FSharp` |

The [F# companion](statistical-modelling.md#f-assembly) brings in the core Bayesian package.
Use the same versions when referencing both directly. A C# library that accepts a `Model` only needs
the core package, even if an F# caller created the model with `bayes`.

## Start with series

Each row describes ten attempts at one age in one group. The three groups each have observations at ages 8,
10 and 12 years. The group keys are unordered, so the [default coding](statistical-modelling.md#coding-categorical-inputs)
uses A as the reference group. Its intercept and slope are the starting point for comparisons with B and C.

```fsharp
open Axiotypic.DataFrames

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let group =
    Series.Create(
        [| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |],
        name = "group", categories = levels)

let successes = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "successes")
let trials = Series.Create(Array.create 9 10, name = "trials")
```

## Bind a Gaussian response

First imagine measuring a score on a continuous scale at each age. A Gaussian regression fits the mean score.
`Intercept` includes a constant term. `Cross(age, group)` allows both the intercept and the slope to differ by group.
The slope tells you how much the fitted score changes for one more year of age.

```fsharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let score = Series.Create([| 2.; 3.; 4.; 3.; 5.; 7.; 4.; 6.; 8. |], name = "score")
let gaussian = Gaussian(score).On(Intercept + Cross(age, group))
let centered = Continuous(age, center = Center.Mean)
let adjusted = Gaussian(score).On(Intercept + centered * Effect group)
let line = GeneralizedLinearModel.FitGaussian(adjusted).GetFitOrThrow()
let atTen = line.Coefficients[0] // Group A averages 3 at age 10.
let perYear = line.Coefficients[1] // Its score increases by 0.5 per year.
```

Centering age subtracts the mean age, 10, from each value. It moves the intercept from age 0 to age 10
and leaves the fitted scores unchanged. These illustrative scores fall exactly on the three lines.
For an example with variation around the line, see [prediction intervals](../numerics/src/Axiotypic.Statistics.Regression/README.md#predict-on-new-rows).

## Compose a formula

Now use the number of successes out of ten trials in each row. Logistic regression models the log odds
of success, `log(p / (1 − p))`, where p is the probability of success on a single attempt.
`specFor` fixes the counts and link so you can pipe different sets of predictors into it.

```fsharp
let specFor predictors =
    Binomial(successes, trials).On(predictors, Link.Logit)

let spec = Intercept + Cross(age, group) |> specFor
let fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow()
```

`Fit` returns either the fit or the reason why there is none. `GetFitOrThrow` returns the fit, or throws an exception
that gives the reason. To handle a failure yourself,
[match the result's `Value`](../numerics/src/Axiotypic.Statistics.Regression/README.md#handle-a-failed-fit).

To build a formula with operators, wrap each series in `Effect`. The category set tells the formula to treat
`group` as categorical. Addition gives each group its own intercept and a shared slope. Multiplication also
includes the interaction, which gives each group its own slope on the log odds scale.

```fsharp
let a = Effect age
let g = Effect group

let additive = Intercept + a + g
let crossed = Intercept + a * g
let equivalent = crossed |> specFor
```

The six columns of the crossed design are the intercept, age, B, C, age × B and age × C, in that order.
The additive design has four. To compare them, remove the interaction from the full specification
with `Without`. This preserves its training transformations and observations.

```fsharp
let interaction = fit.Schema.Interaction("age", "group")
let reduced = GeneralizedLinearModel.Fit(spec.Without interaction).GetFitOrThrow()
let test = LikelihoodRatioTest.Compare(reduced, fit)
let df = test.DegreesOfFreedom // 6 - 4 = 2
```

The null hypothesis says all three groups share one slope. The two interaction coefficients measure
how the slopes of B and C differ from A's. Setting both to zero gives the smaller model. The likelihood
ratio test asks whether the improvement from allowing two extra coefficients is surprising under that
hypothesis. Its p-value uses a large-sample approximation.

### Compare probabilities and odds

Row indices start at zero. At age 12, group B is row 5 and group A is row 2.

```fsharp
let probabilityB = fit.FittedValues[5] // 0.7
let probabilityA = fit.FittedValues[2] // About 0.403
let difference = probabilityB - probabilityA
let contrast = Contrast.Difference(spec.Design, 5, 2)
let estimate = fit.Estimate(contrast)[0]
let oddsRatio = exp estimate.Estimate // About 3.45
```

The probability of success is about 29.7 percentage points higher for B. The fitted odds of success are
about 3.45 times as high. `Contrast.Difference` subtracts the rows on the linear predictor scale, so the
estimate is a difference of log odds. Exponentiating converts it to a ratio of odds.

### Which operators work across languages?

[`open type`](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/import-declarations-the-open-keyword)
brings the static factories into scope. Use `Cross(age, group)` for raw series or `Effect age * Effect group`
for formula terms. Both forms include the two main effects and their interaction.

### Varying terms

The additive model estimates a separate intercept for each group. With `Varying`, groups share information
through a common distribution of deviations. For example, the [school model](../numerics/src/Axiotypic.Statistics.Regression/README.md#fit-a-mixed-effects-model)
estimates how much schools vary and pulls each school's estimate toward the overall mean.

To vary intercepts and slopes together, pass `trend + Varying(trend, group)` to `specFor`, where
`let trend = Intercept + Effect age`. Use `Varying(trend, group, Covariance.Diagonal)` for independent deviations.
Fit either specification with `GeneralizedLinearMixedModel.Fit`.

## Choose terms at runtime

The builder is useful when an option controls which terms to register. Its methods return the same
builder. Ignore the result of a conditional mutation explicitly.

```fsharp
let buildSpec includeInteraction =
    let builder =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous(age)
            .Categorical(group)

    if includeInteraction then
        builder.Interaction(age, group) |> ignore

    RegressionSpec(builder.Build(), Response.Binomial(successes, trials), Link.Logit)

let built = buildSpec true
```

The series overload of `Interaction` refers to two previously registered series. It uses the registered terms and their
transformations. If an input has several bindings, identify the intended terms by their model names instead. The builder
and formulas also accept `ReadOnlySeries<T>` through `IReadOnlySeries<T>`.

## Reuse a formula with different frames

Define a specification by name when the frame will arrive later. Qualify these factories with `Formula`
to distinguish them from the series factories opened above. In F#, `float` is a .NET `double`.

```fsharp
let ageTerm = Formula.Continuous<float>("age")
let groupTerm = Formula.Categorical<string>("group")
let formula =
    Formula.Binomial("successes", "trials")
        .On(Formula.Intercept + ageTerm * groupTerm, Link.Logit)

let fitFrame (frame: IReadOnlyDataFrame) =
    GeneralizedLinearModel.Fit(formula.Bind(frame)).GetFitOrThrow()

let observations = DataFrame()
observations.Add(age)
observations.Add(group)
observations.Add(successes)
observations.Add(trials)
let frameFit = fitFrame observations
```

Each call to `Bind` learns a schema from its training frame. To predict from a particular fit, transform
new rows with its training schema. In cross-validation, bind once per training fold and transform the
held-out rows using that fold's schema.

For example, predict the probability of success for group B at age 11. The frame supplies just the
predictors. Reusing the training schema preserves the group coding and column order.

```fsharp
let next = DataFrame()
next.Add(Series.Create([| 11. |], name = "age"))
next.Add(Series.Create([| "B" |], name = "group", categories = levels))
let rows = frameFit.Schema.Transform next
let probability = frameFit.PredictMean(rows)[0] // About 0.604
let expected = 10. * probability // About 6.04 successes in ten attempts
```

The fitted probabilities for B at ages 10 and 12 are 0.5 and 0.7. At age 11 the fitted log odds are halfway
between the log odds at those ages. The expected count can be fractional because it describes an average
over repeated sets of trials.

## Use either inference package

The same `spec` that produced the frequentist fit can supply the likelihood and coefficient order in a
Bayesian model. All six coefficients share the illustrative prior below. Check prior predictions
on the relevant age scale before using it.

```fsharp
open Axiotypic.Statistics.Bayesian

let sample (specification: RegressionSpec) =
    let model = Model()
    let beta = model.Coefficients("beta", specification.Design.Schema, prior = Normal(0., 1.))
    model.Observe("successes", specification, beta)
    model.Sample(NutsOptions(1UL))

let posterior = sample spec
```

## Computation expressions

### Frequentist model

Use an ordinary F# function to choose terms and then fit the specification. The regression package provides
`On` and `Fit` directly. There is no `glm` computation expression.

```fsharp
let makeSpec includeInteraction =
    (if includeInteraction then crossed else additive) |> specFor

let results = [ makeSpec false; makeSpec true ] |> List.map GeneralizedLinearModel.Fit
```

Each list element holds a fit or a reason for failure. To compare nested models, use the
[reduction of a single specification](#compose-a-formula) above so the fits share the same response object.

### Bayesian model

A Bayesian expression has a different job. It can compose operations that add parameters and observations
to one graph. It still takes the bound `spec` from the formula or builder. First consider the same six
independent standard normal priors as in the [direct model](#use-either-inference-package).

```fsharp
open Axiotypic.Statistics.Bayesian.FSharp

let logistic =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        do! observe "successes" spec beta
    }

let model = build logistic
```

This saves little over calling `Model.Coefficients` and `Model.Observe` directly. The stronger case is
a reusable prior in which the scale of one distribution is itself an unknown parameter. The example below
changes the prior. Sharing a scale across coefficients is illustrative. Consider the predictors' units
and the intercept separately when choosing priors for an analysis.

```fsharp
let sharedPrior schema =
    bayes {
        let! scale = parameter "scale" (HalfNormal 1.)
        return! coefficients "beta" schema (Normal(Expr.FromDouble 0., scale))
    }

let withSharedScale =
    bayes {
        let! beta = sharedPrior spec.Design.Schema
        do! observe "successes" spec beta
    }
```

A regular F# function can take a `Model` argument and register the same prior. The expression lets the
caller combine fragments without passing that mutable model around. The cost is another set of functions
to learn and maintain alongside the direct API.

| Construct | Meaning |
| --- | --- |
| `bayes { ... }` | Describe a reusable sequence of graph operations. |
| `let! x = step` | Run a step in the current graph and bind a symbolic result, such as a coefficient vector. |
| `let x = ...` | Compute an ordinary F# value or construct an expression from existing symbols. |
| `return value` | Pass a value, including a record of expressions, to the caller. |
| `return! step` | Give the caller the result of another step in this graph. |
| `scope "school" step` | Prefix declarations made by this step in the same model. |
| `do! observe ...` | Register a likelihood and return unit. |
| `build program` | Allocate a fresh model and run a complete program once. |
| `model.Sample(...)` | Run inference explicitly after construction. |

Keep the model and name prefix in a private construction context. Each `build` starts with a fresh model.
Bind a component once to share its parameters. Run it under two scopes for two sets of declarations.
The [companion API](bayesian-fsharp-api.md) develops a reusable varying effect, combines it
into a hierarchical model and specifies the [builder operations](bayesian-fsharp-api.md#construction-and-naming).

### What the Bayesian expression shares

Keep `bayes` as an optional F# layer over the public graph API. Each operation should delegate to the
same validation and graph construction as its direct counterpart. A reusable prior should work in a
regression or a model with no design matrix. Sampling stays explicit in both cases.

## Compatibility checks

- Compile the builder and formula examples against the public assemblies. Test both languages.
  Keep a single-argument `Fit(spec)` available as a function value and keep array and series calls clear.
- Compare `spec`, `equivalent`, `built` and `formula.Bind(observations)`. Require identical column order,
  matrix values, counts and predictions at fixed coefficients. Also check the additive branch and a
  read-only series. Reuse a single bound spec for any contrasts shared between fits.
- Compare direct C# and F# graph calls with the Bayesian expression for each prior separately. Check
  parameter order, log density and gradients at fixed positions. Build twice to detect shared state.
  Check that duplicate names and incompatible schemas produce consistent errors.
- Pass a model built in F# to C# for sampling and inspect the result in F#. Compare seeded draws in the
  same numerical environment. Keep independent known-answer tests for statistical correctness.
