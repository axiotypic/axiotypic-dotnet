# Multiple correlated varying slopes

**Available from source.** The [Bayesian graph](../bayesian/src/Axiotypic.Bayesian/Model.CorrelationPrior.cs)
supports multiple slopes, including prior simulation and saved pairwise correlations. Numerics has the
[transform, its inverse, the density and a sampler](../numerics/src/Axiotypic.Numerics/README.md#priors-for-correlation-matrices)
as separate operations. The graph does not call them.

Keep the [correlated pair API](bayesian-correlated-effects.md). A varying block determines its dimension from the number
of encoded local columns. Give it one prior per scale and one LKJ prior for the whole correlation matrix. The same
computation handles an intercept and any number of continuous slopes, or slopes alone.

The [runnable numerical reference](lkj-reference.fsx) uses the current Numerics library. The model declarations below
use the graph and [F# companion](bayesian-fsharp-api.md). The [implementation checks](#run-the-reference) include a
complete binomial example with known logits, density and gradients.

## Add a second slope

Use the same [six observations](bayesian-fsharp-api.md#bind-the-school-data), with `age10` in years
relative to ten. Add `study`, weekly study hours relative to two hours. The varying intercept is the
deviation at age ten and two hours of study. A school can have a different age slope and a
different study slope. Those slopes can vary together even after accounting for the intercept.

### C# formula

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var study = Series.Create([-1d, 1, 1, 1, -1, -1], name: "study");
var terms = Intercept + age10 + study;
var spec = Binomial(successes, trials).On(terms + (terms | school), Link.Logit);

var prior = GaussianGroupPrior.Correlated(
    scales: [new HalfNormal(1), new HalfNormal(0.5), new HalfNormal(0.5)],
    correlation: CorrelationPrior.Lkj(eta: 2));

var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
var u = model.GroupEffects("school", spec.Varying[0], prior);
model.Observe("successes", spec, beta, varying: [u]);
```

### F# formula

```fsharp
open Axiotypic.Numerics
open Axiotypic.Modeling
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open type Axiotypic.Modeling.Formulas.SeriesFormula

let study = Series.Create([| -1.; 1.; 1.; 1.; -1.; -1. |], name = "study")
let terms = Intercept + Effect age10 + Effect study
let spec = Binomial(successes, trials).On(terms + Varying(terms, school), Link.Logit)

let prior =
    GaussianGroupPrior.Correlated(
        scales = [| HalfNormal(1.); HalfNormal(0.5); HalfNormal(0.5) |],
        correlation = CorrelationPrior.Lkj(eta = 2.))

let program =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! u = groupEffects "school" spec.Varying[0] prior
        do! observeMixed "successes" spec beta [| u |]
    }

let model = build program
```

`spec.Varying[0].Design.Schema.Columns` gives the scale order. Here the three half-normal priors describe between-school
variation in log odds, log odds per year and log odds per weekly study hour. The numerical choices are illustrative.
When generating a formula at runtime, first match priors by local column identity, then produce the ordered array.
Reject missing and duplicate assignments. Reuse the training centers and units for prediction.

A single `Varying` term declares a **joint block**. Moving `study` into a separate
`Varying(Effect(study), school)` term leaves the intercept and age slope correlated but removes
the two covariance parameters linking study to that pair. Keep `study` in the population design in both
models. This offers a way to specify a simpler covariance model without a new operator.

| Local columns | Scales | Free correlations | Standard normals per school |
| --- | ---: | ---: | ---: |
| Intercept | 1 | 0 | 1 |
| Intercept, age | 2 | 1 | 2 |
| Intercept, age, study | 3 | 3 | 3 |
| *q* encoded columns | *q* | *q(q − 1)/2* | *q* |

Use the single-scale diagonal prior when *q* is one. Three schools with two observations each
make a small arithmetic fixture. A real analysis needs enough groups and within-group variation to
inform these covariances. Check sensitivity to the scale and correlation priors.

## The joint model

Let **D** contain the group standard deviations on its diagonal. Let **Ω** have unit diagonal and
**L** be its lower Cholesky factor with positive diagonal. Draw one **L** per block and joint draw.
Each group *g* receives an independent standard-normal vector **z** conditional on the shared parameters.

```text
Ω = L Lᵀ                     Σ = D Ω D
u_g = D L z_g               u_g | D, Ω ~ Normal(0, Σ)
logit(p_i) = X[i,:] β + offset_i + W[i,:] u_{group[i]}
```

For *G* groups store **Z** as `[group, local column]`. With group vectors in rows, compute **U = Z (D L)ᵀ**. Scale
the rows of **L** before multiplying. **W** is the local design, and **X** the population design. Both happen to be
identical in the example. Add the contributions of multiple blocks before applying the link once. This extends the
[non-centered multivariate model](https://mc-stan.org/docs/stan-users-guide/regression.html).

A custom component can use `scope.CorrelationMatrix("correlation", q, prior).Cholesky` or the F# `correlationMatrix`
step, allocate one vector of standard normals per local column on the same group dimension, and compute each effect
vector with a triangular sum. For column *i* the sum uses `L[i,j] * z[j]` for `j = 0..i`, multiplied by `scale[i]`. The
formula adapter should compile to these operations. Neither implementation needs an inverse or a dense indicator matrix.

## Implement the LKJ prior

Use the [LKJ distribution](https://doi.org/10.1016/j.jmva.2009.04.008) with fixed, finite **η > 0**.
The density on the free entries of Ω is proportional to `det(Ω)^(η − 1)`. With three or more columns,
independent ordinary correlations can yield an indefinite matrix. Use one unconstrained
coordinate for each **partial** correlation in a triangular construction.

Use zero-based indices `0 ≤ j < i < q` throughout. Pack entries by row at `k = i(i − 1)/2 + j`.
Check sizes in wide integer arithmetic before allocating. Define

```text
α_j = η + (q − 2 − j)/2          use floating-point division
p_ij ~ Beta(α_j, α_j)            independently for each strict lower entry
t_ij = logit(p_ij)
c_ij = 2p_ij − 1 = tanh(t_ij/2)
s_ij = sqrt(1 − c_ij²) = sech(t_ij/2)
```

The shape depends on the **column** of the partial correlation. At `q = 3` and `η = 2`, the packed
shapes are `[2.5, 2.5, 2]`. The last partial correlation relates study and age conditional on the
intercept deviation. Using `Beta(2, 2)` for all three does not give the requested prior.

The first column contains ordinary correlations with the first coefficient. Permutation symmetry of
the LKJ density gives every ordinary off-diagonal entry the same marginal as that first column.
Its variance is `1 / (2η + q − 1)`. With η = 2 the marginal standard deviation changes from 0.447
at *q* = 2 to 0.408 at *q* = 3. Keep η explicit and review the prior when adding slopes.

### Forward and inverse transforms

Follow the [correlation Cholesky transform](https://mc-stan.org/docs/reference-manual/transforms.html)
with `t/2` in place of Stan's unconstrained coordinate. The factor of two keeps the
[existing pair convention](bayesian-correlated-effects.md#the-transform-and-known-answers) intact.

```text
for i = 0 .. q−1
    r = 1
    for j = 0 .. i−1
        L[i,j] = r * c[i,j]
        r = r * s[i,j]
    L[i,i] = r
    set the upper entries of row i to zero
```

Each step divides the remaining squared row length into `r² c²` and `r² s²`. The last positive
remainder makes the row norm one, so **L Lᵀ** is positive definite with unit diagonal in exact arithmetic.
Forming **L** takes O(q²) work. Dense Cholesky factorization of a supplied matrix is a separate operation
for importing or validating a user-supplied Ω. It need not run during each density evaluation.

- Compute `log s = log 2 − |t|/2 − log1p(exp(−|t|))` in the tails. Near zero use
  `−log1p(sinh²(t/2))/2`. Compute `s` from this value even if `tanh` rounds to ±1. Subtracting a
  rounded square from one can turn a valid diagonal into zero.
- For the inverse, validate the shape, finite values, lower triangle, positive diagonal and unit row norms. Walk
  each row right to left starting with `tail = L[i,i]`. Recover `t[i,j] = 2 asinh(L[i,j] / tail)` and update
  `tail = hypot(tail, L[i,j])`. When the ratio is large use the signed difference of logarithms in the reference script.
- If a diagonal underflows, report an unrepresentable factor. A sampler can reject an invalid proposal
  with a diagnostic. Clipping correlations or adding jitter would change the target. Keep unconstrained coordinates
  for exact replay when rounded correlations alone lose information.

### Density and Jacobian

Distinguish three densities by the coordinates they use. Let `B` be the beta function and
`log K = −Σ_{j=0}^{q−2} (q−1−j) log B(1/2, α_j)`. With `r_ij` denoting the remainder **before**
entry `(i,j)`, the normalized densities and change of variables are

```text
log f(Ω) = log K + (η − 1) log det(Ω)
log f(L) = log K + Σ_i (q − 1 − i + 2η − 2) log L[i,i]
log |∂L_strict / ∂t| = Σ_{i>j} (log r_ij + 2 log s_ij − log 2)
```

The [factor density](https://mc-stan.org/docs/functions-reference/correlation_matrix_distributions.html)
uses the strict lower entries as its free coordinates. The diagonal is determined. The map from
each row of *t* to those entries is triangular, with diagonal derivative `r_ij s_ij² / 2`.

For NUTS combine the last two expressions. Equivalently use the independent beta densities and
their logit Jacobians. Evaluate **one** of these equivalent targets.

```text
log f(t) = Σ_{i>j} [2 α_j log s_ij − log 2 − log B(1/2, α_j)]
         = Σ_{i>j} [α_j (log p_ij + log(1 − p_ij)) − log B(α_j, α_j)]
∂ log f(t) / ∂t_ij = −α_j c_ij
```

Precompute the shape terms when binding the prior. At η = 1 the density in Ω is constant, but
the density in *t* still varies. A graph built from transformed beta parameters already includes the
required Jacobians. Adding a second LKJ term would count the prior twice. Positive scales have their
own transforms. The deterministic map from standard normals to group effects adds no density term.

### Reverse pass

For the predictor, accumulate each row's derivative times **W** into the corresponding row of
`dU`. Repeated group codes must add together. With **A = D L** and **U = Z Aᵀ**, the reverse pass is

```text
dZ = dU A
dA = dUᵀ Z
dScale[i] = sum over j ≤ i of dA[i,j] * L[i,j]
dL[i,j] = scale[i] * dA[i,j]      for j ≤ i
```

Here `dL` is the upstream derivative with respect to the whole lower factor, including the diagonal.
Use `dc/dt = s²/2` and `ds/dt = −cs/2` to reverse each row. Save or recompute `after[j] = r_ij s_ij`.
The following version incorporates the prior derivative once.

```text
dr = dL[i,i]
for j = i−1 .. 0
    dt[i,j] += after[j] * (s[i,j] * dL[i,j] − c[i,j] * dr) / 2 − α_j * c[i,j]
    dr = c[i,j] * dL[i,j] + s[i,j] * dr
```

For a graph with a separate log-prior node omit the `−α_j c_ij` term here and let the prior node supply
it. Accumulate consumers of the same factor before its reverse pass. For a general upstream multiplier
on the log prior, multiply its derivative by that multiplier. No dense Jacobian is needed.

## Where the implementation belongs

| Project | Responsibilities |
| --- | --- |
| `Axiotypic.Modeling` | Bind the group index, encoded local design, column order and covariance choice. |
| `Axiotypic.Numerics` | Concrete factor transforms, log-beta calculations, LKJ density and prior sampling. |
| `Axiotypic.Bayesian` | Symbolic factor, reverse pass, group effects, likelihood, diagnostics and saved axes. |
| `Axiotypic.Bayesian.FSharp` | Delegate `correlationMatrix` and `groupEffects` to the same graph. |

Numerics has the following operations. They use `double`, for the first inference path, and follow the existing
[tensor conventions](statistical-modelling.md#numeric-storage-and-tensor-axes).

```text
CorrelationCholesky.Constrain(ReadOnlySpan<double> t, TensorSpan<double> lower)
CorrelationCholesky.Unconstrain(ReadOnlyTensorSpan<double> lower, Span<double> t)

LkjCorrelationDistribution(int order, double eta)
    double LogDensityOfFactor(ReadOnlyTensorSpan<double> lower)
    double LogDensityOfCoordinates(ReadOnlySpan<double> t)
    void SampleFactor(IRandomSource rng, TensorSpan<double> destination)
```

Infer *q* from the square factor for the transform. Require exactly *q(q − 1)/2* coordinates, validate
shapes and unsupported overlap before writing, and respect strides. A factor is `[coefficient, coefficient]`.
Keep the one-dimensional position and gradient interfaces. Use a stable log-beta calculation for the
normalizer. The [incomplete beta helper](../numerics/src/Axiotypic.Numerics/BetaFunction.cs)
computes probabilities and does not directly supply this log normalizer.

`Constrain` and `SampleFactor` throw `ArithmeticException` when a diagonal entry is below the smallest normal
`double`. A smaller entry would have lost digits. `Unconstrain` and `LogDensityOfFactor` accept rows whose length is
within 1e-12 of one, or within *q* × 2⁻⁵¹ if that is larger.

### Delivery sequence

The graph covers the first two steps, and Numerics the third.

1. **Test the mathematics.** Establish independent scalar answers before optimizing graph operations.
   Compare the transformed-beta target with the factor density plus Jacobian, including η below one.
2. **Build the graph from existing operations.** A scalar beta per partial correlation and a vector
   per standard-normal coefficient suffice. Exercise the pair and the three-column fixture in both
   languages. Keep auxiliary partials out of the public correlation draws.
3. **Add numerical kernels.** Implement the forward transform, inverse, normalized densities and `IRandomSource`
   sampler. Draw independent symmetric beta values by column shape using the assigned simulation stream. For independent
   gamma draws with shape α and equal rate, their log difference gives the logit directly. Keep the draws in log space
   to avoid rounding to a beta endpoint. Verify the prior moments and permutation symmetry of Ω.
4. **Measure before fusing.** Benchmark time, allocations and gradient accuracy against the graph of
   scalar operations. A specialized factor node can reuse per-evaluator work buffers. Target
   O(q² + Gq² + Nq) work per block for *N* observations, excluding posterior export. Avoid building
   Ω during density evaluation unless another graph operation needs it. Test padded and transposed
   destinations, extreme inputs, malformed factors and independent parallel evaluations.

### Posterior and prediction

Save the actual correlations `Ω[i,j] = Σ_{k≤j} L[i,k] L[j,k]` for `i > j`. Use row order and preserve both column
identities per pair. In this example the elements of `school.correlation` correspond to age with intercept, study with
intercept, then study with age. Attach group and local column identities to effects and scale draws. Treat a change in
column order as a schema change. Keep the coordinate convention and packing version with saved states used for updates.

Follow the [prediction rules for a pair](bayesian-correlated-effects.md#posterior-and-prediction). For a
new school apply that draw's **D L** to one *q*-vector of fresh standard normals. Multiplying separate
posterior means would lose dependence.

## Run the reference

From the repository root with the pinned SDK, build the Numerics filter and run [lkj-reference.fsx](lkj-reference.fsx).

```powershell
dotnet build numerics/numerics.slnf -c Release
dotnet fsi --warnaserror+ --exec docs/lkj-reference.fsx
```

The script uses the current [Student's t distribution](../numerics/src/Axiotypic.Numerics/Distributions/StudentTDistribution.cs)
as a reference. For `ν = 2α`, `sqrt(ν) f_T(0) = 1/B(1/2, α)`. Drawing `x` from that t distribution and
setting `t = 2 asinh(x/√ν)` gives the required logit because `x / sqrt(ν + x²)` has the partial
correlation density. This reference inherits the current distribution's degrees-of-freedom limits.
The general LKJ implementation should use its own positive-shape validation.

### Known answers for three coefficients

Use η = 2 and packed logits `[log 4, −log 9, log 4]`. The partials are `[0.6, −0.8, 0.6]`.

```text
L = [  1    0     0    ]          Ω = [  1     0.6   −0.8   ]
    [  0.6  0.8   0    ]              [  0.6   1     −0.192 ]
    [ −0.8  0.36  0.48 ]              [ −0.8  −0.192  1     ]
```

The correlation between the two slopes is `0.6 × (−0.8) + 0.8 × 0.36 = −0.192`. Reporting the partial `+0.6` would
reverse its sign. Require `det(Ω) = 0.147456` and log density in *t* of approximately `−7.257344960465`.

Use population coefficients `[0.25, 0.5, −0.25]`, scales `[0.5, 0.25, 0.4]` and the following rows.

| School | Standard normals, intercept then slopes | Deviations in the same order |
| --- | --- | --- |
| A | `[1, −1, 0.5]` | `[0.5, −0.05, −0.368]` |
| B | `[−1, 0, −1]` | `[−0.5, −0.15, 0.128]` |
| C | `[0, 1, 1]` | `[0, 0.2, 0.336]` |

Pack the population coefficients, log scales, partial logits and standard normals in that order. For the standard
normals vary school fastest within each local column. Require six logits `[−0.478, −0.318, 0.336, −0.022, 0.864, 1.368]`
and joint log density `−36.065291882163` including all constants, binomial coefficients and transforms. The script
checks all 18 derivatives at three positions, tests orders 2, 3, 4 and 8, and checks all three pairwise correlations
from 10,000 seeded [Philox](../numerics/src/Axiotypic.Numerics/RandomNumbers/Philox.cs) draws. For order three and η = 2,
each marginal has mean zero, second moment 1/6 and fourth moment 1/16. Check the sample mean and second moment separately
for each pair, allowing four standard errors around each target. The second-moment standard error is √((1/16 − 1/36) /
10000). This checks both the column-dependent beta shapes and the permutation symmetry of the resulting correlations.
