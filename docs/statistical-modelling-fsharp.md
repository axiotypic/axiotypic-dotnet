# Statistical modeling in F#

**Design goal.** F# is a first-class language for expressing probabilistic models over Axiotypic's
computational graph and inference engine. The [shared API design](statistical-modelling.md#design-goals)
covers the builder, formulas and a Bayesian computation expression. The [runnable consumer](design-graph.fsx)
checks the builder, formulas, contrasts, graph, custom log density, NUTS, named posterior draws,
prediction and model comparison. The [Gaussian regression sample](../numerics/samples/GaussianRegression/)
fits a formula with offsets and computes nested tests and prediction intervals. The
[logistic sample](../numerics/samples/LogisticRegression/) uses three ways to specify a model for grouped counts.
It compares slopes and predicts probabilities. The [Poisson sample](../numerics/samples/PoissonRegression/)
accounts for unequal observation times. Each folder has a C# app, an F# script and instructions for both.
The [Bayesian computation expression](bayesian-fsharp-api.md) is available from source.

Use the builder or a formula for a regression specification. Call the graph API directly or use
`bayes { ... }` to compose a probabilistic model. Both routes produce an ordinary `Model` that can be
passed between F# and C# without conversion.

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

## Start with Numerics series

These synthetic series use the existing Numerics API. The group keys are unordered. The
[default coding](statistical-modelling.md#coding-categorical-inputs) chooses A as the reference.
Use age in years throughout this example.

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

The [runnable example](design-graph.fsx) uses the same formula API from F# and verifies its compiled graph against the
builder. Given the named age and group series above, a complete Gaussian specification looks like this.

```fsharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let score = Series.Create([| 2.; 3.; 4.; 3.; 5.; 7.; 4.; 6.; 8. |], name = "score")
let spec = Gaussian(score).On(Intercept + Cross(age, group), Link.Identity)
let centered = Continuous(age, center = Center.Mean)
let adjusted = Gaussian(score).On(Intercept + centered * Effect(group), Link.Identity)
```

## Compose a formula

Use the named `Cross` function for two raw series. It includes each main effect and their interaction.
The series supply the input names, types and level set. The local function closes over the response
and link, leaving a single argument for the pipeline.

```fsharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let specFor predictors =
    Binomial(successes, trials).On(predictors, Link.Logit)

let spec = Intercept + Cross(age, group) |> specFor
let fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow()
```

`Fit` returns either the fit or the reason why there is none. `GetFitOrThrow` returns the fit, or throws an exception
that gives the reason. To handle a failure yourself,
[match the result's `Value`](../numerics/src/Axiotypic.Statistics.Regression/README.md#handle-a-failed-fit).

For algebraic composition, `Effect` wraps one series in a descriptor and infers its role using the
same metadata rules. Keep these ordinary operators on the descriptor types.

```fsharp
let a = Effect age
let g = Effect group

let additive = Intercept + a + g
let crossed = Intercept + a * g
let equivalent = crossed |> specFor
```

The crossed design has six columns. In order these are the intercept, age, B, C, age × B and age × C.
The additive design has four. To compare nested fits, remove the interaction from the bound full
specification using `Without`. That preserves its training transformations and observation set.

### Which operators work across languages?

[`open type`](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/import-declarations-the-open-keyword)
brings the static factories into scope. In an F# 11 consumer of a C# 14 prototype, raw `age * group` failed with FS0001
even with the extension operators in scope. Multiplying two `Effect` values worked, as did calling `Cross(age, group)`.
Keep the C# extension syntax optional. Publish ordinary static functions and ordinary term operators together so F#
users can choose either form without redefining arithmetic or referencing a separate package.

### Varying terms

For a categorical grouping series, `additive` above includes fixed differences between groups.
The `Varying` function expresses partial pooling. Use `let line = Intercept + Effect age` and pass
`line + Varying(line, group)` to `specFor`. This allows a correlation between intercept and slope
deviations. Use `Varying(line, group, Covariance.Diagonal)` for the independent Gaussian case.
A mixed model needs a [suitable inference method](hierarchical-formulas.md#consume-the-same-specification).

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
and formulas must also accept `ReadOnlySeries<T>` through `IReadOnlySeries<T>`.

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

The F# companion provides `bayes` for probabilistic modeling. A dedicated `glm` expression is deferred.
The two examples below explain the distinction.

### Frequentist model

The following `glm` block is a comparison only.

A [computation expression](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/computation-expressions)
can offer named clauses. Here `glm` constructs a `RegressionSpec`. Fitting remains an explicit operation.

```fsharp
let declared =
    glm {
        response (Binomial(successes, trials))
        predictors (Intercept + Cross(age, group))
        link Link.Logit
    }

let declaredFit = GeneralizedLinearModel.Fit(declared).GetFitOrThrow()
```

The three lines read like a model description. They also repeat much of what
`Binomial(successes, trials).On(Intercept + Cross(age, group), Link.Logit)` already expresses.
The formula is especially convenient when varying the predictors.

```fsharp
let makeSpec includeInteraction =
    (if includeInteraction then crossed else additive) |> specFor
```

An F# builder can implement each clause as a custom operation. The prototype required `response`,
`predictors` and `link` in order. Each operation accepted the previous step's result, and `Run` required
a complete specification. Omitting `link` failed at compile time, but the error described an incompatible
tuple. Supporting arbitrary clause order would complicate the builder. Ordinary function arguments already
require all three inputs and allow the same shared validation for counts, lengths and links.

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
