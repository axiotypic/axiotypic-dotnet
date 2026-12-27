# Low-rank Fisher adaptation in NUTS

The correction helped on both rotated Gaussian cases. Only one standard-start pair passed all checks,
short of the three required for a recommendation. Keep it internal. [Results](#results) include the
centered funnel, where both methods missed the deep tail.

Run both methods in a single Release JIT process with the default runtime settings.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --rank
```

## Comparison and decision rule

Use the [five baseline models and their fixed checks](../../../docs/bayesian-nuts/Comparison.md). Repeat the
rotated Gaussian with four supplied starts covering both signs of each principal axis, 16 standard deviations
from zero on the narrow axis and two on the wide axis. Otherwise use the standard random starts.

Pair seeds 29001 through 29004 within each case. Prime each method with seed 29000 and alternate which goes
first. Each fit uses four chains on one worker, 500 warm-up transitions and 1,000 retained draws per chain,
target acceptance 0.8 and maximum depth 10. Compare with [windowed diagonal Fisher](Fisher.md). Both methods
use the same initial streams, window boundaries, step searches and dual averaging. At each update fit the
diagonal and low-rank terms to the same selected positions and their cached scores. Once metrics differ, the
chains can take different paths. Test identical input pairs separately and compare first-window diagonals.

Keep failed fits and their costs. Only compare efficiency within pairs passing all checks. For each fit divide
the lowest bulk and tail effective sample sizes (ESS) across scored quantities by all gradient calls and by
the median time of three runs including initialization and warm-up. Check the ratios for each seed and report
their medians. Inspect both funnel tail probabilities even when diagnostics fail.

For this experiment require the correction to preserve every passing control and avoid numerical failures.
For each rotated case require at least three passing pairs and a median gain above 10% on all four rates.
For wider use also reject a loss above 10% in either median rate per second on the independent Gaussian
or noncentered funnel. Four seeds can screen a candidate, with limited precision for timing and rare events.

## Fitting and applying the correction

This bounded variant of [Fisher estimators, section 2.4.3](https://arxiv.org/pdf/2603.18845#page=8) uses
the existing shrunk diagonal D as a base. Write S for its positive square root. Center the positions and
scores in each window, divide positions by S and multiply scores by S. Build an orthonormal basis Q from
alternating standardized positions and scores in draw order. Use two passes of modified Gram-Schmidt and
skip a residual of length at most `1e-10` times the original length. Stop at 12 directions. This cap can
favor early observations when there are more independent directions.

Project **every** pair onto Q. For each sample covariance use divisor `n − 1` and add `1e-5` to its
diagonal. With X the position covariance and G the score covariance, solve for the positive definite H
in `H G H = X` by symmetric eigendecomposition.

```text
H = G^(-1/2) (G^(1/2) X G^(1/2))^(1/2) G^(-1/2)
```

Keep at most four eigenvalues of H outside the open interval (0.5, 2), largest absolute log first with
smaller values first on ties. Collect them in L and lift their unit eigenvectors back through Q to form U.
Let W denote inverse mass, p momentum and z an independent standard normal vector.

```text
W        = S (I + U (L − I) Uᵀ) S
velocity = W p
energy   = pᵀ W p / 2
p        = S^(-1) (I + U (L^(-1/2) − I) Uᵀ) z
```

Momentum has covariance `W^(-1)`. Whitening multiplies displacement and momentum by inverse factors, so
the endpoint test still uses displacement dotted with momentum. Each update restarts step tuning. The
last 50 warm-up transitions change only the step size. Both settings stay fixed throughout retained sampling.

An invalid base diagonal fails the fit. Rank zero, no variation or no eigenvalue past the cutoff uses
the original diagonal path. A window longer than 200 draws or a dimension above 4,096 also uses that
path. Discard the whole correction for a nonfinite or excessively large standardized entry (magnitude
above `1e60`), failed decomposition, loss of positive definiteness, a selected value outside
`[1e-4, 1e4]`, loss of orthonormality or an invalid corrected diagonal. Record the status, basis size, rank,
base diagonal and retained eigenvalues at each boundary and try again in the next window.

## Results

The [48 fit records](rank.jsonl) include per-window estimates and costs. The run used SDK 11.0.101,
.NET 11.0.1, Windows x64 and 32 logical processors. All 96 pairs of first-window diagonals matched
exactly. Each fit made four start evaluations, 16 metric updates and 20 step searches. All gradient
counts reconciled. All 384 low-rank updates either applied a correction or fell below the cutoff.

The first two columns count passing fits out of four. The remaining columns give the median ratio of
low-rank to diagonal ESS rates over jointly passing seeds. Higher is better.

| Model | Diagonal | Low rank | Pairs | Bulk/gradient | Tail/gradient | Bulk/s | Tail/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Centered funnel | 0 | 0 | 0 | — | — | — | — |
| Noncentered funnel | 4 | 4 | 4 | 1.00 | 1.00 | 0.975 | 0.975 |
| Independent | 4 | 4 | 4 | 1.00 | 1.00 | 0.995 | 0.995 |
| Rotated | 1 | 4 | 1 | 19.81 | 15.28 | 17.96 | 13.86 |
| Rotated, supplied | 3 | 4 | 3 | 22.92 | 15.78 | 19.98 | 13.24 |
| Pooled radon | 4 | 4 | 4 | 1.00 | 1.00 | 1.005 | 1.005 |

On the rotated Gaussian every window retained both directions. With standard starts only seed 29002
passed for both methods. The diagonal control failed R-hat for seeds 29001 and 29004 and tail ESS
for 29003. With supplied starts it failed bulk ESS for 29003. The other three supplied pairs gained
21.64–23.67 times the bulk ESS and 13.10–16.29 times the tail ESS per gradient. Their gains per second
ranged from 18.63 to 20.95 for bulk and 11.60 to 14.56 for tails. The minimum tail ESS across quantities
ranged from 388 to 580 over all eight diagonal fits and 2,149 to 2,725 with the correction.

On the noncentered funnel, independent Gaussian and pooled radon model every window selected rank zero.
All recorded fit statistics and work counts matched the controls exactly apart from timing. The paired
rates per second ranged from 0.968 to 1.009 times the control across these three cases. Both methods
recorded 39 nonfinite target calls on radon and none elsewhere.

On the centered funnel 51 of 64 windows retained directions, yet all eight fits failed the tail, R-hat, ESS and energy
checks. Out of 16,000 draws per method, the diagonal and low-rank fits respectively had 584 and 780 draws below −3,
and **neither had a draw below −6**. The expected counts are about 2,538 and 364. Each method on the noncentered
funnel had 2,510 and 360 draws in those tails. The centered fits had 5 and 12 retained divergences and 4 and 7
retained depth hits respectively. No other case had either problem during sampling.

### Costs

Each entry gives the diagonal and low-rank medians across all four seeds, including failures. Calls are in thousands
per fit. Total time includes all sampler work. Setup sums the 16 boundary estimates timed in a separate warm-up
replay, excluding observation collection, state refreshes and step searches. Application times cover copying a fixed
input, transforming it to momentum, computing velocity and evaluating kinetic energy. Each chain uses 8,192
repetitions after an equal untimed batch, without random numbers or model evaluations. One rotated diagonal
measurement took 138 ns against 6.6–7.1 ns for the other seeds. Treat sub-microsecond measurements as approximate.

| Model | Warm-up calls | Sampling calls | Total ms | Setup µs | Application ns |
| --- | ---: | ---: | ---: | ---: | ---: |
| Centered funnel | 55.9 / 57.0 | 134.9 / 133.3 | 163.3 / 173.8 | 1.85 / 994.4 | 30.4 / 49.5 |
| Noncentered funnel | 12.6 / 12.6 | 25.7 / 25.7 | 35.1 / 36.1 | 1.75 / 865.2 | 30.6 / 30.4 |
| Independent | 12.5 / 12.5 | 14.1 / 14.1 | 20.0 / 20.0 | 0.95 / 62.5 | 6.3 / 6.3 |
| Rotated | 31.6 / 12.4 | 55.9 / 14.8 | 46.0 / 15.7 | 1.15 / 64.4 | 6.9 / 24.7 |
| Rotated, supplied | 31.3 / 12.2 | 59.7 / 14.0 | 48.3 / 15.6 | 1.25 / 63.1 | 6.4 / 25.0 |
| Pooled radon | 10.3 / 10.3 | 19.0 / 19.0 | 239.0 / 237.2 | 2.05 / 133.0 | 8.5 / 8.6 |

### Storage

For d coordinates the trial reserves `2 × 200 × d` doubles per active chain for observation pairs, at most
12.5 MiB. The setup workspace scales as `O(d k + k²)` for basis size k at most 12. A nonzero correction
holds `d + d r + 2 r` doubles at rank r. Applying it costs `O(d r)` time and at most four doubles of scratch.
The diagonal control has no observation buffer or correction. Both use the same diagonal moments.

The table reports maximum extra array payload in bytes. Peak counts the buffer, completed chains' final
corrections and both old and new corrections at a boundary, using the observed ranks in serial chain order.
The last column replaces the new correction with **all** managed bytes allocated during that estimate,
including temporary arrays and the new diagonal. This bounds the additional payload during setup. It
excludes stack space, common sampler state, reporting and object headers on existing arrays. These are
component measurements. Process memory depends on garbage collection and other runtime activity.

| Model | Buffer | Largest correction | Peak | Setup bound |
| --- | ---: | ---: | ---: | ---: |
| Centered funnel | 32,000 | 464 | 33,456 | 49,288 |
| Noncentered funnel | 32,000 | 0 | 32,000 | 47,688 |
| Independent | 6,400 | 0 | 6,400 | 7,752 |
| Rotated, either start | 6,400 | 80 | 6,800 | 8,296 |
| Pooled radon | 9,600 | 0 | 9,600 | 11,736 |

The largest model here has ten coordinates, so the basis cap never excluded an independent direction.
The rotated example has only two coordinates and uses both. Larger correlated targets would test whether
a small fraction of directions can still repay the setup cost.
