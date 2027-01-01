# Can Laplace warn about its own prediction errors?

**Use a large estimated shift in predicted probabilities as a warning.** In the saved comparisons this caught all
42 inaccurate fits and flagged two of the 15 that met the accuracy limits. A small shift leaves important questions
open, especially for intervals, new groups and posteriors with several peaks.

## What the warning measures

The fitted Gaussian is symmetric about the mode. A posterior that falls away faster on one side can have its mean
some distance from that mode. Estimate the leading shift due to this asymmetry, then ask how much the predictions
would move. This uses the fitted model and prediction inputs. It needs neither test outcomes nor reference draws.

1. Let `ℓ` be the unconstrained log target, `m` its mode and `H = LLᵀ` the fitted precision. For each coordinate
   solve `Lᵀ vᵢ = eᵢ`. The outer products of these directions sum to the Gaussian covariance.
2. Evaluate the gradient `g` at the mode and at `m ± h vᵢ`, with `h = 0.1`. Sum
   `[g(m + h vᵢ) + g(m − h vᵢ) − 2g(m)] / (2h²)` over the directions to obtain `b`.
3. Solve `H δ = b`. To see why, expand the gradient around the mode. The linear term contributes `−H δ` for a
   mean shift `δ`. Averaging the quadratic term with the Gaussian covariance gives `b`. Setting their sum to zero
   approximates the zero expected gradient of a smooth density that decays at the boundaries.
4. For each predicted probability `p`, compute `|∇p(m)ᵀ δ|`. Warn if the average reaches the original tolerance of
   0.002, or 0.2 percentage points. For logistic regression each term is `p(m)(1 − p(m)) |xᵀ δ|`. For the eight
   observed groups differentiate through the log spread and the group deviations.

The calculation costs `2d + 1` extra gradients for `d` coordinates and reuses the factorization. It ignores higher
order terms and changes in posterior spread. The hierarchy illustrates the difference between a useful warning
and an accurate error estimate. The shift was 2.40 percentage points and the measured gap was 4.81.

## Comparison on the existing fits

Use one result per dataset. Include the large [baseline](README.md) and all 56 [stress cases](stress.md), counting
the smaller baseline once. Use integrated Gaussian predictions for the regressions and the 262,144-draw estimate
for the hierarchy. A failure means a gap from the saved NUTS reference of at least 0.2 percentage points in mean
probabilities or at least 1 point in the 95th percentile of interval endpoint errors.

| Warning rule | Caught out of 42 | Missed | False alarms out of 15 |
| --- | ---: | ---: | ---: |
| Original optimization or curvature checks fail | 0 | 42 | 0 |
| Reciprocal condition number below 0.01 | 1 | 41 | 5 |
| Effective fraction of Gaussian draws below 90% | 31 | 11 | 0 |
| Reweighting moves predictions by at least 0.2 points | 42 | 0 | 2 |
| Estimated shift at least 0.2 points | 42 | 0 | 2 |
| Estimated shift at least 0.16 points | 42 | 0 | 10 |

The two shift warnings on accurate fits were both on the original regression. For data seeds 3 and 11 the estimated
shifts were 0.203 and 0.205 points and the measured gaps were 0.193 and 0.189. Both differences were smaller than
the 0.032-point disagreement between pairs of reference chains at seed 3. Tightening the warning by 20% added
eight false alarms. The conditioning rule flagged every correlated dataset despite their accurate predictions.

**How reweighting works.** For each standard normal vector `z`, set `u = m + L⁻ᵀ z`. Use weights proportional to
`exp(ℓ(u) + zᵀz/2)`, subtracting the largest log weight before exponentiation. Compute the effective fraction
`(Σw)² / (n Σw²)` and the average absolute difference between weighted and unweighted predictions on the same draws.
The two thresholds for conditioning and weight concentration are exploratory choices.

Use the median of eight batches of 256 draws, with Philox seeds 3003–3010. With a single batch the reweighting rule
missed 6 of 336 checks on inaccurate fits and warned on 24 of 120 checks on accurate fits. Each fit contributes eight
batches with the same reference label. The repeated checks on a fit are not separate validation cases. A [later
comparison](reweight.md) tests the weighted predictions as answers.

**Cost and repeatability.** The shift used 13 extra gradient evaluations for each six-coefficient regression.
Reweighting required 256 target evaluations per batch and eight batches for the reported median. Across two warmed
processes the median shift check took 0.13–0.22 ms for these regressions. One batch including prediction took
3.69–42.31 ms. Machine load varied substantially. The [recorded times](screen.csv) are from the slower run and
exclude fitting. Both runs reproduced all diagnostic values. Halving the difference step changed the estimated
shift by less than 0.002 percentage points across all 57 fits.

## Check on fresh data without NUTS

Keep the 0.2-point rule fixed. Generate ten new training and test pairs for each of four settings near the cutoff,
using seeds 15–24. Compare integrated Laplace predictions with numerical integration of the full posterior.
The warning caught all 11 mean failures and cleared all 29 passing fits.

| Setting | Mean failures out of 10 | Warnings |
| --- | ---: | ---: |
| Original intercept 0.3 | 1 | 1 |
| Intercept 0 | 0 | 0 |
| Intercept −1 | 10 | 10 |
| Correlation 0.99 | 0 | 0 |

Use a product Gauss-Hermite grid in the six standard normal coordinates of the fitted Gaussian. At each node
multiply the quadrature weight by the ratio of the full target to the Gaussian, then normalize and average the
predictions. Increasing the order from five to seven per coordinate changed no predicted mean by more than
0.00012 percentage points on the new data. Both orders gave the same classifications.

This is a check of means in small regressions. The grid uses the same mode and curvature, can miss distant mass
and costs 117,649 target evaluations at order seven. It is separate from the inexpensive warning. The 40 datasets
share ten seeds across four settings. Most failures came from the same setting.

Repeat the grid calculation on seeds 3 and 11 for comparison with the saved results. In the original regression
the gaps were 0.1992 and 0.2012 points respectively. The second apparent false alarm thus crosses the threshold
when the reference changes. The earlier table keeps the original NUTS labels.

## Limits of the evidence

- **Intervals.** Every interval failure here also failed on the means. A symmetric posterior can have the wrong
  width with zero shift. Take the [globe model](../bayesian-laplace.md#a-bounded-probability) before observing any
  tosses. The exact uniform probability has a 90% interval of 5–95%. On the log odds scale the mode is zero and
  the precision is 1/2. The Gaussian gives 8.90–91.10% after transformation. Both means are 50%.
  The [paired tail check](tails.md) detects this discrepancy.
- **Other modes.** The [two-peak example](../bayesian-laplace.md#two-peaks) looks almost Gaussian near either peak.
  Local derivatives and a short sample from one peak can both miss the other.
- **Draw noise.** On the 64 saved fits with 2,000 Gaussian draws the shift flagged 43 of 44 failures. It missed one
  correlated fit with a gap of 0.214 points. Check simulation error separately when using finite draws.
- **Transfer.** Changing the priors, parameterization or prediction population can change these results. A shift
  averaged over existing groups gives no assurance about a new group's tail probability. Keep NUTS for decisions
  that depend on tails or on a small difference near the tolerance.

## Reproduction

Run from the repository root with the [benchmark environment](README.md#checks-and-reproduction). None of the
following commands samples with NUTS.

```shell
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- screen
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- quadrature
dotnet run --file docs/bayesian-laplace/Compare.cs -c Release -- audit
```

[Screen.cs](Screen.cs) prints [diagnostics](screen.csv). [Quadrature.cs](Quadrature.cs) prints the
[integration checks](quadrature.csv). The first two commands print CSV to standard output. The last command scores
the archived files against [baseline scores](scores.csv) and [stress scores](stress-scores.csv) by case and data
seed. The CSVs store probabilities on the 0–1 scale.
