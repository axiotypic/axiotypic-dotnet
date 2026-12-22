# Gaussian processes

[Plan and workstreams](machine-learning-plan.md) · [API](machine-learning-api.md) · [Execution](machine-learning-execution.md)

Start with exact conditioning for one real response, known Gaussian observation noise and
fixed parameters in double precision. This is useful on its own and gives a reference for every
approximation. Develop the NetMC curve migration alongside it. Use
[scikit-learn's GP regressor](https://scikit-learn.org/stable/modules/gaussian_process.html)
for independent fixtures with hyperparameter optimization and target normalization disabled.
Match the kernel and set its training diagonal adjustment to the observation variance.
Compare latent variances before adding query noise.

The [Bayesian implementation](../bayesian/src/Axiotypic.Bayesian/README.md#fit-exact-gaussian-processes)
now supports exact one-dimensional conditioning, differentiable marginal likelihoods,
latent curves and predictions over posterior draws. Its squared exponential and Matérn
kernels live in [Numerics.GaussianProcesses](../numerics/src/Axiotypic.Numerics.GaussianProcesses/StationaryCovariance.cs).
The Learning and Bayesian projects share this assembly. Learning uses the composable
`Kernel` API for feature matrices. Bayesian models use `StationaryCovariance` for
one-dimensional inputs and derivatives with respect to kernel parameters.

## One model, several questions

Reference the [Learning GP project](../learning/src/Axiotypic.Learning.GaussianProcesses) for the
current source implementation. The [kernel project](../numerics/src/Axiotypic.Numerics.GaussianProcesses)
provides constant, linear and squared exponential kernels and their sums. The estimator uses a zero
prior mean, fixed parameters and no jitter. Further kernels, fitting and approximations remain proposals.
The example reproduces the [executable reference](machine-learning-reference.fsx)
using the same `x`, `y` and `query` as the [ridge example](machine-learning-api.md#the-same-fit-in-both-languages).

```csharp
using Axiotypic.Learning.GaussianProcesses;
using Axiotypic.Numerics.GaussianProcesses;

var kernel = Kernels.Constant(variance: 1.0) + Kernels.Linear(variance: 1.0);
var gp = GaussianProcess.Exact(kernel, noiseVariance: 1.0);
var fit = gp.Fit(x, y);

double[] mean = fit.Predict(query);
var latent = fit.PredictLatent(query);
var observed = fit.PredictObservations(query);
var joint = fit.PredictJointLatent(query);
```

```fsharp
open Axiotypic.Learning.GaussianProcesses
open Axiotypic.Numerics.GaussianProcesses

let kernel = Kernels.Sum(Kernels.Constant(1.0), Kernels.Linear(1.0))
let gp = GaussianProcess.Exact(kernel, noiseVariance = 1.0)
let fit = gp.Fit(x, y)

let latent = fit.PredictLatent(query)
let observed = fit.PredictObservations(query)
```

The zero mean and uncentered linear term give `k(a,b) = 1 + ab`. Both marginal means equal
`4.25`. `latent.Variance[0]` is `19/12`. `observed.Variance[0]` is `31/12`.
Return `[q]` means and variances for `q` queries. A joint request returns a `[q,q]` covariance.
Expose draws in `[draw,query]` order with an explicit random source. A sampled curve must
preserve correlation across query points. Independent marginal draws would give the wrong
uncertainty for a difference or integral.

### Components

Borrow the separation between [PTGP kernels](https://github.com/pymc-devs/ptgp/blob/main/ptgp/kernels/base.py),
[likelihoods](https://github.com/pymc-devs/ptgp/blob/main/ptgp/likelihoods/base.py),
[objectives](https://github.com/pymc-devs/ptgp/blob/main/ptgp/objectives.py) and
[prediction specifications](https://github.com/pymc-devs/ptgp/blob/main/ptgp/gp/base.py).
Validate combinations at construction. Use a trained predictor to own reusable state.

| Component | First implementation | Extensions |
| --- | --- | --- |
| Mean | Zero, fixed constant or linear coefficients | Regression design, learned coefficients, offsets, Bayesian mean functions |
| Covariance | Constant, linear, squared exponential and Matérn 3/2 and 5/2 | Matérn 1/2, periodic, rational quadratic, categorical, random walk, input warping and nonstationary length scales |
| Composition | `Sum`, `Product`, `Scale`, optional `+` and `*`, active columns, shared or per-feature length scales | Named axes, parameter sharing, additive component predictions |
| Likelihood | Gaussian with scalar noise variance | Known per-row variances with explicit query noise variance, then Bernoulli, Poisson, negative binomial and Student t with suitable inference |
| Inference | Exact conditioning and log marginal likelihood | Optimization, posterior sampling, finite basis and inducing-variable approximations |

Kernels need three operations that write into destinations. Fill a symmetric training matrix,
a rectangular cross-covariance and a diagonal without materializing a square matrix. Use
`Distances.Cross` on scaled inputs where appropriate, or fill tiles directly. For the squared
exponential use `variance × exp(−½ Σ ((xⱼ − x′ⱼ)/ℓⱼ)²)`. Validate finite parameters, positive
length scales and distinct in-range active columns. A categorical equality kernel operates on keys.
Integer positions alone do not define distances between unordered categories.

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

* To build the training matrix, the fit computes one triangle and mirrors it.
  [Cholesky](../numerics/src/Axiotypic.Numerics/CholeskyFactorization.cs) checks both
  triangles for exact agreement. A valid kernel may be semidefinite. The current
  fit rejects duplicate noiseless rows. A future opt-in jitter policy should cap
  the adjustment relative to the covariance scale and report each retry.
  The linear kernel compensates for errors in products and sums. It transfers a power of
  two between factors when a tiny variance would cost precision before multiplication
  by a large feature. If an individual product or partial sum overflows, or if opposing
  products cancel about half the significant bits, the linear kernel recomputes the
  dot product with exact products. Both linear kernels and kernel sums also retry
  within a factor of two of overflow. In the same range, the fit recomputes
  noisy diagonals from the original kernel terms and adds noise before rounding.
  Rounding the prior first can hide overflow or reject a finite diagonal.
* Nested kernel sums normally accumulate their terms in one compensated pass. An overflowing
  partial sum, a term that loses precision at the subnormal limit, or severe cancellation
  triggers a retry that combines the original kernel products before rounding. This preserves
  small contributions that would disappear if each kernel rounded its result separately.
  The squared exponential retry forms the squared distance and squared length scale
  with exact products. It reduces the exponential argument by a power of two, evaluates
  a fixed-point series and squares the result repeatedly while tracking its exponent.
  This preserves small differences even when two distances greater than one length
  scale round to the same double. The retry accounts for the kernel variance and
  the largest weight in a product. When recomputing training covariances, mean
  refinement accounts for both target and query weights. At the overflow midpoint,
  matrix entries, weighted products and covariance residuals compare signed
  exponential terms before rounding. A positive correlation too small to store
  can still move a negative covariance back into range. Ordinary evaluation
  still uses `Math.Exp`.
* For normal double values, positive observation noise must account for more than
  32 × n × 2⁻⁵² of each training diagonal after addition. If this check fails,
  `Fit` throws `InvalidOperationException` identifying the row.
  For example, 2⁵² + 1 is exactly representable but its square root
  rounds to 2²⁶. Treating this as a noiseless observation would understate uncertainty.
  The check is conservative because later solves and variance subtraction also round.
  Explicitly specifying zero noise still requests interpolation.
* [Scaled diagonal pivoting](../numerics/Linear-algebra.md) selects the largest remaining
  fraction of the original variance at each step. The fit rejects a numerically singular
  covariance when no fraction exceeds 32 × n × 2⁻⁵². This allows for round-off in the kernel
  and factorization. A noiseless linear kernel plus a constant on three scalar inputs has
  rank at most two, even if the first two inputs nearly coincide. The fit stores features
  and solves for weights in pivot order. Queries and predictions retain their original order.
* Pivots alone can miss dependencies involving many rows. The smallest eigenvalue of the
  training correlation matrix `C` must exceed the rank tolerance `τ`. A second threshold
  of 2⁻²⁶ determines when predictions and likelihoods need higher precision. A fit that
  passes the rank check can still need refinement even if every pivot is large.
  The fit tries the stronger bound first unless the pivots already require refinement.
  Noise or strict diagonal dominance can establish the bound. Otherwise the fit tests
  `C − shift I` for positive definiteness. If necessary it repeats the test at `τ`.
  Both tests reuse the covariance buffer and can take O(n³) time. The shifts apply
  only to these checks.
* Subnormal diagonal values have fewer significant bits. For such a value `d`, the noise
  check uses `32 × n × double.Epsilon / d`. Pivoting uses the largest relative tolerance
  across the diagonal. If this reaches one, the fit fails and the covariance needs rescaling.
* The exact fit uses `LogDeterminant()` and `SolveScaled`. For example, a single noiseless observation
  of 10⁻²⁰⁰ with constant variance 10²⁰⁰ has weight 10⁻⁴⁰⁰. Retaining its binary exponent until
  the dot product recovers the observed mean. The likelihood applies the factor of ½ inside the
  dot product so that the intermediate quadratic can exceed the double range.
  Near overflow, the fit refines the solve for `α` before combining `−½ yᵀα`
  with the log normalization `−½ (log det A + n log(2π))`. Even rounding the
  normalization to a double can change whether the complete likelihood fits.
  If the quadratic is close enough to the overflow midpoint, a fraction-free
  solve supplies the determinant and the exact quadratic for the retained
  kernel terms. The fit compares the remaining margin with the normalization
  using fixed-point logarithms. It doubles the precision from 128 up to 4,096
  fractional bits as needed. If the comparison still falls within the error
  bound, the fit raises `InvalidOperationException`.
  The fit also refines the likelihood when the correlation eigenvalue check
  calls for refinement or a pivot variance is subnormal or at most 2⁻²⁶ of its
  original diagonal entry. For instance, computing `(1 + g²) − 1` for `g = 2 × 10⁻⁷`
  can lose enough precision to change the sign of the log likelihood.
  The fit recomputes the kernel and noise terms, scaling each
  row and column by a power of two. A second Cholesky factorization uses the discarded
  covariance buffer, saving rounding remainders in the opposite triangle for use in
  later pivots and the forward solve. The quadratic and log determinant both account
  for the scaling. This can add O(n³) work and O(n) extra storage.
* `Kernel.CrossAndMultiply` computes the means alongside the cross-covariance matrix. When
  terms nearly cancel or a covariance loses precision at the subnormal limit, it combines
  the original covariance terms with the scaled weights before rounding. A small error
  in a nearly zero weight can dominate the mean even when the terms have the same sign.
  The model also checks the mean against `√k(q,q) ‖L⁻¹y‖`. For a small mean, it tightens
  this bound to `‖L⁻¹b‖ ‖L⁻¹y‖` so that distant queries can skip an expensive retry.
  If necessary it refines `w = solve(A, b)` and evaluates `wᵀy` using the stored responses.
  A mean within a factor of two of overflow also takes this path, since rounding
  the training weights can hide overflow even in an exact dot product. Near that
  boundary the scalar solve targets 160 bits of precision. If the residual can
  still change which side of the overflow midpoint the result falls on, a
  fraction-free solve applies the remaining correction before rounding. This
  exceptional case uses O(n²) matrix entries and O(n³) arithmetic operations
  with integers that can grow with the training size.
  Even one cross-covariance that rounds to zero or a subnormal value can invalidate
  the projection norm. The fit uses the training scales and correlation bound to
  check whether these terms are negligible. If the check fails, the model refines
  the mean, variance and every joint covariance involving that query from the
  original features. Exact zeros alone never trigger this retry.
  The forward solve also checks for underflow. For example, dividing a normal
  cross entry of 10⁻¹⁷⁰ by a pivot of 10¹⁵⁴ rounds to zero. The lost projection
  can still contribute to a covariance with a much larger query. If a component
  loses range and the remaining projection cannot establish that it is negligible,
  the model retries before using the projection norm or any of its dot products.
  Mean-only prediction also takes this path when a cross-covariance overflows.
  The final mean must be finite. Both `Kernel.Cross` and `Kernel.CrossAndMultiply`
  require every entry of the requested matrix to be finite.
  If the pivot or eigenvalue checks call for refinement, even a large mean can be
  inaccurate. For such fits with nonzero targets, the model always refines the mean.
  The ordinary mean calculation requires no additional solves.
* Marginal and joint predictions use `SolveLowerMany` to compute V in place, with
  one column per query and a separate underflow flag for each column. A single
  query uses `SolveLower` with the same summation order. See the
  [batched solve rules](../numerics/Linear-algebra.md#multiple-right-hand-sides).
  The marginal variance is `k(u,u) − ‖L⁻¹b‖²`.
  An overflowing dot product or a subtraction that loses about half the significant bits
  triggers refinement. Small pivots amplify errors in the training covariance. The fit
  divides the usual relative threshold of 2⁻²⁶ by the smallest pivot fraction, capped
  at one. If that threshold reaches one, a pivot variance is subnormal or the
  correlation eigenvalue check calls for refinement, all posterior covariances
  use refinement. A noiseless observation has exactly zero posterior variance at
  the observed input.
  For `PredictObservations`, a noisy variance within a factor of two of overflow
  triggers a separate calculation of `k(u,u) + noise variance − bᵀ solve(A, b)`. It includes
  the noise before rounding and uses the same scalar refinement as the mean.
  This preserves the contribution of a small posterior reduction even when the
  rounded latent variance alone would put the total on the overflow midpoint.
* A squared exponential can be too small to store even in the refined calculation.
  Near the overflow midpoint, the predictor compares the signed distance from
  the midpoint with the omitted training terms `E` and query terms `e`. These
  terms can reverse rounding in either direction. Write `v = solve(A, b)`,
  `u = solve(A, y)` and `r = e − Ev` for the retained system. The mean changes
  by `uᵀr − (Eu)ᵀ solve(A + E, r)`. The variance reduction changes by
  `2vᵀe − vᵀEv + rᵀ solve(A + E, r)`. The last term can dominate even when
  the first-order correction is negative.
  The predictor bounds the remaining solve and reuses the retained factors
  to expand it only when it could change the decision. It groups equal
  exponential arguments and subtracts the smallest argument before
  exponentiation. This preserves ratios even at a length scale of
  `double.Epsilon`. If the bound still straddles the midpoint after one
  correction per training row, the predictor reports overflow.
* For a linear kernel, optionally summed with constant and other linear kernels,
  `Kernel.TryGetAffineParameters` supplies the slope and intercept variances. The retry
  projects the queries off the observed directions in feature space and takes the inner
  product of the remaining components. For instance, observing `[3, 0]` without noise
  leaves variance 1 at `[100000000.00000003, 1]` under a unit linear kernel. Rounding
  the cross-covariance before the solve could erase the second feature's contribution.
  Each residual coordinate stays in an exact accumulator across projection passes.
  Rounding coordinates separately can introduce a spurious component orthogonal to the
  training rows, which subsequent projections cannot remove. For noisy observations
  the inner product weights each independent noise coordinate by its variance.
* For other kernels, including mixed linear and squared exponential sums, refinement
  retains the original kernel terms in `r = b − A w`. It solves for corrections using
  the cached factor and computes the covariance as `k(u,v) − wᵤᵀbᵥ − rᵤᵀwᵥ`.
  This formula makes the remaining projection error second order. Each pass evaluates
  at most one triangle of the training kernel and reuses up to 2,048 off-diagonal
  entries across passes. This bounds the cache size independently of the training set.
  Both refinement paths rescale the right-hand side, stop when the correction is
  negligible and report nonconvergence after 256 passes. They can allocate temporary
  integer and array storage. Joint prediction reuses refined projections within the call.
* The [reference calculation](machine-learning-reference.fsx) subtracts VᵀV from K(U,U)
  with `Matrix.SymmetricRankK`. The fitted model keeps each prior and dot product
  separate until it has checked for cancellation. In joint prediction the norm
  product `‖L⁻¹bᵤ‖ ‖L⁻¹bᵥ‖` gives the scale for testing
  cross-covariances. Nearly orthogonal projections can have a tiny dot product even
  when the solve has introduced significant error. If the refined cross-covariance is
  also tiny relative to the product of the posterior standard deviations, a separate
  solve refines `k(u,v) − wᵤᵀbᵥ` to the scale of that individual entry.
* `ClampedVarianceCount` reports corrections to round-off-sized negative variances.
  The tolerance uses the finite prior variance even when the squared norm overflows.
  A materially negative variance raises an exception. Joint prediction clears a row
  and column whenever the corresponding posterior variance resolves to zero.
* Exact factorization costs O(n³) time and O(n²) storage. At 10,000 rows one full double matrix
  occupies about 763 MiB. Budget for both the training covariance and the factor, plus features,
  responses, weights and up to two integers per observation for the permutation and optional weight exponents.
  `GaussianProcess.EstimateExactFitBytes(observationCount, featureCount)` estimates this
  array storage excluding caller inputs, object headers and temporary arithmetic allocations.
  The scaled likelihood retry uses three additional doubles per observation for the
  diagonal remainders and the two parts of the forward solution.
* Test noiseless interpolation on distinct points with a strictly positive definite kernel,
  repeated queries, padded inputs, tiny and large scales, joint symmetry and marginal equality.
  For repeated queries a joint latent covariance may be singular. Reuse one latent draw per
  distinct query or factor the semidefinite covariance with an explicit rank policy.

### A two-point check

Take `X = [0,1]`, `y = [1,−1]`, zero mean, squared exponential variance 1, length scale
`1/√(2 log 2)` and noise **variance** 1/2. With no jitter the off-diagonal is 1/2 and the
training diagonal including noise is 3/2. The determinant is 2 and `α = [1,−1]`.
At the training points the posterior means are `[1/2,−1/2]`, latent variances `5/16`,
latent cross-covariance `1/16` and new observation variances `13/16`.
The log marginal likelihood is `−1 − (log 2)/2 − log(2π)`. The [reference script](machine-learning-reference.fsx)
checks the off-diagonal entry and detects confusion between noise standard deviation and variance.

## Learning parameters

Add an explicit optimization request after fixed conditioning. Report parameter names, units,
initial and final values, bounds, objective components, gradient norm, convergence, number of
factorizations and jitter. Keep the default `Fit` reproducible with supplied parameters.
Separate maximum marginal likelihood, maximum a posteriori (MAP) estimates and integration over
hyperparameter draws. Plug-in predictions condition on a single parameter vector.

1. Differentiate the [log marginal likelihood](https://gaussianprocess.org/gpml/chapters/RW5.pdf).
   For a parameter θ, use `½(αᵀ A′ α − tr(solve(A,A′))) + m′ᵀα`. Reuse factors, solve in blocks,
   and benchmark the cost per parameter. Hold jitter fixed during a derivative check. Compare
   each derivative to central differences on the two-point and multi-feature examples.
2. Optimize positive parameters in log coordinates. Apply the chain rule. For MAP specify the
   coordinate system of the target density. Optimization of a physical-scale density through
   log coordinates differs from sampling a transformed density, which needs the change-of-variable
   Jacobian. Start with full-batch [L-BFGS](../numerics/Optimization.md#l-bfgs), then bounded
   [L-BFGS-B](../numerics/Optimization.md#l-bfgs-b), fixed parameter groups and seeded
   restarts. A failed line search must leave a diagnostic result.
3. For Bayesian inference expose the marginal likelihood as a density contribution and bind priors
   in Bayesian. With draws of hyperparameters, average conditional variances and add the variance
   of conditional means, respecting weights. Preserve draw identity across predictions.
   Add [Cholesky derivatives](https://arxiv.org/abs/1602.07527) when models genuinely need the
   factor itself differentiated. Validate them separately from correlation-factor transforms.

## Bayesian curves

Retain the one-dimensional squared-exponential [NetMC curve behavior](https://github.com/frankbuckley/netmc/blob/main/src/NetMC/GaussianProcess.cs).
A [Hilbert space approximation](https://arxiv.org/abs/2004.11408) represents a latent curve with
fixed basis functions and parameter-dependent spectral weights. It can supply a latent predictor
for a non-Gaussian likelihood before a general variational GP trainer exists.

* Record center, half-width, basis count, kernel, length-scale range and coefficient order.
  Evaluate each unique age once, gather back to rows and sum adjoints for repeated ages.
  Keep one likelihood contribution per observation. Check domain boundaries and refuse unsupported
  extrapolation. Reconstruct predictions at new ages from saved joint draws.
* Exercise a trend plus latent departure, logistic link and beta-binomial observations as in
  [GrowthCurve](https://github.com/frankbuckley/netmc/blob/main/samples/GrowthCurve/Program.cs).
  Compare latent curves, expected scores and simulated outcomes separately. Vary the domain
  extension and basis count and compare implied covariance with the exact kernel across the
  stated length-scale range.
* `Axiotypic.Numerics.GaussianProcesses` owns the kernel, spectral density, basis evaluation and
  spectral scaling. Bayesian supplies the curve, priors, likelihood and posterior state directly
  over that numerical library. Compare the implied covariance against the shared exact kernel
  before Learning ships. The optional `Axiotypic.Learning.Bayesian` bridge exposes the resulting
  predictive distributions to pipelines. A finite Hilbert basis and variational Fourier inducing
  variables have different objectives and persistence requirements.

## Scaling beyond exact fits

| Stage | Implementation | Evidence to advance |
| --- | --- | --- |
| [Collapsed variational free energy](https://proceedings.mlr.press/v5/titsias09a.html) | Follow [PTGP VFE](https://github.com/pymc-devs/ptgp/blob/main/ptgp/gp/vfe.py) for Gaussian data. Start with fixed inducing points. Use the low-rank covariance plus the trace correction. Stream sufficient statistics in blocks. With m points target O(nm² + m³) time. | Check the bound against exact log likelihood at the same parameters. Recover the exact result when inducing and training points coincide in a well-conditioned case. Track residual trace, held-out score, time and memory as m changes. |
| [Stochastic variational GP](https://arxiv.org/abs/1309.6835) | Start with whitened Gaussian inducing variables and a triangular variational factor. For uniform minibatches scale the expected log likelihood by n/batch size and subtract one KL divergence. Reuse Adam, batching and checkpoint support. | Compare full-data Gaussian results to the collapsed optimum. Average fixed-state minibatch gradients against full-data gradients. Check resumed updates and short batches. |
| Non-Gaussian responses | Follow [PTGP likelihood operations](https://github.com/pymc-devs/ptgp/tree/main/ptgp/likelihoods). Implement expected log likelihood, predictive moments and predictive log density separately. Use analytic expectations or checked quadrature. | Validate Bernoulli calibration and Poisson moments first. Test tails and dispersion for negative binomial and Student t. Compare small fits with high-accuracy integration or posterior simulation. |
| [Variational Fourier features](https://www.jmlr.org/papers/v18/16-579.html) | Generalize inducing variables to covariance and cross-covariance operations. Start with [one-dimensional Matérn features](https://github.com/pymc-devs/ptgp/blob/main/ptgp/inducing_fourier.py) and explicit domain checks. | Compare structured solves and determinants against dense small matrices. Measure error near boundaries and the cost of increasing frequencies. |

Choose between exact, basis and inducing methods using predictive log score, interval coverage,
RMSE, wall time and peak memory on the same splits. Add staged tuning, inducing-point initialization
by k-means and trainable locations once fixed locations work. Investigate Kronecker or Toeplitz
structure, state-space methods, matrix-free iterative solves and correlated outputs only with a
specific workload and an independent accuracy reference.
