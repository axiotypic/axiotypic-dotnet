# Gaussian processes

[Plan and workstreams](machine-learning-plan.md) · [API](machine-learning-api.md) · [Execution](machine-learning-execution.md)

`Axiotypic.MachineLearning.GaussianProcesses` fits one real response exactly, with known Gaussian observation noise and
fixed parameters, in double precision. On request it [estimates one length scale](#one-length-scale). That fit is the
reference for every later approximation. To compare it with [scikit-learn's GP
regressor](https://scikit-learn.org/stable/modules/gaussian_process.html), turn off hyperparameter optimization and
target normalization, match the kernel and set its training diagonal adjustment to the observation variance. Compare
latent variances before adding query noise.

The [Bayesian implementation](../bayesian/Curves.md#fit-exact-gaussian-processes)
supports exact one-dimensional conditioning, differentiable marginal likelihoods, latent
curves and predictions over posterior draws. Its squared exponential, exponential and Matérn kernels live in
[Statistics.GaussianProcesses](../numerics/src/Axiotypic.Statistics.GaussianProcesses/StationaryCovariance.cs). The MachineLearning
and Bayesian projects share this assembly. MachineLearning uses the composable `Kernel` API for feature matrices. Bayesian
models use `StationaryCovariance` for one-dimensional inputs and derivatives with respect to kernel parameters.

## Name the variance and length scale

The four distance kernels in `Kernels` take the variance first. `StationaryCovariance` takes the length scale first and
defaults to the squared exponential kernel. Both arguments are doubles, so either order compiles. Before adding names to
a positional call, check which value you intended as the variance. It is the covariance of a point with itself.

These calls use variance 2 and length scale 3. Each row has one feature, so the two rows represent the points 0 and 3.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

var smooth = Kernels.SquaredExponential(variance: 2, lengthScale: 3);
var stationary = new StationaryCovariance(lengthScale: 3, variance: 2);

var rows = new ReadOnlyTensorSpan<double>([0, 3], [2, 1]);
var matrix = new double[4];
smooth.Symmetric(rows, matrix);
var same = stationary.Evaluate(0, 0);  // matrix[0] = 2
var apart = stationary.Evaluate(0, 3); // matrix[1] ≈ 1.21306
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.GaussianProcesses

let smooth = Kernels.SquaredExponential(variance = 2., lengthScale = 3.)
let stationary = StationaryCovariance(lengthScale = 3., variance = 2.)

let matrix =
    let rows = ReadOnlyTensorSpan<float>([| 0.; 3. |], ReadOnlySpan [| 2n; 1n |])
    let result = Array.zeroCreate<float> 4
    smooth.Symmetric(&rows, result)
    result

let same = stationary.Evaluate(0., 0.)  // matrix[0] = 2
let apart = stationary.Evaluate(0., 3.) // matrix[1] ≈ 1.21306
```

At one length scale apart, both kernels give 2 × exp(−½). With zero variance, the methods of `Kernels` give zero for
every pair. `StationaryCovariance` requires a strictly positive variance.

### The exponential kernel

`Kernels.Exponential` and `GaussianProcessKernel.Exponential` give variance × exp(−d/ℓ) for Euclidean distance d. This is
the Matérn kernel with smoothness 1/2. Three properties matter when you use it:

* **A cusp.** For positive variance the covariance falls by about variance × d/ℓ over a small distance d. It has no
  derivative with respect to an input where two inputs coincide. A sample curve almost surely has no slope anywhere.
  The derivatives with respect to variance and length scale exist at every distance.
* **An autoregression in time.** At times Δ apart the deviations from the mean follow `x[t] = α x[t−1] + e[t]`, with
  `α = exp(−Δ/ℓ)` and innovation variance `variance × (1 − α²)`. Given the value at one time, earlier and later values
  are independent. With one feature and no noise, two queries on opposite sides of a training point therefore have
  zero posterior covariance. A joint prediction may need higher precision to recover that zero.
* **Two nearby rows.** For d much smaller than ℓ, the correlation is about 1 − d/ℓ. A squared exponential gives about
  1 − ½(d/ℓ)². For two distinct points this makes the exponential covariance matrix less sensitive to rounding.

### The Matérn 3/2 and 5/2 kernels

`Kernels.Matern32` and `Kernels.Matern52` lie between the exponential and the squared exponential kernel in smoothness.
The [package guide](../numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md#choose-how-smooth-the-curves-are)
says when to choose each, with examples. For Euclidean distance d they give

```text
Matérn 3/2:  variance × (1 + t) exp(−t),          t = √3 d/ℓ
Matérn 5/2:  variance × (1 + t + t²/3) exp(−t),   t = √5 d/ℓ
```

* **Derivatives.** A sample curve of Matérn 3/2 almost surely has a continuous first derivative and no second one. A
  sample curve of Matérn 5/2 also has a continuous second derivative, and no third one.
* **Two nearby rows.** For d much smaller than ℓ, the correlation is about 1 − (3/2)(d/ℓ)² for Matérn 3/2 and
  1 − (5/6)(d/ℓ)² for Matérn 5/2. So for two close rows, the covariance matrix is about as sensitive to rounding as one
  from a squared exponential kernel. With many close rows it is less sensitive, because the later terms of these series
  include odd powers of d.
* **Precision.** An ordinary evaluation rounds t, the polynomial and the exponential. The higher precision of a [refined
  fit](#exact-conditioning) keeps t² as an exact ratio and takes its root to the digits that the fit needs, so √3 and √5
  add no rounding error of their own.
* **No autoregression on one value.** Given the value at one time, earlier and later values are still dependent,
  because the slope carries information across it.

## One model, several questions

Reference the
[Axiotypic.MachineLearning.GaussianProcesses](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md)
package. The [kernel package](../numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md) comes with it. It
provides the constant, linear, squared exponential, Matérn and exponential kernels that this estimator accepts, and their
sums and [products](#a-product-over-chosen-columns). The estimator uses fixed parameters and no jitter. [Another
estimator](#an-unknown-variance-and-a-list-of-ranges) averages over an unknown overall variance and a list of kernels.
The prior mean is zero, or a line with [uncertain coefficients](#an-uncertain-trend). A third estimator [chooses one
length scale](#one-length-scale) from the data. More kernels, fitting other parameters and approximations remain
proposals. The example reproduces the [executable reference](machine-learning-reference.fsx) using the same `x`, `y` and
`query` as the [ridge example](machine-learning-api.md#the-same-fit-in-both-languages).

```csharp
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;

var kernel = Kernels.Constant(variance: 1.0) + Kernels.Linear(variance: 1.0);
var gp = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1.0);
var fit = gp.Fit(x, y);

double[] mean = fit.Predict(query);
var latent = fit.PredictLatent(query);
var observed = fit.PredictObservations(query);
var joint = fit.PredictJointLatent(query);
```

```fsharp
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let kernel = Kernels.Sum(Kernels.Constant(variance = 1.0), Kernels.Linear(variance = 1.0))
let gp = GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.0)
let fit = gp.Fit(x, y)

let latent = fit.PredictLatent(query)
let observed = fit.PredictObservations(query)
```

The zero mean and uncentered linear term give `k(a,b) = 1 + ab`. Both marginal means equal `4.25`. `latent.Variance[0]`
is `19/12`. `observed.Variance[0]` is `31/12`. Return `[q]` means and variances for `q` queries. A joint request
returns a `[q,q]` covariance. Expose draws in `[draw,query]` order with an explicit random source. A sampled
curve must preserve correlation across query points. Independent marginal draws would give the wrong uncertainty
for a difference or integral.

### An uncertain trend

[`LinearTrend`](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md#add-an-uncertain-trend) gives the
intercept and the slopes a normal prior with mean `β₀` and covariance matrix `S`. For a feature row `x`, write `φ(x)` for
the row with a 1 in front. The value of the curve is `φ(x)ᵀβ + g(x)`, where `g` has mean zero and covariance `k`. The
coefficients are then integrated out:

```text
prior mean at x              φ(x)ᵀ β₀
prior covariance of x and z  φ(x)ᵀ S φ(z) + k(x, z)
```

The second line applies to every block: training rows with each other, queries with training rows, and queries with each
other. Leaving it out of one block gives a wrong variance, and can give a negative one. The noise is not part of it.

* **The solver does not change.** The fit subtracts `φ(x)ᵀβ₀` from each response with one rounding, solves with the
  covariance above and adds the prior mean at each query. Rank checks, refinement and repeated queries work as before.
  Products of coefficients and features are accumulated with their rounding errors, or exactly where they cancel.
* **Equal, independent slopes** give the same covariance as a constant plus a linear kernel, and the same bits.
* **A large `S` costs digits.** With variances of 10,000 and features near 10, the prior variance can be more than 10⁶
  times the posterior variance, and subtracting loses those digits. The model repeats the subtraction at higher precision
  where it would lose too many.
* **The checks.** The tests compare predictions with a dense solution of the same equations. They also compare with a
  general Gaussian calculation in which the coefficients and `g` are separate unknowns.

### A product over chosen columns

`Kernel.OnColumns` reads some of the columns, and `*` multiplies covariances. For space `s` and time `t` this gives the
separable covariance `k((s, t), (s′, t′)) = kₛ(s, s′) kₜ(t, t′)`. The [kernel
package](../numerics/src/Axiotypic.Statistics.GaussianProcesses/README.md#give-each-feature-its-own-kernel) has examples.

* **A complete grid.** With all sites together at each time, the latent covariance matrix is the Kronecker product
  `Kₜ ⊗ Kₛ`. Grouping times by site gives `Kₛ ⊗ Kₜ`. The fit uses the same solver with or without missing measurements.
  It takes O(n³) time for n measurements.
* **Range.** A small factor and a large one can give a product that fits in a double even when neither factor does.
  If a factor or partial product leaves the normal range, the kernel tracks the power of two separately. Each
  multiplication can still round. The higher precision calculation allows for how much the other factors can enlarge
  each rounding error.
* **Large expressions.** Replacing `k` with `k * k` doubles the number of factors. After 40 steps a list of the
  factors would need more than a trillion entries. An evaluation plan stores each squaring once. It tracks lower
  and upper bounds and repeats the calculation with more bits if the bounds round differently. This keeps the
  low bits of a shared factor that a later multiplication or subtraction may need. For example, for 65,536 copies
  of the same scalar kernel `exp(−t)`, the plan can bound `exp(−65536 t)` directly when it can compute `t` exactly.
* **Signs.** A linear factor can make a product negative. Two negative factors give a positive product. A sum checks
  for cancellation when terms have opposite signs.
* **An exponential in time is a filter.** With `kₜ = exp(−|t − t′| / ℓ)` and `φ = exp(−Δ / ℓ)` for a step `Δ`, the
  deviations from the mean at all sites follow `f(t + Δ) = φ f(t) + e`, where `e` has covariance `(1 − φ²) Kₛ`.
  The initial covariance is `Kₛ`. A Kalman filter gives the same means, variances and log density one step at a time.
* **The checks.** The tests multiply out a small Kronecker product and solve it. They also run a filter written for the
  test, on complete and on irregular measurements, and compare after every step. Both agree to 10⁻¹².

### An unknown variance and a list of ranges

[`GaussianProcessRegressors.UnknownScale`](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md#average-over-an-unknown-variance-and-length-scale)
integrates over one variance `v` that several terms share, and averages over a list of kernels `k₁, …, k_m`. Kernels with
different length scales, or ranges in spatial statistics, are the usual list. For kernel `j`:

```text
latent curve      f ~ normal with mean φ(x)ᵀβ₀ and covariance v (φ(x)ᵀ S φ(z) + kⱼ(x, z))
measurements      y = f(x) + noise of variance v τ
prior for v       ν₀ s₀² / v ~ chi-squared with ν₀ degrees of freedom
prior for j       mass pⱼ > 0
```

So `v` multiplies the kernel, the covariance `S` of the trend and the relative noise `τ` together. It does not multiply
the prior mean `β₀`. Write `Aⱼ` for the training covariance at `v = 1`, `r` for the responses less their prior mean and
`Qⱼ = rᵀ Aⱼ⁻¹ r`. The integral over `v` then has a closed form:

```text
degrees of freedom  ν = ν₀ + n
scale               sⱼ² = (ν₀ s₀² + Qⱼ) / ν
log density of y    log Γ(ν/2) − log Γ(ν₀/2) − n/2 log(π ν₀ s₀²) − ½ log|Aⱼ| − ν/2 log(1 + Qⱼ / (ν₀ s₀²))
prediction          Student t with ν degrees of freedom, the mean mⱼ of the exact fit, and scale matrix sⱼ² Cⱼ
weight of kernel j  wⱼ in proportion to pⱼ × the density of y
```

`Cⱼ` is the covariance of the exact fit at `v = 1`, with `τ` on the diagonal for new measurements. The prediction is the
mixture of the `m` Student t distributions with weights `wⱼ`. For `ν > 2` its covariance is
`Σ wⱼ (ν/(ν−2) sⱼ² Cⱼ + (mⱼ − m̄)(mⱼ − m̄)ᵀ)`, where `m̄ = Σ wⱼ mⱼ`. The second term is the disagreement between kernels.

* **Whole draws.** A joint draw picks one kernel, then one `v`, then one curve. Every query in the draw shares them. If
  each query picked its own kernel or variance, each marginal distribution would stay right and every difference or
  average over queries would be wrong.
* **A grid is a prior.** Two equal kernels with half the mass each act as one. The results do not depend on the order,
  because the weights and the means are summed exactly and rounded once. A finer grid in one region does not add weight
  there unless you give it more mass.
* **Large and small likelihoods.** The weights are divided by the largest before they are added, so they do not
  underflow together. A weight that underflows alone becomes zero. For a large `ν₀` the terms of the log density are
  arranged to approach the density for a known variance `s₀²` without large terms that cancel.
* **Proper priors only.** `ν₀` is at least 0.01 and `s₀²` is positive. With an improper prior the density of `y` has an
  arbitrary constant. That constant cancels between kernels, but not between two models with different priors.
* **The checks.** The tests compare the log density, the weights, the means, the covariances and the probabilities far
  into both tails with numerical integration over `log v`. One kernel recovers the exact fit, and so does a large `ν₀`.

**Where it belongs.** Everything here has a closed form given the list, so it needs no sampler and lives beside the exact
fit in MachineLearning. The library does not refer to the Bayesian packages. For a continuous prior on a length scale,
separate priors for the noise and the kernel, or a response that is not normal, use the [integrated curve in
Bayesian](../bayesian/Curves.md#integrate-out-a-gaussian-curve).

### Components

Borrow the separation between [PTGP kernels](https://github.com/pymc-devs/ptgp/blob/main/ptgp/kernels/base.py),
[likelihoods](https://github.com/pymc-devs/ptgp/blob/main/ptgp/likelihoods/base.py),
[objectives](https://github.com/pymc-devs/ptgp/blob/main/ptgp/objectives.py) and
[prediction specifications](https://github.com/pymc-devs/ptgp/blob/main/ptgp/gp/base.py).
Validate combinations at construction. Use a trained predictor to own reusable state.
[One model, several questions](#one-model-several-questions) says which parts of the first target exist.

| Component | Available for an exact fit in MachineLearning | Possible extensions |
| --- | --- | --- |
| Mean | Zero, a known linear trend or a normal prior on its coefficients | Regression design, learned coefficients, offsets, other Bayesian mean functions |
| Covariance | Constant, linear, squared exponential, Matérn 5/2, Matérn 3/2 and exponential (Matérn 1/2) | Periodic, rational quadratic, categorical, random walk, input warping and nonstationary length scales |
| Composition | `Sum` or `+`, `Product` or `*`, `OnColumns` by name or position, one length scale per distance kernel | Parameter sharing, additive component predictions |
| Likelihood | Gaussian with scalar noise variance | Known per-row variances with explicit query noise variance, then Bernoulli, Poisson, negative binomial and Student t with suitable inference |
| Inference | Exact conditioning, log marginal likelihood and one estimated length scale | Optimization of other parameters, posterior sampling, finite basis and inducing-variable approximations |

Kernels need three operations that write into destinations. Fill a symmetric training matrix, a rectangular
cross-covariance and a diagonal without materializing a square matrix. Use `Distances.Cross` on scaled inputs where
appropriate, or fill tiles directly. For the squared exponential use `variance × exp(−½ Σ ((xⱼ − x′ⱼ)/ℓⱼ)²)`. Validate
finite parameters, positive length scales and distinct in-range active columns. A categorical equality kernel operates
on keys. Integer positions alone do not define distances between unordered categories.

Use variance units for kernel magnitude, observation noise and jitter throughout the GP API.
Pass `noiseVariance: 0.5` for the two-point example below. NetMC's amplitude is a standard
deviation, so square it once when translating. Observation noise is independent between
observations, even at identical inputs. Keep it separate from a latent kernel and numerical jitter.

## Exact conditioning

Follow [Rasmussen and Williams, chapter 2](https://gaussianprocess.org/gpml/chapters/RW2.pdf).
For training rows `X`, query rows `U`, mean function `m` and residual `r = y − m(X)` compute

```text
A = K(X,X) + diag(noise variance) + jitter I
L Lᵀ = A
α = solve(A, r)
log p(y) = −½ rᵀα − Σ log Lᵢᵢ − n/2 log(2π)

B = K(X,U)
V = solve(L, B)
mean = m(U) + Bᵀα
latent covariance = K(U,U) − VᵀV
latent diagonal = diag K(U,U) − column sums of V²
```

Add query noise variance only to the diagonal for observations. Report any jitter used in the
training objective. Cache training features, responses, fitted parameters, `L` and `α`. Do not form
the inverse. A mean-only request normally skips `V`. A marginal request uses query blocks and the diagonal
kernel operation. Compute the full covariance only on explicit request.

* **Rank.** The fit orders the rows by [scaled diagonal pivoting](../numerics/Linear-algebra.md) and rejects
  a covariance that is singular to working precision, such as one with duplicate noiseless rows. The
  smallest eigenvalue of the training correlation matrix must exceed the same tolerance, 32 × n × 2⁻⁵²,
  because pivots alone can miss a dependency among many rows. The fit adds no jitter. A future opt-in
  jitter policy should cap the adjustment relative to the covariance scale and report each retry.
* **Noise.** Positive noise must account for more than 32 × n × 2⁻⁵² of each training diagonal, or `Fit`
  throws `InvalidOperationException` and names the row. For example, 2⁵² + 1 is exact but its square root
  rounds to 2²⁶, so the fit would treat a noisy observation as noiseless and understate uncertainty.
  Zero noise requests interpolation. Both tolerances grow for subnormal variances.
* **Refinement.** When terms nearly cancel, the covariance is close to singular or a value is near the limits of the
  double range, the likelihood, means and covariances are recomputed from the original kernel terms at higher precision.
  This can add O(n³) work. A smooth kernel with little noise gives a covariance close to singular. Every variance near
  the training rows needs higher precision if the noise is less than n × 2⁻²⁶ of the largest training variance, which is
  about 1.5 × 10⁻⁶ at 100 rows. With more noise, the noise itself limits the effect of rounding errors on a variance.
  Every mean needs higher precision if the noise is less than about 1.5 × 10⁻⁸ of that variance. Evaluating the training
  covariances takes most of the time. The fitted model keeps up to 64 MiB of them for later predictions, which covers
  every pair of about 750 rows for one squared exponential. Distant queries are almost independent, so a joint
  prediction refines most of its pairs. It then refines the variances too, because a correlation could otherwise be
  above 1. Each pair adds O(n) products at high precision. See the
  [timings](../learning/benchmarks/Learning-performance.md#little-noise). With a squared exponential alone and values
  near one, the covariances of a query more than about 24 length scales from every training row can lose digits or round
  to zero. Its mean then comes from covariances scaled by 2⁵¹², and rounds to zero from about 39 length scales. A
  variance equals the prior variance once a bound proves that the training data change it by less than rounding does,
  which holds beyond about 9 length scales. So the variance of a distant query needs no higher precision, and its mean
  needs it only where nearby means would: when the terms nearly cancel or there is too little noise. The mean can also
  need it when the responses and the prior variance differ by more than about 120 orders of magnitude. The covariance
  between a distant query and another query can need it up to about 67 length scales, where the training covariances are
  treated as zero. In a sum with a linear kernel, a mean also needs it where the terms of a covariance nearly cancel,
  and a distant variance wherever the covariances lose digits. A sum of other kernels can need it for the variance from
  about 47 to 67 length scales, if the exact prior variance lies halfway between two doubles. A noiseless observation
  has zero posterior variance at its input. The comments in
  [GaussianProcessRegressors](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/GaussianProcessRegressors.cs),
  [GaussianProcessCondition](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/GaussianProcessCondition.cs),
  [ExactGaussianProcessModel](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/ExactGaussianProcessModel.cs),
  [TrainingSystem](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/TrainingSystem.cs),
  [QueryProjection](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/QueryProjection.cs) and the [kernel
  project](../numerics/src/Axiotypic.Statistics.GaussianProcesses) give the tests and error bounds.
* **Failures.** A result outside the double range throws `OverflowException`. A result within rounding error
  of the largest double can be returned or can throw. Refinement that does not converge in 256 steps throws
  `InvalidOperationException`.
* **Variances.** `ClampedVarianceCount` counts negative variances of round-off size that were set to zero. A materially
  negative variance throws `InvalidOperationException`. Joint prediction clears a row and column whose variance is zero.
* **Cost.** Exact factorization takes O(n³) time and O(n²) storage. At 10,000 rows one full double matrix
  occupies about 763 MiB, and a fit needs the covariance and the factor.
  `GaussianProcessRegressors.EstimateExactFitBytes(observationCount, featureCount)` estimates the array storage,
  excluding caller inputs, object headers, temporary arithmetic allocations and the covariances kept after a
  refined prediction.
* Test noiseless interpolation on distinct points with a strictly positive definite kernel,
  repeated queries, padded inputs, tiny and large scales, joint symmetry and marginal equality.
  For repeated queries a joint latent covariance may be singular. Reuse one latent draw per
  distinct query or factor the semidefinite covariance with an explicit rank policy.

### A two-point check

Take `X = [0,1]`, `y = [1,−1]`, zero mean, squared exponential variance 1, length scale `1/√(2 log 2)` and noise
**variance** 1/2. With no jitter the off-diagonal is 1/2 and the training diagonal including noise is 3/2. The
determinant is 2 and `α = [1,−1]`. At the training points the posterior means are `[1/2,−1/2]`, latent variances
`5/16`, latent cross-covariance `1/16` and new observation variances `13/16`. The log marginal likelihood is
`−1 − (log 2)/2 − log(2π)`. The [reference script](machine-learning-reference.fsx) checks the off-diagonal entry and
detects confusion between noise standard deviation and variance.

## Learning parameters

### One length scale

`GaussianProcessRegressors.EstimatedLengthScale` maximizes the log marginal likelihood over the length scale ℓ of one
squared exponential, Matérn or exponential kernel. The kernel variance, the noise variance and the trend stay fixed. The
[package guide](../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md#estimate-the-length-scale) shows how
to call it and what its report means. These choices shape the calculation:

* **Coordinate.** The search variable is `u = log(ℓ/ℓ₀)` for a start at ℓ₀. The first step of
  [L-BFGS](../numerics/Optimization.md#l-bfgs) depends on the size of the starting point, so a search over `log ℓ` would
  depend on the units of the features.
* **Derivative.** With `r = d/ℓ` for two rows a distance d apart, the derivative of their covariance k in u is `r² k`
  for the squared exponential kernel and `r k` for the exponential one. For Matérn 3/2 it is `variance × t² exp(−t)`
  with `t = √3 r`, and for Matérn 5/2 it is `variance × t² (1 + t) exp(−t) / 3` with `t = √5 r`. All are zero on the
  diagonal. For `A′` with these entries, the derivative of the log marginal likelihood is `½(αᵀ A′ α − tr(A⁻¹ A′))`. The
  noise and the trend do not depend on ℓ.
* **One covariance matrix per trial.** Each trial is an ordinary fixed fit, so the result has the same bits as `Exact`
  at that length scale. The inverse in the trace comes from the Cholesky factor of the fit. `Factorizations` counts
  these matrices.
* **Refinement.** If the covariance is close to singular, a fit factors the same matrix a second time at [higher
  precision](#exact-conditioning) to get the likelihood. The count does not include the second factorization. The two
  halves of the derivative can cancel in such a fit, so they come from the second factor too. A slope from the rounded
  factor could be close to zero at a point that is not a peak. The same method replaces a derivative with terms outside
  the range of a double. In fits of 150 and 300 rows with slightly more noise than calls for refinement, the ordinary
  derivative was within 5 × 10⁻⁷ of the refined one.
* **No jitter.** A trial whose matrix is singular to working precision counts as a value that is not a number, and L-BFGS
  shortens the step. At the start, the exception reaches the caller.
* **Flat stretches.** The likelihood levels off at length scales far from every distance, and L-BFGS accepts any point
  with a small slope. A long step can pass a peak and land there. The search therefore rejects a trial whose slope is
  within the tolerance, unless an earlier trial was within 0.1 in u. The steps just before a peak are shorter than that.

This test of the slope does not find the highest of several peaks, and it cannot tell a flat start from a peak.

### Further parameters

Add an explicit optimization request after fixed conditioning. Report parameter names, units, initial and final values,
bounds, objective components, gradient norm, convergence, number of factorizations and jitter. Keep the default `Fit`
reproducible with supplied parameters. Separate maximum marginal likelihood, maximum a posteriori (MAP) estimates and
integration over hyperparameter draws. Plug-in predictions condition on a single parameter vector.

1. Differentiate the [log marginal likelihood](https://gaussianprocess.org/gpml/chapters/RW5.pdf).
   For a parameter θ, use `½(αᵀ A′ α − tr(solve(A,A′))) + m′ᵀα`. Reuse factors, solve in blocks,
   and benchmark the cost per parameter. Hold jitter fixed during a derivative check. Compare
   each derivative to central differences on the two-point and multi-feature examples.
2. Optimize positive parameters in log coordinates. Apply the chain rule. For MAP specify the coordinate
   system of the target density. Optimization of a physical-scale density through log coordinates differs
   from sampling a transformed density, which needs the change-of-variable Jacobian. Start with full-batch
   [L-BFGS](../numerics/Optimization.md#l-bfgs), then bounded [L-BFGS-B](../numerics/Optimization.md#l-bfgs-b), fixed
   parameter groups and seeded restarts. A failed line search must leave a diagnostic result.
3. For Bayesian inference use the [marginal likelihood in
   Bayesian](../bayesian/Curves.md#integrate-out-a-gaussian-curve) and bind the priors there. With draws of
   hyperparameters, average conditional variances and add the variance of conditional means, respecting weights.
   Preserve draw identity across predictions. Add [Cholesky derivatives](https://arxiv.org/abs/1602.07527) when models
   genuinely need the factor itself differentiated. Validate them separately from correlation-factor transforms.

## Bayesian curves

Retain the one-dimensional squared-exponential [NetMC curve behavior](https://github.com/frankbuckley/netmc/blob/main/src/NetMC/GaussianProcess.cs).
A [Hilbert space approximation](https://arxiv.org/abs/2004.11408) represents a latent curve with
fixed basis functions and parameter-dependent spectral weights. It can supply a latent predictor
for a non-Gaussian likelihood. `Model.ApproximateGaussianProcess` in Bayesian adds
[such a curve](../bayesian/Curves.md#fit-an-approximate-curve) to a model.

* Record center, half-width, basis count, kernel, length-scale range and coefficient order. Evaluate each unique age
  once, gather back to rows and sum adjoints for repeated ages. Keep one likelihood contribution per observation. Check
  domain boundaries and refuse unsupported extrapolation. Reconstruct predictions at new ages from saved joint draws.
* Exercise a trend plus latent departure, logistic link and beta-binomial observations as in
  [GrowthCurve](../bayesian/samples/GrowthCurve/README.md). Compare latent curves, expected scores and simulated
  outcomes separately. Vary the domain extension and basis count and compare implied covariance with the exact kernel
  across the stated length-scale range.
* `Axiotypic.Statistics.GaussianProcesses` owns the kernel, spectral density, basis evaluation and spectral scaling.
  Bayesian supplies the curve, priors, likelihood and posterior state directly over that numerical library. Compare the
  implied covariance against the shared exact kernel. `Axiotypic.MachineLearning.Bayesian` could later pass the predictive
  distributions to pipelines. A finite Hilbert basis and variational Fourier inducing variables have different
  objectives and persistence requirements.

### Basis functions for a curve

[`HilbertSpaceBasis`](../numerics/src/Axiotypic.Statistics.GaussianProcesses/HilbertSpaceBasis.cs) supplies the
fixed functions and their weights for the squared exponential kernel. Its curve is a weighted sum of sine waves:

```text
φⱼ(x) = sin(ωⱼ (x − center + L)) / √L      ωⱼ = jπ / (2L)      j = 1, …, m
wⱼ    = √S(ωⱼ)                             S(ω) = variance × √(2π) × ℓ × exp(−½(ℓω)²)
f(x)  = Σⱼ wⱼ zⱼ φⱼ(x)                     zⱼ independent standard normal
```

L is the half-width of the interval, m the number of functions and ℓ the length scale. This example draws one curve:

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Numerics.RandomNumbers;

var basis = new HilbertSpaceBasis(center: 5, halfWidth: 9, count: 18);
double[] x = [0, 2.5, 5, 7.5, 10];
var functions = new double[x.Length * basis.Count];
basis.Evaluate(x, new TensorSpan<double>(functions, [x.Length, basis.Count]));

var weights = new double[basis.Count];
basis.Weights(lengthScale: 1.5, variance: 2, weights);
var z = NormalDistribution.Standard.Sample(basis.Count, new Philox(1));
var curve = new double[x.Length];
for (var i = 0; i < x.Length; i++)
{
    for (var j = 0; j < basis.Count; j++)
    {
        curve[i] += functions[i * basis.Count + j] * weights[j] * z[j];
    }
}
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.GaussianProcesses
open Axiotypic.Numerics.RandomNumbers

let basis = HilbertSpaceBasis(center = 5., halfWidth = 9., count = 18)
let x = [| 0.; 2.5; 5.; 7.5; 10. |]
let functions = Array.zeroCreate<float> (x.Length * basis.Count)
basis.Evaluate(x, TensorSpan<float>(functions.AsSpan(), [| nativeint x.Length; nativeint basis.Count |]))

let weights = Array.zeroCreate<float> basis.Count
basis.Weights(lengthScale = 1.5, variance = 2., weights = weights)
let z = NormalDistribution.Standard.Sample(basis.Count, Philox 1UL)

let curve =
    Array.init x.Length (fun i ->
        Seq.sum (seq { for j in 0 .. basis.Count - 1 -> functions[i * basis.Count + j] * weights[j] * z[j] }))
```

* **Order.** Coefficient j belongs to ωⱼ, so frequencies rise from the lowest. Every function is zero at the lower end
  and rises from there. A saved draw of z or w × z needs this order, the center, the half-width and the count. A draw of
  z also needs the length scale and variance of the same draw, or the weights. The product w × z already includes them.
* **Accuracy.** Let r be the largest distance from the center to an input, now or in a later prediction. The implied
  covariance differs from the exact kernel by at most the error in this table, at any length scale that meets both
  conditions.

  | Half-width at least | Count at least | Largest error, before rounding |
  | --- | --- | --- |
  | r + 2ℓ | 2L / ℓ | 0.5% of the variance |
  | r + 3ℓ | 4L / ℓ | 10⁻⁷ of the variance |

  Both follow from the bound 2 × variance × (erfc(mπℓ / (√8 L)) + Σₙ exp(−2((L − r + 2nL) / ℓ)²)) for n = 0, 1, ….
  Integrating the decreasing spectral density above the last frequency bounds the contribution of the omitted waves.
  The second term bounds the effect of the ends. By the Poisson summation formula, the sum over all j is the kernel
  plus copies of it reflected in the ends.

  The table and the bound describe exact arithmetic. Rounding adds an error that is usually far smaller. It can exceed
  the variance itself if the length scale and variance are so small that the weights fall below 2.2 × 10⁻³⁰⁸, where a
  double has fewer digits.
* **A short length scale.** With too few functions the curve cannot turn quickly enough and loses variance. At
  m = L / (2ℓ) the average variance over the interval is below 57% of the exact one.
* **A long length scale.** Every function is zero at both ends of the interval, so inputs near them get too little
  variance. Only a wider interval corrects that, and it needs more functions for the same shortest length scale.
* **An unknown length scale.** Choose the half-width for the longest plausible length scale and the count for the
  shortest. `HilbertSpaceBasis.ForLengthScales` does this from the smallest and largest input, with the first row of the
  table, or with the second for `HilbertSpaceAccuracy.Strict`. Then check that the posterior stays within the range that
  `GetLengthScaleRange` returns. It solves the same two conditions for ℓ: from 2L / m to (L − r) / 2, or from 4L / m to
  (L − r) / 3. An [inverse gamma prior](../bayesian/Priors.md#use-an-inverse-gamma-prior-for-a-length-scale) keeps the
  length scale away from zero.

## Scaling beyond exact fits

| Stage | Implementation | Evidence to advance |
| --- | --- | --- |
| [Collapsed variational free energy](https://proceedings.mlr.press/v5/titsias09a.html) | Follow [PTGP VFE](https://github.com/pymc-devs/ptgp/blob/main/ptgp/gp/vfe.py) for Gaussian data. Start with fixed inducing points. Use the low-rank covariance plus the trace correction. Stream sufficient statistics in blocks. With m points target O(nm² + m³) time. | Check the bound against exact log likelihood at the same parameters. Recover the exact result when inducing and training points coincide in a well-conditioned case. Track residual trace, held-out score, time and memory as m changes. |
| [Stochastic variational GP](https://arxiv.org/abs/1309.6835) | Start with whitened Gaussian inducing variables and a triangular variational factor. For uniform minibatches scale the expected log likelihood by n/batch size and subtract one KL divergence. Reuse Adam, batching and checkpoint support. | Compare full-data Gaussian results to the collapsed optimum. Average fixed-state minibatch gradients against full-data gradients. Check resumed updates and short batches. |
| Non-Gaussian responses | Follow [PTGP likelihood operations](https://github.com/pymc-devs/ptgp/tree/main/ptgp/likelihoods). Implement expected log likelihood, predictive moments and predictive log density separately. Use analytic expectations or checked quadrature. | Validate Bernoulli calibration and Poisson moments first. Test tails and dispersion for negative binomial and Student t. Compare small fits with high-accuracy integration or posterior simulation. |
| [Variational Fourier features](https://www.jmlr.org/papers/v18/16-579.html) | Generalize inducing variables to covariance and cross-covariance operations. Start with [one-dimensional Matérn features](https://github.com/pymc-devs/ptgp/blob/main/ptgp/inducing_fourier.py) and explicit domain checks. | Compare structured solves and determinants against dense small matrices. Measure error near boundaries and the cost of increasing frequencies. |

Choose between exact, basis and inducing methods using predictive log score, interval coverage, RMSE, wall time and
peak memory on the same splits. Add staged tuning, inducing-point initialization by k-means and trainable locations once
fixed locations work. Investigate Kronecker or Toeplitz structure, state-space methods, matrix-free iterative solves and
correlated outputs only with a specific workload and an independent accuracy reference.
