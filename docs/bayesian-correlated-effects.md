# Correlated varying intercepts and slopes

**Available from source.** The [core graph and formula API](../bayesian/src/Axiotypic.Bayesian/README.md#fit-hierarchical-models)
work in C# and F#. The [F# computation expression](bayesian-fsharp-api.md) is available from source.
Draws can be [saved and reloaded](../bayesian/src/Axiotypic.Bayesian/README.md#save-and-reload-draws).

Use the [hierarchical formula](hierarchical-formulas.md#one-line-per-school)
to declare a pair of coefficients that vary together. Give `GaussianGroupPrior.Correlated` two
standard-deviation priors and one prior for their correlation matrix. The formula supplies the
coefficient order and the matrix dimension. Both languages use the same prior objects. The
[multiple-slope extension](multiple-varying-slopes.md) uses the same API and generalizes the
two-coefficient transform to an arbitrary block size.

In the [six-row school example](bayesian-fsharp-api.md#bind-the-school-data), a positive correlation
means schools with higher log odds at age ten tend to have more positive age slopes on the log-odds scale.
The correlation describes variation **across schools**. It can differ from the posterior correlation
between two estimates for a particular school.

## Declare the model

Use the synthetic series `age10`, `school`, `successes` and `trials` from the
[C#](bayesian-csharp-api.md#fit-the-school-model) or [F#](bayesian-fsharp-api.md#bind-the-school-data)
example. Age is measured in years relative to ten. The block has two columns in order, intercept then age.

### C# formula

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var line = Intercept + age10;
var spec = Binomial(successes, trials).On(line + (line | school), Link.Logit);

var prior = GaussianGroupPrior.Correlated(
    scales: [new HalfNormal(1), new HalfNormal(0.5)],
    correlation: CorrelationPrior.Lkj(eta: 2));

var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
var u = model.GroupEffects("school", spec.Varying[0], prior);
model.Observe("successes", spec, beta, varying: [u]);
```

### F# formula

```fsharp
open Axiotypic.Modeling
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open type Axiotypic.Modeling.Formulas.SeriesFormula

let line = Intercept + Effect age10
let spec = Binomial(successes, trials).On(line + Varying(line, school), Link.Logit)

let prior =
    GaussianGroupPrior.Correlated(
        scales = [| HalfNormal(1.); HalfNormal(0.5) |],
        correlation = CorrelationPrior.Lkj(eta = 2.))

let program =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! u = groupEffects "school" spec.Varying[0] prior
        do! observeMixed "successes" spec beta [| u |]
    }

let model = build program
```

The C# bar and F# `Varying` both request `Covariance.Unstructured`. Call `Sample` on the resulting
`Model` in either language. To assume independent Gaussian deviations, change both the formula and
the prior to the [diagonal version](hierarchical-formulas.md#consume-the-same-specification).

## What the priors mean

For observation *i* in school *j*, let *x* be age minus ten. The population coefficients are β₀ and β₁.
Each school gets a pair of deviations `(aⱼ, bⱼ)` from those coefficients.

```text
logit(pᵢ) = (β₀ + aⱼ) + (β₁ + bⱼ) xᵢ
yᵢ ~ Binomial(nᵢ, pᵢ)

(aⱼ, bⱼ)ᵀ ~ MultivariateNormal(0, Σ)      independently across schools given Σ
D = diag(σₐ, σᵦ)                          Ω = [[1, ρ], [ρ, 1]]
Σ = D Ω D                                 Cov(aⱼ, bⱼ) = ρ σₐ σᵦ
```

| Quantity | Illustrative prior | Interpretation |
| --- | --- | --- |
| β₀, β₁ | Independent `Normal(0, 1)` | Population log odds at ten and change per year |
| σₐ | `HalfNormal(1)` | Between-school standard deviation of log odds at ten |
| σᵦ | `HalfNormal(0.5)` | Between-school standard deviation of change in log odds per year |
| Ω | `CorrelationPrior.Lkj(eta: 2)` | One shared correlation matrix for the pair |

The numbers 1 and 0.5 are scales of the half-normal distributions. The model estimates both standard
deviations. Each joint draw contains one pair of scales and one correlation matrix shared across all
schools. Assigning identical priors to the two scales would still declare two unknowns. To share a
single scale, bind one symbolic parameter and use it twice.

Choose the age origin and units before setting priors. If the origin moves forward by *c* years, the new
intercept deviation is `a + c b`, and its covariance with the slope is `Cov(a,b) + c Var(b)`. If the
predictor changes from years to decades, the slope and its scale multiply by ten. Reusing the same
numerical priors after either change generally changes the model.

### Choosing the LKJ shape

The [LKJ distribution](https://doi.org/10.1016/j.jmva.2009.04.008) assigns density proportional to
`det(Ω)^(η − 1)` over positive-definite correlation matrices. Require a finite shape `η > 0`.
For two coefficients, `det(Ω) = 1 − ρ²`. The following probabilities are for this pair only.

| Shape η | Prior standard deviation of ρ | Probability that the magnitude of ρ exceeds 0.8 |
| --- | --- | --- |
| 1 | 0.577 | 20% |
| 2 | 0.447 | 5.6% |
| 4 | 0.333 | 0.546% |

At η = 1 the distribution is uniform over correlation matrices. With more than two coefficients,
individual correlations then have nonuniform marginals. Larger shapes favor matrices closer to the
identity. A shape between zero and one puts more density near the boundary. See the
[Stan correlation distributions](https://mc-stan.org/docs/functions-reference/correlation_matrix_distributions.html).

Keep η explicit. For the example, 2 expresses a preference for modest correlations in either direction
while allowing the data to inform ρ. With only three schools, use the example to check construction.
For an analysis, simulate school trajectories from the priors at plausible ages, inspect the resulting
probabilities and compare posterior conclusions under different plausible scale and correlation priors.

## Build the same pair as a reusable component

Use the [shared scope](bayesian-csharp-api.md#a-shared-scope-for-c-and-f) for a component that controls
how parameters are shared. Let `L` be the lower Cholesky factor of Ω, so `L Lᵀ = Ω`. For a pair,
`L[0,0] = 1`, `L[1,0] = ρ` and `L[1,1] = sqrt(1 − ρ²)`. For each school, multiply two independent
standard normals by `D L`. The order matters because the scales multiply the rows of the factor.

```text
aⱼ = σₐ z₁ⱼ
bⱼ = σᵦ (ρ z₁ⱼ + sqrt(1 − ρ²) z₂ⱼ)
```

The shared `z₁` term creates the correlation. The second term keeps the slope variance equal to σᵦ².
This is a [non-centered multivariate hierarchy](https://mc-stan.org/docs/stan-users-guide/regression.html).
Declare the correlation once outside any per-school computation.

### C# component

```csharp
static Expr SchoolLine(
    ModelScope scope, GroupIndex<string> groups, Expr age, CorrelationPrior prior)
{
    var intercept = scope.Scope("intercept");
    var slope = scope.Scope("slope");
    var sa = intercept.Parameter("scale", new HalfNormal(1));
    var sb = slope.Parameter("scale", new HalfNormal(0.5));
    var omega = scope.CorrelationMatrix("correlation", 2, prior);
    var factor = omega.Cholesky;

    var schools = Dimension.ForGroups(groups);
    var za = intercept.Parameter("z", new Normal(0, 1), schools);
    var zb = slope.Parameter("z", new Normal(0, 1), schools);
    var a = intercept.Deterministic("effect", sa * za);
    var b = slope.Deterministic("effect", sb * (factor[1, 0] * za + factor[1, 1] * zb));

    return Functions.ByRow(groups, a) + age * Functions.ByRow(groups, b);
}

var population = Binomial(successes, trials).On(line, Link.Logit);
var groups = GroupIndex.Create(school);
var age = Functions.DesignColumn(population.Design, population.Design.Schema.Columns[1]);
var direct = new Model();
var fixedEffects = direct.Coefficients("beta", population.Design.Schema, new Normal(0, 1));
var delta = SchoolLine(direct.Scope("school"), groups, age, CorrelationPrior.Lkj(2));
direct.Observe("successes", population, fixedEffects, additionalPredictor: delta);
```

### F# component

```fsharp
let schoolLine groups (age: Expr) prior =
    bayes {
        let! sa = scope "intercept" (parameter "scale" (HalfNormal 1.))
        let! sb = scope "slope" (parameter "scale" (HalfNormal 0.5))
        let! omega = correlationMatrix "correlation" 2 prior
        let factor = omega.Cholesky

        let! za = scope "intercept" (parameterBy "z" groups (Normal(0., 1.)))
        let! zb = scope "slope" (parameterBy "z" groups (Normal(0., 1.)))
        let! a = scope "intercept" (deterministic "effect" (sa * za))
        let! b = scope "slope" (deterministic "effect" (sb * (factor[1, 0] * za + factor[1, 1] * zb)))

        return byRow groups a + age * byRow groups b
    }

let population = Binomial(successes, trials).On(line, Link.Logit)
let groups = GroupIndex.Create(school)
let age = designColumn population.Design population.Design.Schema.Columns[1]

let direct =
    bayes {
        let! beta = coefficients "beta" population.Design.Schema (Normal(0., 1.))
        let! delta = scope "school" (schoolLine groups age (CorrelationPrior.Lkj(2.)))
        do! observeWithEffects "successes" population beta delta
    } |> build
```

These alternatives use the earlier `line` and a population-only specification. The component supplies
the complete school contribution once. In the formula version `GroupEffects` performs this work.
Never use both for the same deviations. In a model with several responses, reuse the returned expression
to share the effects, or reuse only the bound scales and factor to share a population covariance.

## API contracts

- **Modeling.** Keep `VaryingBlock` independent of distribution types. Its encoded local design has
  *q* columns. Read the scale priors in that order. A single term may eventually span several columns.
  In programmatically generated models, derive the array from `block.Design.Schema.Columns`, matching
  column identities. Check coverage before ordering it. An array alone cannot detect swapped valid priors.
- **Bayesian.** `GaussianGroupPrior.Correlated(scales, correlation)` copies the sequence of priors. At binding
  require an unstructured block, at least two columns, exactly *q* positive scalar scale priors and one joint
  correlation prior. A scale prior can be any continuous distribution that gives only positive values, such
  as a half-normal or a log-normal. A `Normal` is refused, because a scale cannot be negative. The prior
  types check their hyperparameters. Binding checks the counts and names before it declares any parameters.
  Reject a missing correlation prior, a diagonal block or a mismatched count. With one column only the scale
  is identifiable. Use the single-scale diagonal form.
- **Correlation prior.** `CorrelationPrior.Lkj(double eta)` is a dimension-independent description.
  `ModelScope.CorrelationMatrix(name, order, prior)` creates a `CorrelationExpr` with a symbolic
  `Cholesky` factor. Explicit graph code supplies the order. `GroupEffects` infers it from the block.
  Validate a supported order before construction. A correlation prior is one joint distribution.
  Independent priors on every pair can produce an invalid matrix when *q* exceeds two.
- **Binding.** `ModelScope.GroupEffects(name, block, prior)` returns a `GroupEffect` with the
  block identity, model ownership and the symbolic row contribution. Require a matching contribution
  for each declared block. Validate this before adding the likelihood.
- **F# companion.** `correlationMatrix name order prior` returns `Step<CorrelationExpr>`.
  `groupEffects` returns a step containing a contribution tied to the model and block. `observeMixed`
  checks coverage and applies the link exactly once. The companion delegates all statistical operations
  to the public Bayesian graph.

### Posterior and prediction

Keep `school.intercept.scale`, `school.slope.scale` and the existing `z` and `effect` names. Expose
the sampled correlations on their natural scale as `school.correlation`. For two coefficients,
`posterior["school.correlation"].Draws(0)` gives the draws of ρ. For larger blocks the graph saves
the strict lower triangle of Ω in row order. Use the local design to identify each pair. Reconstruct the unit
diagonal and upper triangle on demand. The posterior does not store the column identities, so keep
`block.Design.Schema` with it.

For each draw compute `ρ σₐ σᵦ` using all three values from that draw. Preserve weights. For existing
schools use their joint posterior deviations. For a [new school](bayesian-fsharp-api.md#prediction-and-persistence)
transform a fresh standard-normal pair with that draw's scales and factor. Drawing each deviation
independently would lose the fitted correlation.

## Implementation and checks

1. **Two coefficients.** For `Ω` of order two use the exact identity `p = (ρ + 1) / 2 ~ Beta(η, η)`.
   It follows by substituting `1 − ρ² = 4p(1 − p)` into the LKJ density. With `t = logit(p)`,
   `ρ = tanh(t / 2)`. Evaluate the remaining diagonal as
   `2 exp((log(p) + log(1 − p)) / 2)` using stable log-sigmoid functions. Include the transform
   Jacobian exactly once. When using a transformed beta parameter, its transform already accounts for
   the change of variables. The derived school deviations contribute no additional density term.
2. **Scalar reference.** For η = 2 the normalized density of ρ is `3(1 − ρ²) / 4`. The log
   density in *t* is `log(3/8) + 2 log(1 − ρ²)`. Check the derivative `−2ρ` before adding observations.
   Test both signs, zero and extreme finite *t*. At ρ = 0 the conditional predictors match the diagonal
   model. The correlated model still has an extra parameter and its prior.
3. **Six observations.** Use the [known logits](hierarchical-formulas.md#acceptance-checks-and-delivery)
   with ρ = 0.6. In order, take β = `[0.25, 0.5]`, log scales `[log(0.5), log(0.25)]`, `t = log(4)`,
   then `z₁ = [1, −1, 0]` and `z₂ = [−1, 0, 1]`. The covariance is 0.075. The joint log density with
   all constants, binomial coefficients and Jacobians is approximately `−23.741493988`. Its derivative
   with respect to *t* is approximately `−1.186602975`. Compare all eleven derivatives with finite
   differences of a separate scalar calculation. Compare the formula and component in both languages.
4. **Larger blocks.** Validate the full
   [LKJ Cholesky density](https://mc-stan.org/docs/functions-reference/correlation_matrix_distributions.html)
   and the transform from unconstrained coordinates. Include the relevant Jacobians once, even at η = 1.
   Check positive definiteness, unit diagonal, labeled draws, gradients and prior simulations.
   Use the
   [three-column fixture](multiple-varying-slopes.md#known-answers-for-three-coefficients) to distinguish
   partial correlations from the values reported to callers.
