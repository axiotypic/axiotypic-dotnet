# Hierarchical formulas in C# and F#

**Available from source.** See the [working Bayesian example](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models)
and [F# checks](design-graph.fsx). The [F# computation expression](bayesian-fsharp-api.md) uses the same graph.

Use `Varying(terms, group, covariance)` in the [formula API](statistical-modelling.md#composing-a-model-with-operators)
in `Axiotypic.Statistics.Modeling`. Use `terms | group` as optional C# syntax for the default covariance. The formula
describes which coefficients vary together and how observations share them. Priors and fitting methods
belong to the inference packages.

## One line per school

Use the [six school observations](bayesian-fsharp-api.md#bind-the-school-data). The predictor `age10`
is age in years minus ten. Each school has a deviation from the population intercept at ten and a
deviation from the population age slope.

```text
logit(pᵢ) = β₀ + β₁ xᵢ + aⱼ + bⱼ xᵢ        j = school of row i
yᵢ ~ Binomial(nᵢ, pᵢ)
```

The distinction between one and two bars in [`lme4`](https://lme4.github.io/lme4/reference/lmer.html) matters here.
For the numeric age predictor, one bar allows a correlation between the two deviations. Two bars constrain it to
zero. Both choices allow partial pooling. For this grouped binomial example, the corresponding R fits would use
[`glmer`](https://lme4.github.io/lme4/reference/glmer.html).

```r
glmer(cbind(successes, trials - successes) ~ 1 + age10 + (1 + age10 | school),
      data = observations, family = binomial(link = "logit"))
```

### C# with Numerics series

```csharp
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var line = Intercept + age10;
var counts = Binomial(successes, trials);

var correlated = counts.On(line + (line | school), Link.Logit);
var independent = counts.On(line + Varying(line, school, Covariance.Diagonal), Link.Logit);
```

The first formula can also be written out in full.

```csharp
var full = counts.On(Intercept + age10 + (Intercept + age10 | school), Link.Logit);
```

The first `line` in `line + (line | school)` defines two population terms. The second supplies
the two columns multiplied by school deviations. Reusing the same descriptor keeps the transformations
consistent. The diagonal specification reproduces the covariance assumptions in the
[C# graph example](bayesian-csharp-api.md#fit-the-school-model).

### F# with the same series

```fsharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let line = Intercept + Effect age10
let counts = Binomial(successes, trials)
let specFor terms = counts.On(terms, Link.Logit)

let correlated = line + Varying(line, school) |> specFor
let independent = line + Varying(line, school, Covariance.Diagonal) |> specFor
```

The ordinary static function also works in C# as `Varying(line, school)`. Neither language requires a
Bayesian reference to declare the model. A local F# function can adapt argument order for a pipeline.

```fsharp
let forGroup group terms = Varying(terms, group)
let viaPipe = line + (line |> forGroup school) |> specFor
```

## Choose the varying coefficients

Each entry below is a term to **add** to the desired population terms. Let `ageTerm` stand for
`Effect(age10)` in C# or `Effect age10` in F#.

| R group term | C# and F# factory | What varies across schools |
| --- | --- | --- |
| `(1 \| school)` | `Varying(Intercept, school)` | Intercept only |
| `(0 + age10 \| school)` | `Varying(ageTerm, school)` | Slope only |
| `(1 + age10 \| school)` | `Varying(line, school)` | Both, with an estimated correlation |
| `(1 + age10 \|\| school)` | `Varying(line, school, Covariance.Diagonal)` | Both, with zero correlation |

- **Explicit intercepts.** A varying slope alone has no varying intercept. R's `(age10 | school)`
  includes an intercept by default. In Axiotypic include `Intercept` in each part that needs it.
  Varying terms introduce no population terms. `Varying(Intercept, school)` introduces no fixed
  school indicators. Adding `Effect(school)` separately would change the model.
- **Covariance.** Default to `Covariance.Unstructured`. For two coefficients this allows two standard
  deviations and one correlation. `Covariance.Diagonal` keeps both scales. For Gaussian deviations it
  gives conditional independence given those scales. With one coefficient the choices coincide.
  A fitted correlation can be zero even when the formula allows it to vary.
- **Centering.** Independence applies at the declared age origin. [Moving that origin](bayesian-correlated-effects.md#what-the-priors-mean)
  changes the covariance between the two deviations. Recentering and again assuming independence generally
  changes the model.
- **Several factors.** Add `Varying(Intercept, examiner)` alongside the school term when examiners work across schools.
  For nested classes supply a second grouping series with a distinct key for each school and class pair. Separate blocks
  have no cross-block covariance parameters. The row keys define membership, including nesting.
- **Several terms for one factor.** Adding `Varying(Intercept, school)` and `Varying(ageTerm, school)`
  creates two one-column blocks. This gives the diagonal model with the same Gaussian scale assumptions.
  Preserve the separate blocks for naming and prior assignment. Reject overlapping columns in different
  blocks for the same grouping. Never merge two separate declarations into a correlated block.

### Operator rules

Use the existing opt-in [series operator import](statistical-modelling.md#use-series-directly) for
`SeriesTerms | IReadOnlySeries<TKey>`. The left operand must be a term descriptor. Leave `age10 | school`
on two raw series alone. For named formulas define `TermSet | Grouping` on a descriptor type.
Both paths call `Varying`. In [C#](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/)
`+` binds more tightly than `|`, so parenthesize the entire varying term when adding it. Omitting the
parentheses can move population terms inside the block.

Use `Covariance.Diagonal` explicitly. Avoid assigning statistical meaning to conditional OR or inventing
a second punctuation convention. In
[F#](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/symbol-and-operator-reference/),
`|||` is bitwise OR. In a C# 14 and F# 11 prototype it failed for the raw series extension and for the
differently typed named descriptors. The named factory worked for both.

## Bind by name or build at runtime

For a reusable formula, `Formula.Group<TKey>` identifies a grouping column. Binding resolves its
type and category metadata on each training frame. It contributes no contrast columns.

```csharp
var population = Formula.Intercept + Formula.Continuous<double>("age10");
var bySchool = Formula.Group<string>("school");
var formula = Formula.Binomial("successes", "trials")
    .On(population + (population | bySchool), Link.Logit);

var bound = formula.Bind(observations);
```

```fsharp
let population = Formula.Intercept + Formula.Continuous<float>("age10")
let bySchool = Formula.Group<string>("school")
let formula =
    Formula.Binomial("successes", "trials")
        .On(population + Formula.Varying(population, bySchool), Link.Logit)

let bound = formula.Bind(observations)
```

The builder can use the same design twice when all its columns vary. A different subset of columns
can be supplied as a separate local design, using the same rows and fitted transforms.

```csharp
var design = new DesignMatrixBuilder().Intercept().Continuous(age10).Build();
var fromBuilder = new RegressionSpec(design, Response.Binomial(successes, trials), Link.Logit)
    .WithVarying(GroupIndex.Create(school), design, Covariance.Diagonal);
```

```fsharp
let design = DesignMatrixBuilder().Intercept().Continuous(age10).Build()
let fromBuilder =
    RegressionSpec(design, Response.Binomial(successes, trials), Link.Logit)
        .WithVarying(GroupIndex.Create(school), design, Covariance.Diagonal)
```

`WithVarying` returns a new specification. The original remains usable. Formula binding and the builder
share the same validation and representation.

## What the formula binds

`On(terms, link, offset)` takes the terms, and the link and the offset are optional. A term collection requires at least
one population term and can include an ordered list of varying blocks. This preserves existing F# helpers such as
`specFor`. With series, `On` snapshots all inputs at once. With names, `Bind` learns the design on each training frame.
In either case the result is one immutable `RegressionSpec`.

| Property | Six-row example |
| --- | --- |
| `spec.Design` | Population design **X**, shape 6 × 2, with intercept and age |
| `spec.Varying` | Ordered list with one `VaryingBlock`, empty for an ordinary GLM |
| `block.Groups` | [Group index](statistical-modelling.md#group-membership) with A, B, C and codes 1, 0, 2, 1, 2, 0 |
| `block.Design` | Local design **W**, shape 6 × 2, sharing the population columns here |
| `block.Covariance` | Unstructured or diagonal, applying to the two coefficients within each school |
| `spec.Response` | Six counts and their six denominators, one likelihood contribution per row |

`RegressionSpec.Varying` is an `IReadOnlyList<VaryingBlock>`. The block's `Design` is an ordinary
`DesignMatrix`. The read-only `GroupIndex` base exposes the name, sizes and codes across different key types.
Keep the underlying `GroupIndex<TKey>` for typed keys and equality. Group membership uses declared
categories. Require explicit levels for an unclassified series and preserve unused levels.

A block with *q* local columns and *J* groups uses a coefficient array **U** of shape `[J, q]`. For each row add the dot
product of `W[i, :]` and `U[codes[i], :]` to the population predictor. Sum the block contributions and include the fixed
offset once before applying the inverse link. This is equivalent to multiplying by the expanded random-effects design
**Z**. There is no need to allocate a dense six-by-six **Z** here or a large matrix of zeros in a larger study.

- Give each bound block an identity within its specification. Preserve ordered column identities,
  key types, key order and equality. Reuse the same learned transformation wherever a descriptor
  occurs. Never deduplicate a varying column against a population column.
- Apply the existing formula rules for repeated identical declarations within a role. Reject an empty
  block, a varying block inside another, conflicting transforms, row-count mismatches, missing keys
  and ambiguous overlaps. Direct series align by position. Apply the same row selection to every input.
- Support an intercept and continuous slopes first. Define categorical slopes in terms of encoded
  columns and a declared covariance basis before extending support. Reject unsupported terms explicitly.
- Keep `spec.Without(term)` scoped to the population design and preserve the varying blocks. Compare
  models with changed covariance structures only through inference methods that support that comparison.

## Consume the same specification

**Frequentist.** The [mixed-effects solver](../numerics/src/Axiotypic.Statistics.Regression/README.md#fit-a-mixed-effects-model)
in `Axiotypic.Statistics.Regression` estimates population coefficients, covariance parameters and group modes.
Call `GeneralizedLinearMixedModel.Fit(spec)` for Gaussian REML or a Laplace fit to counts. Gaussian ML is
also available. The ordinary
`GeneralizedLinearModel.Fit` rejects any nonempty `Varying` list. A model with one fixed indicator
per school and a model that pools school effects estimate different quantities.

**Bayesian.** The formula leaves prior and parameterization choices to `Axiotypic.Statistics.Bayesian`. For the
diagonal case, the following adapter applies the same priors as the two scoped components
in the [F# example](bayesian-fsharp-api.md#fit-a-hierarchical-model). Supply the scale priors in local
column order, one per coefficient across schools. Import `Axiotypic.Statistics.Bayesian` in both languages and
`Axiotypic.Statistics.Bayesian.FSharp` for the computation expression.

```csharp
var model = new Model();
var beta = model.Coefficients("beta", independent.Design.Schema, new Normal(0, 1));
var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(0.5));
var u = model.GroupEffects("school", independent.Varying[0], prior);
model.Observe("successes", independent, beta, varying: [u]);
```

```fsharp
let prior = GaussianGroupPrior.Diagonal(HalfNormal(1.), HalfNormal(0.5))

let program =
    bayes {
        let! beta = coefficients "beta" independent.Design.Schema (Normal(0., 1.))
        let! u = groupEffects "school" independent.Varying[0] prior
        do! observeMixed "successes" independent beta [| u |]
    }

let model = build program
```

`GroupEffects` constructs the block's contribution in the current graph. The example uses independent
standard normal deviations multiplied by the two unknown scales. The contribution retains the block
identity. Supply exactly one contribution per declared block in order, from the same specification and
model. Check prior count and covariance compatibility before registering parameters. The F# functions
delegate to the same operations on [`ModelScope`](bayesian-csharp-api.md#a-shared-scope-for-c-and-f).

For an unstructured block with two or more columns, use
[`GaussianGroupPrior.Correlated`](bayesian-correlated-effects.md#declare-the-model) with a prior on each scale and
one joint prior on the correlation matrix. The [two-slope example](multiple-varying-slopes.md) shows how to add a
predictor to a correlated block or give it a separate block. A diagonal prior supplied to an unstructured pair is an
error. Reject unsupported covariance structures before fitting. Do not silently substitute independent effects. Keep the
`additionalPredictor` route for hand-built components on a population-only specification. Never consume a formula block
twice or allow a bare extra expression to stand in for a missing block.

**Prediction.** Transform both designs with their training schemas and map new group keys to the fitted axis. Specify
whether to condition on an existing school, set deviations to zero or integrate over the group distribution. Reject a
plain `PredictMean` call on a mixed model until the caller makes this choice explicit. With a logit link, a probability
at zero deviations can differ from the average probability across schools. Reject unknown keys by default. For Bayesian
models use [seeded prediction](../bayesian/Groups.md#predict-for-previously-unseen-groups) to
draw one vector of deviations per new key, block and joint draw.

## Acceptance checks and delivery

1. Bind the series, named-frame and builder forms in both languages. Check both designs, covariance,
   key order, row codes, trial counts and column order. Include a read-only series and a frame with
   reordered levels. Verify an ordinary formula still produces zero varying blocks.
2. Match the [independent graph fixture](bayesian-fsharp-api.md#known-answers). Its two population
   coefficients, two scales and six standardized deviations give ten unconstrained coordinates. Require
   logits `[−0.75, 0.5, 0.25, 0.25, 1, 0.75]` and compare log densities and gradients at fixed positions.
3. For a correlated fixture keep the same scales and standardized vectors. Set `ρ = 0.6` and compute `a = σₐ z₁` and
   `b = σᵦ (0.6 z₁ + 0.8 z₂)`. Require logits `[−0.6, 0.3, 0.25, 0.1, 0.95, 0.75]`. Setting `ρ = 0` must recover the
   diagonal predictors. Check the correlation prior and its transform separately.
4. The frequentist solver has separate [checks](../numerics/test/Axiotypic.Statistics.Regression.Tests/MixedModelTests.cs)
   against reference fits on larger identifiable data. The six rows are a check of model construction and arithmetic.
