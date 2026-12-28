# R-hat study evaluation plan, version 1

This plan implements the [agreed
design](https://github.com/axiotypic/axiotypic-dotnet/issues/700#issuecomment-8149057356). It fixes the comparisons
before the evaluation seeds are used. No policy tuning on these draws. A revision needs new seeds. The sampler and the
default checks stay unchanged.

## Allocation

Use Release JIT with the runtime defaults. [Design.cs](../../bayesian/samples/SamplingWarnings/Design.cs) enumerates the
cells in order. Use Philox with seed 71000000 for development assignment and 73000000 for evaluation assignment.
Increment the corresponding integer once per independent path or matched set, before using it as the observation seed.
Share seeds only within the sets below. Use a separate Philox stream for assignment. Development uses one path per
design, two per randomized fault family, and all supplementary cells. Development results never enter the report.

The final 29,232 fits use observation seeds 73000001 through 73012260 in this order.

1. **Scalar**. Cross 2, 4, 8 and 16 chains with stationary Gaussian AR(1) correlations 0, 0.5, 0.6, 0.7, 0.8 and 9/11.
   Use 48 independent paths per cell. Read prefixes of 250, 500, 1,000, 2,000 and 4,000 from each chain. The finite mean
   ESS is chain count times length divided by `1 + 2 sum[(1 - k / length) rho^k]` for lags 1 through length minus one.
2. **Panels**. Four chains of 1,000 at serial correlation 0.6. For each latent correlation 0, 0.5 and 0.9 use 12 seeds.
   Within each seed run normal, lognormal, Student t and discrete panels of widths 1, 100 and 1,000. Use independent
   standard Gaussian AR(1) paths for the common factor and each residual, weighted by the square roots of the
   correlation and its complement. Use six independent fields for t, dividing the first by the root mean square of the
   other five. Transform a single field for the other shapes. Share the first columns across widths.
3. **Injected faults**. In order, shift, stuck, spread, drift, missed mode and missed tail. In each family use 1,536
   independent seeds with four chains of 1,000 independent draws. Draw severity then scope independently with equal
   probabilities using successive assignment uniforms below or above 0.5. Use only the altered arm for safety. Pair each
   with the unchanged law on the same random numbers. After each family add one supplementary seed for each chain count
   and severity. For each use all five lengths and three arms (unchanged, first chain, all chains). Supplementary
   comparisons are descriptive.
4. **NUTS benefit**. In order, independent normal, rotated normal, centered funnel, noncentered funnel. For each target
   use 64 independent seeds at four chains and 500 warm-up steps. Retain 1,000, 2,000 and 4,000 draws per chain from
   identical starts and streams. After each target add one seed for each chain count at 1,000 draws, comparing 0, 50 and
   500 warm-up steps. Exclude these supplementary runs from both primary comparisons.
5. **Short warm-up**. Use 1,536 more seeds with four chains of 1,000. Choose the target by uniform quartiles of the next
   assignment draw and 0 or 50 steps by halves of the following draw. Pair with 500 steps. Only the short run
   contributes to safety.

## Faults and targets

Alter either the first chain or all chains. Use standard normals unless stated otherwise.

| Family | Small | Large | Operation |
| --- | ---: | ---: | --- |
| Shift | 0.25 | 1 | Add throughout. |
| Stuck | Half | All | Repeat the last draw before freezing, or draw one. |
| Spread | 1.5 | 2 | Multiply about zero. |
| Drift | 0.5 | 2 | Ramp linearly from zero to this final offset. |
| Mode | 0.10 | 0.50 | Omit the positive component of this weight. |
| Tail | 0.025 | 0.10 | Multiply uniforms by one minus this mass before normal inversion. |

Use [the N45a models](../bayesian-nuts/Comparison.md), production start draws and per-chain fit streams. Use target
acceptance 0.9, diagonal adaptation, depth 10 and maximum energy increase 1,000. At zero warm-up use unit mass and the
initial step search only. Time initialization, adaptation including step searches, and retention separately. Exclude
warm-up events from classification. Require agreement with the production sampling check.

## References and scoring

For continuous laws the event is strictly above the population 97.5th percentile and has probability 0.025. Use the
following population answers. Here z is the standard normal quantile at the requested probability.

| Target | Mean | SD | Quantiles |
| --- | ---: | ---: | --- |
| Normal with SD s | 0 | s | s times z |
| Lognormal | exp(0.5) | sqrt(e² − e) | exp(z) |
| Student t with 5 degrees of freedom | 0 | sqrt(5/3) | 2.0150483733 and 2.5705818356 |
| Discrete on 0 through 6 | 2.2 | sqrt(1.68) | 4 and 5, with mass 0.01 above 5 |
| Mixture with weight p | 6p − 3 | sqrt(1 + 36p(1 − p)) | Invert (1 − p) Φ(x + 3) + p Φ(x − 3). |
| Centered funnel coordinate | 0 | exp(2.25) | 5.3054515073 and 9.7509153400 |

The ordered masses are 0.10, 0.20, 0.30, 0.25, 0.11, 0.03 and 0.01. Use unit normal SD for the scalar, normal panels and
noncentered latent coordinates. Independent coordinates and rotated principal axes have SD 0.25 and 4. Both sampled
rotated coordinates have SD sqrt((0.25² + 4²)/2). Include both axes in fit checks. Both log spreads have SD 3. For the
centered coordinates integrate Φ(x exp(−1.5z)) over standard normal z. Check composite Simpson quadrature against
adaptive SciPy integration and a bracketed root solve within 1e−9. Report the two N45a lower-tail checks separately.

Calculate signed and absolute mean and interpolated sample 95th percentile errors in target SDs. Flag absolute errors
above 0.10 and 0.20 respectively. Flag absolute tail probability error above 0.015. Keep all errors on warned fits. Any
miss counts once at fit level. Require all references for an accurate fit. Keep failures and unknowns separate.

## Decision

Apply the three quantity checks to simulations. On NUTS also require zero divergences and depth hits and each E-BFMI at
least 0.3. Both ESS minima are 100 per chain. Equality passes. Undefined values warn and unavailable checks prevent a
pass. Classify unrounded R-hat below 1, from 1 through 1.01, above 1.01 through 1.05, or higher. Separate infinite,
undefined and unavailable values. R-hat alone requires every other applicable check to pass across the entire fit.

Compare 1.01, 1.02, 1.05, 1.10, [the frozen lookup](limits.csv), advisory and precision on the same records. For lookup
use the larger of 1.01 and the interpolated 95th percentile of finite fit maxima. Use independent stationary Gaussian
quantities, cycling equally through the six scalar correlations, 60 fits per cell or 24 for widths 100 and 1,000.
Calibration uses consecutive seeds from 72000001, with all counts in the table. Leave unsupported cells unclassified.
Advisory blocks above 1.05 and notes individual values above 1.01 through 1.05. Precision blocks above 1.05 or if
estimated mean Monte Carlo error exceeds 0.05 sample SD or is unavailable.

- At 1,000 draws require at least 20% fewer blocking warnings among accurate benefit controls, pooled from the balanced
  design. Zero baseline warnings cannot establish benefit. Show paired changes and uncertainty.
- In each family divide newly unblocked material errors by all material errors in its primary arm. Never offset losses
  with gains. Require every exact one-sided binomial upper bound at tail area 0.05/42 to be at most 0.01. Even with no
  losses this requires 670 errors per family. Report all qualifying options. Otherwise keep 1.01.
- For accurate scalar and benefit paths warned at 1,000, record first pass at 2,000 or 4,000, extra draws, unresolved
  warnings, reversals and errors on first pass. Repeat for R-hat alone. These are checkpoints only.

Verify identical chain-major binary64 data with ArviZ Stats. Compare relative differences against 1e−10 for rank R-hat
and 1e−9 for bulk and tail ESS. Report convention differences and changes of decision.
