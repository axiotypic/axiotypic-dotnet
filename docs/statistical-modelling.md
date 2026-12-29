# A common API for statistical models

**Implementation status.** Four projects are packages. Version 0.22.0 and earlier do not include Bayesian or its F#
companion. Versions up to 0.24.0 use the [old names](../README.md#packages-with-new-names).

- [Modeling](../numerics/src/Axiotypic.Statistics.Modeling/README.md) provides the design builder, formulas over series
  and frames, Gaussian, binomial and Poisson responses, offsets and contrasts.
- [Regression](../numerics/src/Axiotypic.Statistics.Regression/README.md) provides Gaussian, logistic and Poisson
  fits, mixed-effects fits, tests of nested models, prediction and bootstrap intervals.
- [Bayesian](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) provides the differentiable graph, hierarchical models,
  NUTS, diagnostics, named posteriors, prediction, model comparison and sequential updates.
- The [F# companion](../bayesian/src/Axiotypic.Statistics.Bayesian.FSharp/README.md) provides the `bayes`
  computation expression over the same graph.

You can set a [prior for each column](#assign-a-prior-to-a-design-column), but not for a whole term at once. The
[plan](statistical-modelling-plan.md#what-exists-and-what-remains) links to the open tasks. All data are synthetic. The
starting point is the existing [DataFrames](../numerics/src/Axiotypic.DataFrames/README.md) and
[Statistics](../numerics/src/Axiotypic.Statistics/README.md) libraries. Run the two analysis examples separately with
the common setup and the indicated namespaces in scope.

## Design goals

**Make F# a first-class language for expressing probabilistic models over Axiotypic's computational graph
and inference engine.** F# and C# programs should be able to define priors, compose model components,
observe data, run inference and inspect results through the same public APIs.

Support three complementary ways to describe a model.

| Approach | Purpose |
| --- | --- |
| Builder | Construct a design programmatically, including terms selected at runtime. |
| Formula | Compose statistical terms and bind a reusable specification for either inference method. |
| Bayesian composition | [C# methods](bayesian-csharp-api.md) and [F# computation expressions](bayesian-fsharp-api.md) |

The builder and formula are equal public APIs in both languages. They share term expansion, validation, coding, schema
construction and response binding. Both produce a `RegressionSpec`. A Bayesian model can consume that specification
or use graph operations directly. The [F# computation expression](statistical-modelling-fsharp.md#bayesian-model) and
[C# delegates](bayesian-csharp-api.md#compose-a-model-with-functions) compose those same operations. Each approach
builds an ordinary `Model` with the same differentiation, sampling and diagnostics.

A researcher should be able to ask the same question of a regression fit and of posterior draws. Both analyses
need the same observations, predictor transformations, factor levels, coefficient order and definition of the
comparison. Each analysis chooses how to estimate the answer and express uncertainty.

## One question, two analyses

Suppose three groups tried ten tasks at each of three ages. Each row summarizes a different set of independent
trials. Does the relationship between age and success vary by group? At age 12, how do groups B and A differ?

### Describe the observations once

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

double[] ages = [8, 10, 12, 8, 10, 12, 8, 10, 12];
string[] groups = ["A", "A", "A", "B", "B", "B", "C", "C", "C"];
int[] successes = [2, 3, 4, 3, 5, 7, 4, 6, 8];
int[] trials = [10, 10, 10, 10, 10, 10, 10, 10, 10];

var design = new DesignMatrixBuilder()
    .Intercept()
    .Continuous("age", ages, center: Center.Mean)
    .Categorical("group", groups, levels: ["A", "B", "C"], coding: Coding.Treatment("A"))
    .Interaction("age", "group")
    .Build();

var response = Response.Binomial(successes, trials);
var spec = new RegressionSpec(design, response, Link.Logit);
```

The builder centers age at the training mean of 10. With A as the reference group there are **four terms
and six coefficients**. The intercept is the log odds for A at age 10. The age coefficient is the change in
log odds per year for A. The two interaction coefficients are differences in slopes relative to A.

| Row | Age | Group | Intercept | Age − 10 | B | C | (Age − 10) × B | (Age − 10) × C | Successes |
| ---: | ---: | :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 8 | A | 1 | −2 | 0 | 0 | 0 | 0 | 2 |
| 1 | 10 | A | 1 | 0 | 0 | 0 | 0 | 0 | 3 |
| 2 | 12 | A | 1 | 2 | 0 | 0 | 0 | 0 | 4 |
| 3 | 8 | B | 1 | −2 | 1 | 0 | −2 | 0 | 3 |
| 4 | 10 | B | 1 | 0 | 1 | 0 | 0 | 0 | 5 |
| 5 | 12 | B | 1 | 2 | 1 | 0 | 2 | 0 | 7 |
| 6 | 8 | C | 1 | −2 | 0 | 1 | 0 | −2 | 4 |
| 7 | 10 | C | 1 | 0 | 0 | 1 | 0 | 0 | 6 |
| 8 | 12 | C | 1 | 2 | 0 | 1 | 0 | 2 | 8 |

### Define the questions before fitting

```csharp
var schema = design.Schema;
var interaction = schema.Interaction("age", "group");
var equalSlopes = Contrast.ForTerm(interaction);

ReadOnlyDataFrame newPeople =
[
    ReadOnlySeries.Create(new double[] { 12, 12 }, name: "age"),
    ReadOnlySeries.Create(new string[] { "A", "B" }, name: "group")
];
var at12 = schema.Transform(newPeople);

const int rowA = 0;
const int rowB = 1;
var bMinusA = Contrast.Difference(at12, first: rowB, second: rowA);
```

- `equalSlopes` selects columns 4 and 5. A joint test against zero has two restrictions. Testing only the
  coefficient for B would miss a difference confined to C.
- `bMinusA` subtracts row A (index 0) from row B (index 1), giving `[0, 0, 1, 0, 2, 0]`. Multiplying by
  the coefficients gives the log odds ratio at 12. Taking just column 2 would answer the question at 10.
- The difference in probabilities needs a different calculation. Apply the inverse link to each linear
  predictor, then subtract. Applying it to the difference in log odds gives the wrong quantity.

Check the calculation with known coefficients before choosing an inference method.

```csharp
var fixedBeta = schema.BindCoefficients([0, 0.25, 1, -0.5, 0.5, -0.25]);
var logOddsRatio = bMinusA.Evaluate(fixedBeta)[0];  // 2
var means = spec.PredictMean(at12, fixedBeta);
var probabilityDifference = means[1] - means[0];    // About 0.30168
```

### Frequentist analysis

```csharp
// Also import Axiotypic.Statistics.Regression.

var full = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
var smaller = GeneralizedLinearModel.Fit(spec.Without(interaction)).GetFitOrThrow();

var joint = full.WaldTest(equalSlopes.EqualTo());
var comparison = LikelihoodRatioTest.Compare(smaller, full);
var estimate = full.Estimate(bMinusA);
var interval = estimate[0].GetConfidenceInterval(level: 0.95);
var probabilities = full.PredictMean(at12);
var difference = probabilities[1] - probabilities[0];
```

The Wald and likelihood ratio tests address equal slopes. The estimated contrast and its confidence interval
are on the log odds scale. Exponentiate the estimate and both bounds for an odds ratio. The final line gives
a point estimate of the probability difference. Its standard error needs the joint covariance of the two
predictions or paired predictions from each bootstrap fit.

### Bayesian analysis

The graph gives [named posterior draws](../bayesian/Posterior-draws.md#inspect-named-posterior-draws).
Register derived quantities before compiling or sampling.

```csharp
// Also import Axiotypic.Statistics.Bayesian.

var model = new Model();
var beta = model.Coefficients("beta", schema, prior: new Normal(0, 1));
model.Observe("successes", spec, beta);

var probabilities = spec.PredictMean(at12, beta);
model.Deterministic("log odds ratio", bMinusA.Evaluate(beta));
model.Deterministic("probability difference",
    Functions.Gather(probabilities, [1]) - Functions.Gather(probabilities, [0]));
model.Deterministic("slope differences", equalSlopes.Evaluate(beta));

var posterior = model.Sample(new NutsOptions(Seed: 1));
var logRatio = posterior["log odds ratio"];
var interval = (logRatio.Quantile(0.025), logRatio.Quantile(0.975));
var chance = posterior["probability difference"].Probability(x => x > 0);
var slopes = posterior["slope differences"].Summaries();
```

The prior gives each of the six coefficients an independent standard normal distribution for illustration.
Check it by simulating outcomes at plausible ages. The two slope differences are evaluated together at each draw.
With continuous priors the probability of exact equality is generally zero. A useful alternative is to specify
a practically negligible difference and estimate how often **both** slopes fall within that margin of A's slope.

```csharp
var margin = 0.1;  // Illustrative log odds per year.
var close = posterior.Probability(row =>
    Math.Abs(row["slope differences", 0]) < margin &&
    Math.Abs(row["slope differences", 1]) < margin);
```

Keep the draws paired and use their weights when present. A posterior probability, a credible interval and a
frequentist p-value answer different questions. The shared API defines the quantity being compared.

## Composing a model with operators

Choose the input that the program already has. A formula over series can build a specification immediately.
A formula over names can be bound to several frames. The [builder](#describe-the-observations-once) is
useful when choosing terms at runtime. All three produce a `RegressionSpec` for either inference package.

### Formulas for other responses

With the direct series import, use `Gaussian(score).On(Intercept + age * group)`
and supply `offset: Offset.Fixed(baseline)` for known shifts. With names, use
`Formula.Gaussian("score").On(terms, offset: Formula.FixedOffset("baseline"))` and bind the result to a frame. Both
produce the same `RegressionSpec` that the builder and Bayesian graph use. The same imports support Bernoulli and
grouped binomial formulas with the logit link, and Poisson formulas with the log link.

### Use series directly

Suppose `age`, `group`, `successes` and `trials` are already named series. The group series has
declared categories A, B and C. This example is independent of the earlier array example.

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var spec = Binomial(successes, trials)
    .On(Intercept + age * group, link: Link.Logit);

var fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
```

The series supply their names, element types, category keys and observations. The expression supplies
the statistical choices. To center age and compare against B, change only the predictor expression.

```csharp
var predictors = Intercept
    + Continuous(age, center: Center.Mean)
    * Categorical(group, coding: Coding.Treatment("B"));
```

| Information already on the series | How the formula uses it |
| --- | --- |
| `Name`, `Length` | Identify each input and check positional alignment. Use `WithName` for an alias. |
| `IReadOnlySeries<T>` | Infer each element type independently for mutable and read-only series. |
| `IsCategorical`, `Categories` | Keep all declared levels, including absent ones. Numeric codes stay categorical. |
| `IsNumeric` without categories | Use a continuous term in the original units. |
| `ValueLabels` | Not used. Column names show the category keys. |

The [coding defaults](#coding-categorical-inputs) make A the reference for these unordered string keys.
A string series without categories needs an explicit categorical declaration and levels. Report a missing
name or two distinct input series with the same name. Reusing the same series in multiple terms is expected.
Check that counts and predictors have equal lengths. The caller is responsible for matching row order.

**Operator scope.** Put the
[C# 14 extension operators](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/extension)
in a dedicated opt-in namespace in Modeling. The static import above enables formula composition. `+`
and `*` on raw series are reserved for these opt-in extensions. DataFrames must keep applicable operators
off the series interfaces and concrete types. An operator declared on an operand could take precedence
and silently change a numeric crossing into an elementwise calculation. The elementwise `Multiply` in
[DataFrames](../numerics/src/Axiotypic.DataFrames/SeriesPrimitives.Multiply.cs) is a named method, so it cannot conflict.

The [formula tests](../numerics/test/Axiotypic.Statistics.Modeling.Tests/FormulaTests.cs) bind `age * income` for
numeric series. They verify that the row (2, 3) produces [2, 3, 6] without an intercept for mutable, read-only and mixed
pairs. If DataFrames later adds series arithmetic operators, callers can express a crossing with
`Effect(age) * Effect(income)` or `Cross(age, income)` in either language. To call the named methods without enabling
operators, use the alias `using F = Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;` and write
`F.Cross(age, group)`.

**Binding.** The series overloads of `+` and `*` accept independently typed `IReadOnlySeries<T>` operands.
Forward them to the same expansion as `Include` and `Cross`. Keep terms that refer to series separate
from unbound names. For a series response and series predictors, `On` validates the inputs, snapshots the
data and metadata and returns an immutable `RegressionSpec` immediately. No frame lookup or second bind is
required. A read-only series can share mutable storage, so a subsequent edit must leave the spec unchanged.
Use `spec.Design.Schema.Transform(newPeople)` for prediction.

**Other .NET languages.** Expose ordinary static methods alongside the extension operators.
`SeriesFormula.Effect(series)` returns a single series term. Its type declares the ordinary multiplication
operator for crossing two effects, and the term collection declares addition. Keep `Cross(left, right)`
available for raw series. All three ways to express a crossing use the same implementation.
See the [F# examples](statistical-modelling-fsharp.md#compose-a-formula).

### Bind a reusable formula by name

Given the [data frame](#how-a-data-frame-becomes-a-model) called `observations`, a grouped logistic
regression could read as follows.

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formula;

var age = Continuous<double>("age");
var group = Categorical<string>("group");
var outcome = Binomial("successes", "trials");

var formula = outcome.On(Intercept + age * group, link: Link.Logit);
var spec = formula.Bind(observations);
var fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
```

This matches the predictors in R's `age + group + age:group`, with an explicit intercept, A as the
reference and age in years. To reproduce the centered design earlier in this document, declare
`Continuous<double>("age", center: Center.Mean)`. The two designs give different interpretations to
the group coefficients. At age 12 the B-minus-A row is `[0, 0, 1, 0, 12, 0]` with raw age and
`[0, 0, 1, 0, 2, 0]` with centered age. Adjust the joint prior when comparing the two Bayesian models.

`Binomial("successes", "trials")` selects integer counts by name. Binding calls `Response.Binomial` with
both series. This preserves the denominators in
[R's proportion and trials formulation](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/family.html).
Dividing counts first can lose information and integer division can silently discard the fraction.
Passing the denominator again as a frequency weight would count the trials twice.

### Term algebra

Use the [R formula conventions](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/formula.html)
where C# has a natural equivalent. The last three expressions specify the same ordered terms.

```csharp
var additive = Intercept + age + group;
var expanded = additive + Interaction(age, group);
var crossed = Intercept + age * group;
var named = Include(Intercept, Cross(age, group));
```

| Expression | Meaning |
| --- | --- |
| `Intercept + age` | Include a constant and the age term. Omit `Intercept` for no constant. |
| `age + group` | Combine terms in first-declared order. Neither input changes. |
| `Interaction(age, group)` | Construct just the product term. Its main effects must be in the final model. |
| `age * group` | Expand to `age + group + Interaction(age, group)`. Multiplication binds before addition. |
| `outcome.On(terms, link)` | With names, return a formula. With series, bind directly to a specification. |
| `formula.Bind(frame)` | Resolve source columns, learn the training schema and return a `RegressionSpec`. |

- **Small public surface.** The static `Formula` factories produce descriptors. A `MainEffect` is a single-term
  `TermSet`. Define `TermSet + TermSet` on `TermSet` and `MainEffect * MainEffect` on `MainEffect`, both returning a new
  `TermSet`. The operators delegate to `Include` and `Cross`. This keeps `age * group * site` out of the two-way API. A
  bound `Term` has column indices and belongs to one schema. An unbound descriptor has neither.
- **Identity.** Reusing a declaration is idempotent. For example, `age + age * group` includes age once.
  Compare source names, types, transforms, levels, coding and equality rules. Reject conflicting definitions
  of the same source. Recognize a reversed interaction as the same pair and retain its first ordering.
  Expand and normalize before calling the builder so it still receives each term once.
- **Validation.** Check hierarchy when the formula is complete. Keep the response separate from the
  predictors. In [C#](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/operator-overloading)
  `~` is unary and `:` cannot be overloaded as an interaction operator. Prefer `On` and `Interaction` to a
  substitute punctuation convention. Use the bound `spec.Without(term)` for nested fits so both models
  retain the same observations and transforms.
- **Binding by name.** `On` returns a `RegressionFormula`. Each `Bind` learns a fresh schema with the same
  selection and validation as the builder. Use `spec.Design.Schema.Transform(newPeople)` to predict with the
  training schema. Both fits can use the bound specification directly.

```csharp
// Also import Axiotypic.Statistics.Bayesian.
var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, prior: new Normal(0, 1));
model.Observe("successes", spec, beta);
```

Test equality of the expanded, crossed and named forms and the equivalent builder output. Compare term order,
numeric columns, response counts, prediction rows and contrasts. A separate bind can produce equivalent
columns in a different schema. Pass the same bound object to both fits when sharing contrasts.

### Varying intercepts and slopes

The [hierarchical formulas](hierarchical-formulas.md) extend both series and named terms. For a population line
`line = Intercept + Effect(age10)`, use `line + Varying(line, school)` to let both coefficients vary together. The C#
shorthand is `line + (line | school)`. Use `Covariance.Diagonal` explicitly for independent Gaussian deviations. Keep
the same `On` and `Bind` operations. Preserve the population design and bind the varying terms separately. Specify
[scale and correlation priors](bayesian-correlated-effects.md) in the Bayesian model after binding.

## Projects and dependencies

Place the common contracts in a small `Axiotypic.Statistics.Modeling` project in the [Numerics family](../README.md#families).
This lets the regression package and the Bayesian family depend on one representation.

| Project directory | Modeling dependencies | Responsibility |
| --- | --- | --- |
| `numerics/src/Axiotypic.Numerics` | None | Tensors, random streams and least squares |
| `numerics/src/Axiotypic.DataFrames` | None | Frames and series |
| `numerics/src/Axiotypic.Statistics` | None | Statistics, distributions and numeric regression |
| `numerics/src/Axiotypic.Statistics.Modeling` | None | Terms, encoding, design, responses, links and contrasts |
| `numerics/src/Axiotypic.Statistics.Regression` | Modeling | Estimation, covariance, tests and diagnostics |
| `bayesian/src/Axiotypic.Statistics.Bayesian` | Modeling | Priors, expressions, inference and prediction |
| `bayesian/src/Axiotypic.Statistics.Bayesian.FSharp` | Bayesian, Modeling | F# computation expression and functions |

Keep Regression and Bayesian independent. The common project has no reference to a fitted result, an expression
graph or a sampler. Bayesian supplies expression overloads of `Evaluate`, `LinearPredictor`, `InverseLink` and
`PredictMean` as extension methods. Statistics retains `LinearRegression.Fit(x, y)` and the
[least-squares and multiple regression APIs](../numerics/Least-squares.md). Regression uses those
results for Gaussian models and adds term metadata, contrast tests and schema-based predictions.

Follow the [family layout](development.md#layout-of-a-family) for tests, benchmarks and solution filters. All packages
take [one version](versioning.md#one-version) and ship together. Keep shared types in one assembly initially. A separate
package for each kind of term, response or contrast would force consumers to coordinate versions for one design.

### F# assembly

Publish `Axiotypic.Statistics.Bayesian.FSharp` as a separate assembly and optional NuGet package in the Bayesian family.
F# callers can use the builder, formulas and direct graph API from the shared packages alone. Add the companion when an
application wants the [Bayesian computation expression](statistical-modelling-fsharp.md#bayesian-model).

| Public surface | Where it belongs |
| --- | --- |
| `DesignSchema`, `RegressionSpec`, terms, contrasts and `GroupIndex<T>` | `Axiotypic.Statistics.Modeling` |
| `Model`, `ModelScope`, `Expr`, priors, inference, diagnostics and saved draws | `Axiotypic.Statistics.Bayesian` |
| `Step<'T>`, `bayes`, `build` and functions that compose graph operations | `Axiotypic.Statistics.Bayesian.FSharp` |

The companion uses public graph methods and references Modeling directly for the schema and specification
in its signatures. Keep the representation of `Step<'T>` private. The companion depends on `FSharp.Core`.
Its `build` function returns the same `Axiotypic.Statistics.Bayesian.Model` that a C# application constructs. Code
in either language can sample it, inspect the same posterior and read the same files.

Putting both assemblies in one package would make the F# dependency part of every core installation. A separate package
costs an extra reference for computation expression users and keeps the core independent of the F# runtime.

Start with named functions and ordinary term operators in Modeling. Consider a further F# package only
if repeated use reveals a need for substantial language-specific functionality shared across families.
The [implementation plan](statistical-modelling-plan.md#first-class-f-support) covers delivery and tests.

## From inputs to a design

### Build once and reuse the schema

| Type | Public surface |
| --- | --- |
| `DesignMatrixBuilder` | `Intercept()`, `Continuous(...)`, `Categorical(...)`, `Interaction(...)`, `Build()` |
| `DesignSchema` | `Terms`, `Columns`, `ColumnCount`, `Term(name)`, `Interaction(left, right)`, `Transform(data)` |
| `DesignMatrix` | `Schema`, `RowCount`, `ColumnCount`, `this[row, column]`, `RowSpan(row)`, `AsTensorSpan()` |
| `CoefficientVector` | `Schema`, `Length`, `this[index]`, `AsReadOnlySpan()` |
| `Term` | `Id`, `Kind`, `Name`, `Inputs`, `ColumnIndices` |
| `DesignColumn` | `Index`, `TermId`, `Components`, `DisplayName` |
| `GroupIndex<T>` | `Name`, `Keys`, `Count`, `RowCount`, `Codes` |

1. **Declare.** The builder starts empty. Request the intercept explicitly. Supply one value per observation.
   Copy inputs when added so a caller can reuse a buffer. All column lengths must agree. For an intercept-only
   design use `new DesignMatrixBuilder(rowCount: n).Intercept().Build()` and predict with
   `schema.Transform(rowCount: m)` when there are no input columns to determine the row count.
   For series inputs, allow `builder.Interaction(age, group)` to refer to the same two series instances
   already registered as main effects. Reuse the registered transforms without reading the values again.
   Reject unregistered or ambiguous inputs. Use the model names to disambiguate multiple registrations.
2. **Learn.** `Build()` resolves centering, scaling, levels, coding and column order from the training data.
   It returns an immutable design owning the encoded values. Its schema contains everything needed to repeat
   the transformation without keeping the training observations.
3. **Transform.** `schema.Transform(data)` produces a new design with the same schema. Match inputs by ordinal
   name and declared type. Check for missing or duplicate inputs and inconsistent lengths. Ignore unrelated
   columns. New rows may be in any order. Preserve the supplied row order and the original column order.
4. **Reuse.** Fit each cross-validation fold's schema on its training partition. Transform its validation rows
   with that schema. For a new outcome at an existing fixed design, reuse the matrix. For a pairs bootstrap,
   call `spec.SelectRows(indices)` to copy each sampled row, including repetitions, with its response,
   trials and offset. [PairsBootstrap](../numerics/src/Axiotypic.Statistics.Regression/README.md#pairs-bootstrap-intervals)
   retains the original schema for every refit, so each coefficient and contrast has a fixed interpretation.

For the example, both new ages are 12. They must both encode as 2. Recentering on the prediction rows would
silently answer the question at age 10. Group C is absent but its columns must remain present.

### How a data frame becomes a model

Use the existing [DataFrames](../numerics/src/Axiotypic.DataFrames/README.md) types for input, including
`IReadOnlyDataFrame` for `schema.Transform(frame)`. This allows both mutable and read-only frames to supply
training or prediction data. A frame already groups named series. A second table type for predictors would
duplicate that work. Keep span overloads so a caller with arrays can still build the model directly.

| Data | Model interpretation | Example |
| --- | --- | --- |
| `IReadOnlyDataFrame` | Select predictors, response inputs and optional offsets | Four input series, nine rows |
| `IReadOnlySeries<double>` | Continuous term with a learned center | Age gives column 1 |
| `IReadOnlySeries<string>` | Categorical term with a chosen coding | Group gives columns 2 and 3 |
| The same age and group series | Interaction of their encoded columns | Columns 4 and 5 |
| No source series | Intercept | Column 0 |
| Two `IReadOnlySeries<int>` | One grouped binomial response | Successes and trials give no predictor columns |

The resulting `DesignMatrix` owns a rectangular array of doubles. Each `DesignColumn` describes a coefficient
position and how to generate its values. It holds no observations. The matrix stores those values once.
A column of a row-major matrix is generally strided, whereas an
[`IReadOnlySeries<T>`](../numerics/src/Axiotypic.DataFrames/IReadOnlySeries.T.cs) promises contiguous elements.
Keep `DesignColumn` as metadata. Exporting an encoded column as a series for inspection would require a copy.

The following code uses the four arrays from the example.

```csharp
ReadOnlyDataFrame observations =
[
    ReadOnlySeries.Create(ages, name: "age"),
    ReadOnlySeries.Create(groups, name: "group", categories: new ReadOnlyCategorySet<string>(["A", "B", "C"])),
    ReadOnlySeries.Create(successes, name: "successes"),
    ReadOnlySeries.Create(trials, name: "trials")
];
IReadOnlyDataFrame data = observations;
```

The series overloads produce the same design and response as the span calls.

```csharp
var fromFrame = new DesignMatrixBuilder()
    .Intercept()
    .Continuous(data.RequireUniqueSeries<double>("age"), center: Center.Mean)
    .Categorical(data.RequireUniqueSeries<string>("group"))
    .Interaction("age", "group")
    .Build();

var grouped = Response.Binomial(data.RequireUniqueSeries<int>("successes"), data.RequireUniqueSeries<int>("trials"));
var fromSeries = new RegressionSpec(fromFrame, grouped, Link.Logit);
```

- **Selection.** [Frame lookup](../numerics/src/Axiotypic.DataFrames/ReadOnlyDataFrame.cs) returns the first
  matching name. Use the `RequireUniqueSeries<T>(name)` extension in Modeling over
  [`IReadOnlyDataFrame`](../numerics/src/Axiotypic.DataFrames/IReadOnlyDataFrame.cs). Find exactly one match
  before checking its type. Apply the same rule in `Transform`. For duplicate or unnamed series, select by
  index, check the type and pass a model name explicitly, for example `builder.Continuous("age", ageSeries)`.
- **Rows.** `frame.Count` counts columns. Use the selected series' `Length` for rows. Check all lengths and
  align by position. Callers must join or reorder independently collected columns before building a design.
- **Meaning.** [Series metadata](../numerics/src/Axiotypic.DataFrames/IReadOnlySeries.cs) describes the source.
  Integer group codes can be both `IsNumeric` and `IsCategorical`. Categorization takes precedence. Reject
  continuous use of a categorical series until the caller supplies numeric scores. Value labels are not used.
- **Ownership.** Resolve typed series once and read `AsReadOnlySpan()`. Snapshot the values and the metadata
  needed for encoding when added. Editing the source or its category set later must leave the design unchanged.
  At prediction use the training keys, order and comparer even if the new frame has different display labels.

### Numeric storage and tensor axes

Use generic inputs with checked conversions to `double` for the initial fitting path. Recognize missing values
in their original type before conversion. A category retains its original key type.
Use a dense rank-2 tensor with observations along dimension 0 and coefficients along dimension 1.
`AsTensorSpan()` returns a borrowed `ReadOnlyTensorSpan<double>` over owned row-major storage.
`RowSpan(i)` returns a `ReadOnlySpan<double>`. Allow `schema.TransformInto(data, destination)` to fill a
caller-provided rank-2 `TensorSpan<double>` of the exact required shape. Honor strides. Never retain a span
in an object or capture mutable caller storage in a fit. Keep the experimental matrix type out of the contract.

Use ordinary spans for a coefficient vector, a response or a single contrast. Use tensor spans when the
axes have separate meanings. Keep the schema alongside the tensor. Shape alone cannot identify a coefficient.

| Quantity | Axes in order |
| --- | --- |
| Design for fitting or prediction | Observation, coefficient |
| Joint contrast | Restriction, coefficient |
| Coefficient covariance | Coefficient, coefficient in the same schema |
| Posterior coefficients for one chain | Draw, coefficient in schema order |
| Posterior coefficients across chains | Chain, draw, coefficient in schema order |
| Posterior predictions or pointwise log likelihood | Chain, draw, observation |
| Draw weights or a single coefficient for diagnostics | Chain, draw |

A Bayesian adapter can consume `design.AsTensorSpan()` in a matrix constructor that copies logical rows.
It can also share immutable owned storage through a dedicated adapter. Any borrowed span ends at the call.
For a vector of coefficients, preserve its named dimension and the schema's column identities with the draws.
For a grouped binomial response, the observation axis has one entry per row even when trial counts differ.

### Terms and columns

A term represents one predictor, an interaction or the intercept. A column is a numerical coordinate in its
encoding. Keep both identities, as in the term assignment of
[R's model matrix](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/model.matrix.html).

| Term in the example | Column indices | Components |
| --- | --- | --- |
| Intercept | 0 | Constant 1 |
| Age | 1 | Centered age |
| Group | 2, 3 | B relative to A, C relative to A |
| Age × group | 4, 5 | Centered age multiplied by each group column |

For example, `schema.Columns[4]` belongs to `schema.Interaction("age", "group")`. Its first component
refers to centered age and its second to the treatment coding column for B. This lets a report identify the
coefficient even if the source data uses numeric group keys and the display labels change.

- **Identity.** Require unique, nonblank input names. Compare names using ordinal, case-sensitive equality.
  Term IDs and column indices are scoped to a schema. A term records its constituent inputs. Each column records the
  contributing input and coding column for every component. Never parse `DisplayName` to recover identity.
  Treat a name such as `age:group` literally. Look up a product by its operands.
- **Order.** Put the intercept first, followed by terms in declaration order. Column and row indices start
  at zero. Build the Cartesian product of two terms' columns in declaration order, with the right operand
  varying fastest. Reject duplicate terms, including the reverse of an existing interaction.
- **Continuous inputs.** Default to the original units. Support `Center.Mean` and a supplied center.
  Scaling follows centering. A supplied divisor must be finite and positive. If scaling by the training sample
  standard deviation, reject a zero or undefined divisor. Store the actual center and divisor in the schema.
- **Interactions.** Initially accept two previously declared main effects. Include both lower-order terms.
  Multiply the encoded columns element by element. Reject an attempt to remove a main effect used by a retained
  interaction. Requiring an explicit reduction makes the hypothesis clear.
- **Compatibility.** Bind coefficients, prediction matrices and contrasts to the originating schema. Reject
  a different schema even when the width matches. A persisted design needs a versioned description of the
  ordered inputs, transforms, level keys, comparers, coding matrices and term-to-column map. On load, validate
  those fields before rebinding IDs. Reject unsupported custom comparers during export.

### Coding categorical inputs

Use **coding** to choose columns and a **contrast** to compare coefficients. A single coding can answer many questions.
The examples follow [R's contrast matrices](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/contrast.html).

| Coding for levels A, B, C | A | B | C |
| --- | --- | --- | --- |
| `Coding.Treatment("A")` | 0, 0 | 1, 0 | 0, 1 |
| `Coding.Sum()` | 1, 0 | 0, 1 | −1, −1 |
| `Coding.Indicators()` | 1, 0, 0 | 0, 1, 0 | 0, 0, 1 |

Treatment coding makes the intercept the reference group's value at zero on the transformed predictors. With sum coding
and the same interaction structure, it is the unweighted mean of the group linear predictors there. Full indicators
give one coefficient per level in a one-factor model without an intercept. Allow one full-indicator factor in an
intercept-free design. Reject interactions with it when the other main effect is present, since the interaction columns
sum to that effect. Never switch coding implicitly when the intercept is omitted. Report an error if a category then has
no chosen coding, unless one category uses full indicators. Check numerical rank at fit time.

- Reuse the declared keys of a [category set](../numerics/src/Axiotypic.DataFrames/IReadOnlyCategorySet.T.cs).
  For ordered categories keep the declared order. Ordinal values remain categorical unless the caller
  explicitly supplies numeric scores. Sort unordered text keys by ordinal string comparison and unordered
  integer keys in ascending numeric order. This defines coefficient order without making the
  variable ordinal. Never take the order from set enumeration, the order of rows or display labels.
- Default to treatment coding with the first key in that order as the reference. Expose the resolved keys,
  reference and coding on the schema. Allow an explicit reference or level order. Require explicit levels
  for raw inputs without category metadata and keys without a supported ordering rule. Preserve these
  choices for prediction even if the new series lists the categories differently.
- Preserve the source equality comparer, including an
  [explicit comparer](../numerics/src/Axiotypic.DataFrames/ICategorySetComparerProvider.cs). Reject equivalent
  duplicate levels, missing level keys and a reference outside the set. Check an explicit level list against
  the declared categories when both are supplied.
- Retain declared but unobserved levels and report any resulting rank deficiency. Reject an unknown prediction level and
  identify the input and row. A previously unseen group in a hierarchical model needs its own probabilistic treatment.
- **DataFrames integration.** `IReadOnlySeries<T>.Categories` is exposed through the non-generic base interface.
  Check for `IReadOnlyCategorySet<T>` before reading keys. The built-in sets keep their comparers
  [internal](../numerics/src/Axiotypic.DataFrames/CategorySet.cs). Use the public
  [CategoryLookup](../numerics/src/Axiotypic.DataFrames/CategoryLookup.cs) to
  snapshot level lookup with the same equality rules as `CategoryCounts`. For a custom set whose rules cannot
  be recovered, require the caller to supply them. Default equality could silently recode a group.
- A later `Coding.Custom` can take a finite matrix with one row per level and named, independent columns.
  Check rank together with the intercept. The builder supports treatment, sum and full indicator coding.

### How coding changes a prior

Suppose a, b and c are independent standard normal coefficients. With A as the treatment reference, the group means
on the linear predictor scale are A = a, B = a + b and C = a + c. Both B and C inherit the uncertainty in a. Their
covariance is Var(a) = 1 and their variances are 1 + 1 = 2. The difference B − A is just b. With three indicators and
no intercept, each group gets its own independent coefficient.

| Design | Prior predictions for (A, B, C) | Group variances | Cov(B, C) | Var(B − A) |
| --- | --- | --- | ---: | ---: |
| Intercept, treatment A | (a, a + b, a + c) | (1, 2, 2) | 1 | 1 |
| Intercept, treatment B | (a + b, a, a + c) | (2, 1, 2) | 1 | 1 |
| Indicators alone | (a, b, c) | (1, 1, 1) | 0 | 2 |

For example, a draw of (0.5, −1, 2) predicts (0.5, −0.5, 2.5) with reference A and (−0.5, 0.5, 2.5) with reference B.
Changing the reference and assigning fresh independent priors moves the narrowest prior to the new reference. To
preserve the original predictions instead, transform the same draws to (a + b, −b, c − b) for reference B. The new
coefficients are then dependent.

Compare prior predictions before seeing any responses by keeping the level order and random seed fixed. Each row
represents one group. The predictions omit observation noise.

```csharp
static VariableDraws PriorMeans(string reference)
{
    string[] groups = ["A", "B", "C"];
    var design = new DesignMatrixBuilder().Intercept()
        .Categorical("group", groups, groups, Coding.Treatment(reference)).Build();
    var model = new Model();
    var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
    model.Deterministic("means", Functions.Dot(design, beta));
    return model.SamplePrior(1000, 42)["means"];
}

var before = PriorMeans("A");
var after = PriorMeans("B");
// Compare before.Draws(0) with after.Draws(0) for group A, and Draws(1) for B.
```

### Group membership

A grouping variable can identify observations that share a parameter. `GroupIndex.Create(series)` snapshots the ordered
keys and one zero-based code per row using the same category rules. All levels have coordinates, including the level
that would serve as a treatment reference in a fixed design. In a model graph, look up the effects with the index
itself, as in the [varying intercept example](../bayesian/Groups.md#compose-a-varying-intercept). Keep this index
separate from the encoded design columns. A grouping variable only contributes fixed effects when explicitly included as
a term. See the [shared group contract](bayesian-fsharp-api.md#group-membership).

## Contrasts and hypotheses

The [implemented operations](../numerics/src/Axiotypic.Statistics.Modeling/README.md#contrasts-and-reduced-specifications)
include covariance propagation, reduction and [symbolic evaluation](../bayesian/src/Axiotypic.Statistics.Bayesian/RegressionExpressions.cs).
Regression adds [estimates and tests](../numerics/src/Axiotypic.Statistics.Regression/README.md#test-coefficients-and-terms)
for a fitted model.

A `Contrast` stores a schema and one or more labeled rows of coefficients, **L**. `Evaluate` computes **Lβ**. A
`LinearHypothesis` pairs that contrast with a target vector **r** to ask whether **Lβ = r**. The target defaults to zero
for a test. It has no effect on the estimate. A contrast need not sum to zero in coefficient coordinates.

| Construction | Meaning |
| --- | --- |
| `Contrast.ForColumn(column)` | One coefficient, selected by column identity |
| `Contrast.ForTerm(term)` | One unit row for every column of the term, in schema order |
| `Contrast.Difference(rows, first, second)` | Row at `first` minus row at `second` |
| `Contrast.Linear(schema, weights)` | One finite weight per column, including the intercept |
| `Contrast.Stack(rows)` | Several one-row contrasts on the same schema, in input order |
| `contrast.EqualTo(target)` | One finite target per row, expressed on the same scale |

For the example, an explicit contrast provides an independent check on the row-based construction.

```csharp
var check = Contrast.Linear(schema, [0, 0, 1, 0, 2, 0]);
var twiceTheOdds = check.EqualTo([Math.Log(2)]);
var test = full.WaldTest(twiceTheOdds);
```

- **Frequentist.** `Estimate` returns a `ContrastEstimate` with **Lβ̂** and covariance **L V Lᵀ**, where **V** is
  the chosen coefficient covariance. Indexing selects a row with its estimate, standard error and marginal confidence
  interval. `WaldTest` tests all restrictions jointly. Report the reference distribution and degrees of freedom. Reject
  incompatible dimensions, non-estimable contrasts and dependent joint test rows with an explanation. A matrix rank
  check belongs to the fitting or testing algorithm. A contrast can still be evaluated on a supplied coefficient vector.
- **Bayesian.** Evaluate each row at each draw. A single row returns a scalar expression, multiple rows a
  vector with labels. Calculate nonlinear quantities such as odds ratios per draw before summarizing.
  `EqualTo` supplies a reference value for comparisons. It does not introduce a point mass into a continuous prior.
- **Recoding.** Changing the reference level changes individual coefficients. Given the same predictor values,
  the B-versus-A contrast constructed from the two rows remains the same estimand. An unpenalized full-rank fit
  should give the same answer after recoding. Independent normal priors on the new coefficients generally imply
  a different prior on the group means. Transform the joint prior too when checking Bayesian equivalence.
- **Offsets.** A row contrast acts on **Xβ**. If the two fixed offsets differ, add their difference to the
  estimate of the linear predictor difference. For a test, subtract that known difference from the target.
  A difference of response means generally needs the two full predictors, including their offsets.

## Responses, links and observations

`RegressionSpec` binds a population design, typed response, link, optional fixed offsets and any
[varying blocks](hierarchical-formulas.md#what-the-formula-binds). A response owns the observations
and their sampling units. Its `Count` equals the design's row count. Store the original
counts for a grouped response. One row of ten trials gives one likelihood contribution.

| Factory | Input per row | Initial link | `PredictMean` returns |
| --- | --- | --- | --- |
| `Response.Gaussian(y)` | Finite real value | `Link.Identity` | Expected value |
| `Response.Bernoulli(y)` | Zero or one | `Link.Logit` | Probability of success |
| `Response.Binomial(successes, trials)` | `0 ≤ successes ≤ trials`. A count shared by all rows must be positive | `Link.Logit` | Probability per trial |
| `Response.Poisson(counts)` | Non-negative integer count | `Link.Log` | Expected count including any exposure |

`RegressionSpec` exposes `Design`, `Response`, `Link` and optional `Offset`. `Varying` holds the ordered group blocks.
The `Response` base type supplies `Family` and `Count`. Each factory returns a concrete type exposing its
observations as read-only spans. For example, `BinomialResponse` exposes `Successes` and `Trials` as
`ReadOnlySpan<int>` and `GaussianResponse` exposes `Values` as `ReadOnlySpan<double>`. Keep a separate
missing-value mask for integer observations. Check integer conversions for fractional values and overflow.

Counts are integers. A binomial response accepts one common trial count or a vector. Validate lengths,
count ranges, link support and offset shape before fitting. Treat a Bernoulli observation as a single trial.
Add further links and families only when both the meaning of the fitted mean and the required parameters are documented.

The linear predictor is **η = Xβ + offset**. A supplied offset has a known coefficient of one.
Use `Offset.Fixed(values)` for a numeric span or series. The training call `spec.PredictMean(beta)` uses
the bound offsets. The explicit-row overload requires new offsets whenever the original model used them. For a Poisson
rate, `Offset.LogExposure(time)` validates positive finite exposure and takes its natural logarithm once.
A unit exposure has offset zero. Exposure is neither a free coefficient nor a weight.

```csharp
int[] events = [2, 4, 6, 2, 5, 8, 3, 7, 9];
double[] hours = [1, 2, 3, 1, 2, 3, 1, 2, 3];
var counts = new RegressionSpec(design, Response.Poisson(events), Link.Log,
    offset: Offset.LogExposure(hours));
```

A schema binds a finite `ReadOnlySpan<double>` of exactly `ColumnCount` values to an owned `CoefficientVector`.
`contrast.Evaluate(beta)` returns one `double` per contrast row. For predictions, `spec.LinearPredictor(rows, beta, offset)`
returns one η per row and `spec.PredictMean(rows, beta, offset)` applies the inverse link. Both return arrays even
for a single row. To transform one value, call `spec.InverseLink(eta[i])`. The Bayesian extensions build the
corresponding expressions for symbolic coefficients.

For prediction, supply new offsets or exposures exactly when the original specification used them. Never recycle training
offsets by position. For grouped binomial data, multiply the predicted probability by the new trial count for
the expected number of successes. Simulating a count also needs that trial count. Training responses are
unnecessary for prediction. Never use the number of trials as a general-purpose weight. Frequency weights,
precision weights and posterior draw weights have distinct meanings and should have distinct APIs.

### Missing and invalid input

Follow the [missing-value rules of Statistics](../numerics/src/Axiotypic.Statistics/README.md#mode-and-variance).
A missing observation stays missing. Preserve row positions and record which inputs are affected. Learning a
center or sample scale requires complete input and a finite result. Keep design, response and offset
names distinct. A reduced specification retains the original missing coordinates for comparisons,
even when a dropped predictor contained the missing value. A fit with missing required values reports
`MissingData` and unavailable estimates. The Bayesian adapter reports the affected input before starting
a chain. Never use a missing factor value as a reference level or silently remove a row.

For a complete-case analysis, the caller explicitly selects a common set of rows **before** learning transforms.
Apply that selection to predictors, outcomes, denominators, offsets and any cluster identifiers together.
Record the original indices. A row mismatch, unknown category or impossible count is a construction error.
Include the offending input and row where possible. A rank-deficient design or separated logistic fit is a
statistical issue. Report it separately from malformed data.

## Fitting the same specification

### Regression

`GeneralizedLinearModel.Fit(spec)` returns a `FitResult<RegressionFit>`. It holds the fit, or the reason why the data
gave no estimates.
Use `FitGaussian` for residual variance, nested Gaussian F tests and prediction intervals.
Use `FitBinomial` or `FitPoisson` for iteration controls. The [working examples](../numerics/src/Axiotypic.Statistics.Regression/README.md)
cover all three distributions and the shared prediction and contrast methods.

The fit estimates coefficients and, for Gaussian data, residual variance. It rejects a specification with varying
blocks. Pass that to the [mixed-effects solver](hierarchical-formulas.md#consume-the-same-specification). Expose
the schema, coefficient estimates and covariance, rank, residual degrees of freedom, deviance and log likelihood
where defined. Preserve declared column order even when a factorization pivots. Report aliasing or separation
before supplying tests that rely on finite, identifiable estimates. An aliased design needs an explicit call to
[`FitEstimable`](../numerics/src/Axiotypic.Statistics.Regression/README.md#estimate-contrasts-of-an-aliased-design), which
refuses each contrast that the data cannot estimate.

`spec.Without(term)` creates a reduced specification by projecting the encoded columns. Preserve observations,
their order, offsets, family, link and learned transforms. Keep a map back to the full columns. Check nesting
and the same rows, outcomes and denominators before comparing likelihoods. Use the rank difference for the
degrees of freedom. A coefficient count alone cannot prove nesting. Follow
[R's analysis of deviance](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/anova.glm.html)
for the distinction between known and estimated dispersion. `ScoreTest.Compare(reduced, fullSpec)` tests the additional
columns at the restricted fit. [ParametricBootstrapTest.Compare](../numerics/src/Axiotypic.Statistics.Regression/README.md#bootstrap-a-nested-test)
simulates under that fit and refits both specifications on every replicate.
[RegressionPermutationTest.Compare](../numerics/src/Axiotypic.Statistics.Regression/README.md#permutation-tests-of-nested-models)
tests the same restriction under exchangeability. Permute responses only within blocks with identical
null predictors, offsets and trials. For Gaussian nuisance effects, choose the Freedman–Lane scheme
explicitly. Exhaustive enumeration describes the computation and does not establish exchangeability.

### Bayesian models

`model.Coefficients` returns a `CoefficientExpr` with `Schema` and symbolic `Values`. Its coordinates follow the
columns. A prior can have one mean and scale for all columns or one per column, so the intercept can have its
own. Vector inputs pair by position. Posterior draws retain the
coefficient labels. `model.Observe` builds a differentiable log likelihood on the graph
and checks that the vector and design have the same schema. Use stable logit and log likelihood calculations
at extreme predictor values. For Gaussian observations require an explicit fixed or modeled standard deviation.

```csharp
double[] values = [2.1, 2.8, 3.0, 2.3, 3.1, 3.9, 2.4, 3.6, 4.1];
var gaussian = new RegressionSpec(design, Response.Gaussian(values), Link.Identity);
var normalModel = new Model();
var coefficients = normalModel.Coefficients("beta", schema, prior: new Normal(0, 2));
var sigma = normalModel.Parameter("sigma", new HalfNormal(1));
normalModel.Observe("value", gaussian, coefficients, standardDeviation: sigma);
```

For a [hierarchical model](bayesian-fsharp-api.md#fit-a-hierarchical-model), `Observe` accepts an `additionalPredictor`
with one value per row, as in `model.Observe(name, spec, beta, additionalPredictor: delta)`. It adds the row-wise
expression to the fixed predictor and offset before applying the inverse link. For a formula with varying blocks,
[`GroupEffects`](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models) builds that
expression. The public Bayesian graph owns the group dimension, gather and observation operations so direct C# and F#
consumers can construct the same graph. The [shared scope](bayesian-csharp-api.md#a-shared-scope-for-c-and-f) gives
reusable components a name prefix within that graph. The C# example compares direct methods, delegates and query syntax.

Use the [prediction methods](../bayesian/Predictions.md#predict-means-and-simulate-outcomes)
on the model or compiled graph. `PredictExpectedResponse` returns conditional means of outcomes and named calculations.
`Simulate` generates replicated outcomes at the same chain and draw indices. Declare `Outcome` for new rows without
adding evidence. This makes the distinction between
[predicting and simulating](https://mc-stan.org/docs/stan-users-guide/posterior-prediction.html)
visible. `PredictMean` applies the inverse link. For grouped binomial data `PredictExpectedResponse` multiplies that
probability by trials. An update conditions on new evidence.

To use saved draws with new predictor data, restore the schema and check its compatibility first. Keep raw observations
out of the saved schema. Record the link, family and offset convention in the model description. A saved coefficient
vector alone cannot reconstruct the design.

### Assign a prior to a design column

Suppose weight is measured in kilograms relative to a chosen center. At that center, give mean height in centimeters a
normal prior with mean 155 and standard deviation 10. Give the slope a log-normal prior so that it is positive. The
mean and standard deviation of its logarithm are 0 and 0.5. These choices are illustrative.

```csharp
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("weight", [-2, 0, 1]).Build();
var schema = design.Schema;
var intercept = schema.Columns[0];
var weight = schema.Columns[schema.Term("weight").ColumnIndices.Single()];
var model = new Model();
var beta = model.CoefficientsByColumn("beta", schema,
    [(weight, new LogNormal(0, 0.5)), (intercept, new Normal(155, 10))]);
var spec = new RegressionSpec(design, Response.Gaussian([152, 155, 157]), Link.Identity);
model.Observe("height", spec, beta, standardDeviation: 3);
```

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling

let design = DesignMatrixBuilder().Intercept().Continuous<float>("weight", [| -2.; 0.; 1. |]).Build()
let schema = design.Schema
let spec = RegressionSpec(design, Response.Gaussian([| 152.; 155.; 157. |]), Link.Identity)
let weight = schema.Columns[schema.Term("weight").ColumnIndices[0]]
let priors: (DesignColumn * RealDistribution) array =
    [| weight, LogNormal(0., 0.5); schema.Columns[0], Normal(155., 10.) |]
let model =
    build (
        bayes {
            let! beta = coefficientsByColumn "beta" schema priors None
            do! observeGaussian "height" spec beta (Expr.FromDouble 3.)
        }
    )
```

Give the assignments in any order. Use columns from this exact schema, including for categorical inputs. For example,
with levels A, B, C and reference A, the first column of the group term represents B minus A. A display label cannot
identify a column. If you rebuild the design, look up its columns again. A repeated or foreign column fails before
the graph changes.

Each prior takes scalar inputs and can depend on earlier parameters. Assign every column once or supply
`defaultPrior: new Normal(0, 1)` in C# or `Some (Normal(0., 1.))` in F# for independent draws at the remaining columns.
Use separate `Parameter` declarations when one coefficient needs to depend on another in the same regression.

The sampler coordinates here are the intercept and the **log** slope. The density includes each change of variables.
`model.Compile().Parameters[0].TransformAt(1)` gives `ParameterTransform.Log`. In prior and posterior draws,
`draws["beta"].Draws(1)` gives the positive slope. A saved mixed block keeps the transforms in column order and the
original coordinates. For a `Uniform(2, 5)` slope, `LowerBoundAt(1)` and `UpperBoundAt(1)` give 2 and 5 even when the
intercept has different bounds. After loading, use the schema from `FittedCoefficients("beta")` for new rows.

### Which prediction do you need?

With numeric coefficients, `spec.LinearPredictor(beta)` returns an array of values. With symbolic coefficients it
returns an expression, and `spec.InverseLink(eta)` transforms the entire expression. Use `spec.PredictMean(beta)` to
do both in one call with either kind of coefficient. In a binomial regression, η is the log odds and the inverse
link gives the probability of success per trial.

Suppose the probability of success at zero dose is known to be 0.3. Fix the baseline log odds at log(3/7) and estimate
the change in log odds per unit of dose. The first two rows both have dose zero. They differ in their numbers of trials.

| Quantity | Where to find it | 20 trials | 5 trials |
| --- | --- | ---: | ---: |
| Linear predictor η | `draws["eta"]` | −0.8472978604 | −0.8472978604 |
| Probability per trial p | `draws["p"]` | 0.3 | 0.3 |
| Expected number of successes np | `expected` | 6 | 1.5 |
| Replicated number of successes | `counts` | Integer from 0 to 20 | Integer from 0 to 5 |

```csharp
using System;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

var baseline = Math.Log(3d / 7);
var design = new DesignMatrixBuilder().Continuous<double>("dose", [0, 0, 1]).Build();
var response = Response.Binomial([6, 1, 4], [20, 5, 10]);
var offset = Offset.Fixed([baseline, baseline, baseline]);
var spec = new RegressionSpec(design, response, Link.Logit, offset);
var model = new Model();
var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
var eta = model.Deterministic("eta", spec.LinearPredictor(beta));
var p = model.Deterministic("p", spec.InverseLink(eta));
model.Deterministic("change", Functions.Gather(p, [2]) - Functions.Gather(p, [0]));
model.Observe("y", spec, beta);

var draws = model.SamplePrior(16, 42);
var expected = model.PredictExpectedResponse(draws)["y"];
var counts = model.Simulate(draws, 43)["y"];
```

```fsharp
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling

let baseline = log (3. / 7.)
let design = DesignMatrixBuilder().Continuous<float>("dose", ReadOnlySpan<float>([| 0.; 0.; 1. |])).Build()
let response = Response.Binomial(ReadOnlySpan<int>([| 6; 1; 4 |]), ReadOnlySpan<int>([| 20; 5; 10 |]))
let offset = Offset.Fixed<float>(ReadOnlySpan<float>(Array.create 3 baseline))
let spec = RegressionSpec(design, response, Link.Logit, offset)
let program =
    bayes {
        let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
        let! eta = deterministic "eta" (spec.LinearPredictor(beta))
        let! p = deterministic "p" (spec.InverseLink(eta))
        let at row = Functions.Gather(p, ReadOnlySpan<int>([| row |]))
        let! _ = deterministic "change" (at 2 - at 0)
        do! observe "y" spec beta
    }
let model = build program
let draws = model.SamplePrior(16, 42UL)
let expected = model.PredictExpectedResponse(draws)["y"]
let counts = model.Simulate(draws, 43UL)["y"]
```

Each expected count is conditional on one joint draw. Here `expected.Summary(2).Mean` averages over **prior** draws
at dose one. To average over the **posterior**, fit the model and use
`model.PredictExpectedResponse(fit)["y"].Summary(2).Mean` in C# or
`model.PredictExpectedResponse(fit).["y"].Summary(2).Mean` in F#.
The summary uses the draw weights. Pass the fit to `Simulate` to replicate counts from the posterior predictive
distribution. To compare probabilities, apply the inverse link to each predictor before subtracting, as in `change`.

Use `.Draws(0)` on each result for the first row. Recording η directly preserves finite log odds even when the probability
rounds to zero or one.

`LinearPredictor` and `PredictMean` take the same offsets, group effects and `additionalPredictor`. Each contribution
enters η once. For new rows, supply fresh offsets and map fitted effects with `ForRows`. `InverseLink` only transforms
the supplied expression. For Gaussian data with the identity link, η is the mean. For Poisson data, exp(η) includes
the exposure when the offset is its logarithm. More generally, the distribution determines the response mean.
For `LogNormal(μ, σ)` it is `exp(μ + σ²/2)`.

## Sequential updates

Start a new batch with `posterior.BeginUpdate()`. Use `FittedCoefficients` with the training schema,
retain the variables needed later, and add only the new likelihood. Alternatively, call `Reweight` with a function
of each joint draw or `ReweightLogRatios` with a tensor of log increments in `[chain, draw]` order.
The [update API](../bayesian/Updates.md)
keeps raw log ratios for subsequent updates and normalized weights for summaries and predictions.
New conditional parameters may expand each source draw. Sampler trajectories belong to the original fit.

## Pointwise prediction and model comparison

Select one observed factor by name with `model.LogLikelihood(posterior, "y")`. The same per-row log densities used in
the joint density are evaluated at each retained draw. Use a binomial group as a single count. To hold out all visits
for a participant together, call `ByGroup` before computing `Loo()` or `Waic()`. These operations change the prediction
question, so use identical units for both fits.

Use `ModelComparison.Compare(reference, candidate)` for the paired ELPD difference and its
standard error. Positive values favor the candidate. Inspect the pointwise warnings before
interpreting the comparison. See the [worked example and diagnostics](../bayesian/Model-comparison.md#compare-predictive-accuracy).

## Delivery and checks

The [implementation plan](statistical-modelling-plan.md) covers the remaining
work and the migration of NetMC. Both inference packages are checked on the
[same Gaussian model](statistical-modelling-plan.md#shared-gaussian-acceptance-test). Use the examples below for
generalized models. Splines, sparse matrices and a formula parser need separate designs. The design for
[smoothing splines](smoothing-splines.md) covers one curve on its own, not a curve inside a model.

### Acceptance examples

- The worked design has shape 9 × 6 and rank 6. Removing the interaction leaves rank 4. The joint restriction
  rows select columns 4 and 5. At age 10 the B-minus-A row is `[0, 0, 1, 0, 0, 0]`.
- For `β = [0, 0.25, 1, −0.5, 0.5, −0.25]`, the age-12 linear predictors for A and B are 0.5 and 2.5.
  The log odds ratio is 2, the odds ratio is approximately 7.38906 and the probability difference is
  approximately 0.30168. Test these with fixed coefficients before fitting either model.
- With the same coefficient vector and identity covariance, the variance of the B-minus-A contrast at age 12
  is 5. Test a non-diagonal covariance too, so dropping cross terms fails a test.
- Two groups with 3 and 7 successes in 10 trials each give a score statistic of 3.2 for the group effect.
  Compare with `ChiSquaredTest.Independence(table, continuityCorrection: false)`.
- Rebuild the example from arrays, mutable series and read-only frames. Compare the columns, response and
  predictions. Compare the direct series expression and named formula. Check duplicate names, a numeric
  category with value labels and a case-insensitive category comparer. Mutate the source after building.
  Check a strided destination and its untouched padding.
- Check reordering rows, omitted prediction levels, unknown levels, custom equality, a constant predictor,
  missing inputs, aliased columns, separation, mismatched schemas and save/load round trips. A prediction
  batch containing only age 12 must still use the training center of 10.
