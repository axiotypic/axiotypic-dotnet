# Where the time goes in models with many groups

[Issue 1599](https://github.com/axiotypic/axiotypic-dotnet/issues/1599) asks why a growth model with 483 groups took
134–160 seconds to sample with this library and 10–14 seconds with nutpie, whose fits did not pass the checks. This
study times three models with about 1,000, 5,000 and 15,000 parameters, and says what to change.

## Answers

1. **Which operations take the time in one gradient?** In `growth` the beta-binomial likelihood takes about 90% at every
   size. The product with the basis matrix and the lookups by group take 5% or less together. nutpie's gradient is 2.2
   to 2.4 times as fast.
2. **Why is acceptance above the target?** The last 50 warm-up updates are too few and too noisy, so the final step
   comes out short. On average the right step is 1.16 times as long for `growth` and 1.06 to 1.09 times for the other
   two models at 1,000 parameters. That costs `growth` about a fifth of its steps with 970 parameters, and about a third
   with 4,990 (one fit). It costs the other models little, and the whole-curve form below nothing.
3. **How do both change with size?** The shares of the gradient hardly change. In `linear` and `items` the right step
   stays within 0.98 to 1.11 times the final one. Two other costs do grow. Each warm-up iteration of `linear` takes
   about 53 gradients with 1,006 parameters and 85 with 5,006, for the same length of warm-up. The steps per draw rise
   in all three models. In `growth` they go from 157 to 510 with 4,990 parameters.
4. **Would group means suit the model better?** No. They made `growth` far worse. They made `items` much better when
   used for the 57 items.

**The largest cause was not on the list.** In `growth`, the level `a` and the curve can trade off against each other.
That leaves a narrow ridge, and the sampler needs many short steps to move along it. We wrote the same model with the
level and the slope of the whole curve in place of `a` and `b`, and judged both forms on the same quantities. With 970
parameters:

- The steps per draw fell from 157 to 63.
- The effective sample size (ESS) per gradient after warm-up rose 3.2 times. This is the number of independent draws
  that would be as informative.
- Two of three fits passed the checks, where none had passed before. The third had one divergence, against 3 to 22 in
  the standard form.

With 4,990 parameters the steps fell from 510 to 127. Neither fit of that size passed, because of one and two
divergences. nutpie gained as well. Two of its three fits passed in each of two runs, where none had passed before.

**nutpie is still three to four times as fast for this model.** Its fits that passed took 19–30 seconds in the new form,
and ours took 81–96. We need 2.4 times as many gradients for the same number of draws, because of the steps per draw (63
against 31) and a longer warm-up.

## What to change

Each of these needs its own task.

| Change | Evidence | What to check first |
| --- | --- | --- |
| Offer the whole-curve form for approximate curves, or describe it in the guide | 3.2 times the ESS per gradient after warm-up in `growth` with 970 parameters, 4.5 times with 4,990 (one seed), and the only `growth` fits that passed | Other curves and bases, and how summaries should name the sampled values. A smaller ridge between the weights of the curve remains. |
| Start the mass from the gradient at the first point | 2.0 to 2.3 times fewer warm-up gradients at 5,000 parameters, and 1.1 to 1.5 times at 1,000 | A larger trial with a rule set in advance. One of 12 fits lost its pass. |
| Compute the beta-binomial likelihood for several rows at once | It takes 90% of the `growth` gradient | An [earlier trial](../BetaBinomialPerformance/README.md#what-changed) sped up only part of the work and was slower for larger shapes. The logs and exponentials must be included. |
| Make lookups, sums and products cheaper when the density is cheap | The `linear` gradient takes about three times as long as nutpie's | Whether to join these steps into one loop, and the cost of clearing blocks |
| Test a longer window for the final step | The right step would save 1.245 times the steps in `growth` with 970 parameters and 1.52 times with 4,990. After 200 updates the tuned step was 3% short on average, against 19% after 50. **The longer step also gave more divergences:** 21, 35 and 10 with 970 parameters, against 15, 22 and 3. | Whether sampling stays as reliable, and whether whole fits get faster once the longer window is paid for. It would save nothing in the whole-curve form, so try that first. |

**Leave these as they are.**

- **The target of 0.9.** The answers above give no reason to try other values again.
- **The kind of mass.** Fisher and low-rank mass took fewer steps, but in the standard form they gave less ESS per
  gradient. No fit with them passed there.
- **The standard normal form as the default for groups.** The guide already says when to use group means.
- **The basis product in `growth`.** It takes at most 4% of the gradient.

## One gradient

Each time is for one density and its gradient on one thread, at a position near the values that generated the data.

| Model | Parameters | Rows | Axiotypic (µs) | nutpie (µs) | Ratio | Operations that take at least 80% |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| `growth` | 970 | 1,500 | 466 | 211 | 2.2 | Beta-binomial 75%, its shapes from the log odds 17% |
| `growth` | 4,990 | 7,800 | 2,603 | 1,129 | 2.3 | Beta-binomial 73%, its shapes 17% |
| `growth` | 15,084 | 23,700 | 8,037 | 3,323 | 2.4 | Beta-binomial 72%, its shapes 17% |
| `linear` | 1,006 | 4,000 | 53 | 16 | 3.3 | Lookups by group 26%, additions 23%, products 22%, normal density 14% |
| `linear` | 5,006 | 20,000 | 252 | 87 | 2.9 | Lookups 20%, products 20%, additions 18%, normal density 15%, clearing blocks 12% |
| `linear` | 15,006 | 60,000 | 849 | 270 | 3.1 | Products 20%, lookups 20%, additions 17%, normal density 15%, clearing blocks 12% |
| `items` | 1,000 | 9,400 | 183 | 474 | 0.4 | Binomial density 67%, lookups 15% |
| `items` | 5,000 | 49,400 | 1,123 | 1,583 | 0.7 | Binomial density 68%, lookups 13% |
| `items` | 15,000 | 149,400 | 3,538 | 4,764 | 0.7 | Binomial density 68%, lookups 13% |

- **In `growth` the likelihood takes about 90%.** The product with the 24 basis columns takes 3–4%, and the lookups by
  group take 1%. Both were candidates in the issue. Neither matters here. The
  [comparison with PyMC](../PyMCComparison/README.md) also found a `growth` gradient about twice as slow as nutpie's, on
  smaller data.
- **The likelihood costs about 280 ns per row**, against about 140 ns for the whole gradient in nutpie. A sampling
  profiler puts most of that time in the corrections to the gamma function and in logs and exponentials. All of that
  code handles one row at a time.
- **In `linear` no single operation dominates.** The density is cheap, so the simple steps around it add up. From 4,096
  rows the model works in blocks. Clearing each block and adding up its copies of shared derivatives takes another 22%.
- **The shares barely change with size.** The time grows in proportion to the number of rows.

The clock itself adds about 17% to the smallest `linear` model, so its shares are less exact. It adds 3% or less
elsewhere.

## The final step

The sampler tunes its step during warm-up, so that proposals have a mean acceptance of 0.9. For each chain we found the
step that gives 0.9 with the same mass.

| Model | Parameters | Chains | Acceptance | Target step / final step, geometric mean | Range | Steps per draw | At the target step |
| --- | ---: | ---: | --- | ---: | --- | ---: | ---: |
| `growth` | 970 | 12 | 0.84–0.98 | 1.16 | 0.90–1.72 | 158 | 127 |
| `growth` | 4,990 | 4 | 0.91–0.96 | 1.20 | 1.08–1.39 | 508 | 334 |
| `linear` | 1,006 | 12 | 0.89–0.93 | 1.06 | 0.86–1.26 | 31 | 30 |
| `linear` | 5,006 | 8 | 0.89–0.94 | 1.07 | 0.92–1.16 | 31 | 31 |
| `linear` | 15,006 | 4 | 0.90–0.92 | 0.98 | 0.96–1.00 | 47 | 59 |
| `items` | 1,000 | 12 | 0.91–0.94 | 1.09 | 1.01–1.42 | 31 | 31 |
| `items` | 5,000 | 8 | 0.91–0.93 | 1.09 | 0.97–1.21 | 63 | 55 |
| `items` | 15,000 | 4 | 0.92–0.94 | 1.11 | 1.03–1.16 | 101 | 95 |

These are the standard forms with the default mass. The steps per draw come from the 100 trial transitions.
[Results.md](Results.md#every-chain) has every chain.

**Acceptance is above the target because the last tuning window is short and noisy.** Every chain spends its last 50
warm-up updates on the step alone. In these windows the log of the step has a standard deviation of about 0.4 to 1.1. A
step that is too long lowers the acceptance by more than an equally short one raises it. The mean over the window was
0.86 to 0.89, so the rule settled on a step that is too short. After warm-up, 59 of the 64 chains in this table accepted
more than 0.9.

A longer window brings the tuned step closer to the target, from one fresh search on each chain.

| Updates | `growth`, tuned step / target step | Spread of its log | `linear` | Spread | `items` | Spread |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 50 | 0.81 | 0.26 | 0.93 | 0.13 | 0.92 | 0.07 |
| 100 | 0.91 | 0.13 | 0.99 | 0.11 | 0.97 | 0.08 |
| 200 | 0.97 | 0.07 | 1.02 | 0.09 | 0.99 | 0.06 |
| 400 | 1.00 | 0.07 | 1.02 | 0.09 | 0.98 | 0.06 |

**This is a main cause only in `growth`, and only at the larger size.** The plan called it one if the right step cut the
steps per draw by at least 1.25 times.

| Model | Form | Parameters | Steps per draw, final step / target step |
| --- | --- | ---: | ---: |
| `growth` | Standard | 970 | 1.245 |
| `growth` | Standard | 4,990 | 1.52 |
| `growth` | Whole curve | 970 | 1.00 |
| `growth` | Whole curve | 4,990 | 1.00 |
| `linear` | Standard | All three | 0.80–1.05 |
| `items` | Standard | All three | 1.00–1.14 |

- **The first two rows are uncertain.** The first is so close to the limit that other seeds could fall on either side.
  The second is one fit with four chains.
- **The count can jump.** The sampler doubles its path until the path turns back, so a chain takes about 255 or about
  511 steps and little in between. One chain needed a step only 1.08 times as long to go from 509 to 251.
- **Fewer steps may cost reliability.** We sampled again at the target step in the three standard fits with 970
  parameters. Divergences rose in each, from 15 to 21, from 22 to 35 and from 3 to 10. In the trial transitions with
  4,990 parameters they rose from 3 to 8 of 400. This does not show that a longer window would cause more divergences,
  but a trial must check it. `linear` and `items` had none at either step.

## What sets the number of steps

The number of parameters is not the main reason. `growth` takes 157 steps per draw with 970 parameters. `linear` takes
31 with 1,006 parameters and 47 with 15,006.

**A narrow ridge does.** Suppose two parameters can trade off, so that the data fix their sum but not each one alone.
Each has a wide posterior. If you hold all other parameters still, it can move only a little. The step must fit the
narrow direction, and the path must cover the wide one. A long path of short steps is the result.

We compared two spreads for each parameter that all groups share. One is its posterior standard deviation. The other is
its standard deviation when all other parameters are known, from the curvature of the density at one point. The table
gives the parameter with the largest ratio.

| Model | Parameters | Parameter | Posterior | Given all others | Ratio | Steps per draw |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| `linear` | 1,006 | `a` | 0.046 | 0.016 | 2.9 | 31 |
| `linear` | 5,006 | `a` | 0.021 | 0.0071 | 3.0 | 31 |
| `linear` | 15,006 | `a` | 0.012 | 0.0041 | 2.9 | 47 |
| `items` | 1,000 | `mean` | 0.11 | 0.024 | 4.4 | 31 |
| `items` | 5,000 | `mean` | 0.10 | 0.011 | 10 | 63 |
| `items` | 15,000 | `mean` | 0.13 | 0.0061 | 21 | 101 |
| `growth` | 970 | `a` | 0.30 | 0.013 | 23 | 157 |
| `growth` | 4,990 | `a` | 0.29 | 0.0056 | 51 | 510 |
| `growth`, whole curve | 970 | `curve.z[4]` | 0.73 | 0.15 | 4.8 | 63 |
| `growth`, whole curve | 4,990 | `curve.z[4]` | 0.62 | 0.067 | 9.3 | 127 |

- **In `growth`, `a` and the curve share one job.** The curve can take up a level of its own, so the data fix the sum of
  the two and not `a` alone. The slope `b` has the same problem, with a ratio of 14 at 970 parameters. More rows fix the
  sum better, but not `a`, so the ratio and the steps grow with the data.
- **In `items`, `mean` and the 57 item effects do the same.** There are always 57 items, so the posterior of `mean`
  stays wide. More answers make everything around it narrower, and the ratio grows with the data.
- **In the whole-curve form a smaller ridge remains.** The curve is a sum of 24 waves. Over the range of the data the
  third and the fifth wave look much alike, so their weights trade off. Their correlation is 0.81 with 970 parameters
  and 0.83 with 4,990. That explains why the steps still double from 63 to 127.
- **In `linear` the number of groups grows with the data,** so the ratio stays near 3. Its steps still rise from 31 to
  47. Size alone also shortens the step. In theory, with independent parameters, it shrinks with the
      [fourth root of their number](https://arxiv.org/abs/1001.4460).

The ratio is a rough guide. It looks at one parameter at a time, so it can miss a ridge that runs through many. That
happens in the group means form of `growth` below.

## The form of the model

A model can often be written in several forms with the same posterior. The sampler moves different values in each. The
forms below give the same density for the same parameters, once the change of variables is counted.

| Model | Parameters | Form | Seeds | Passed | Steps per draw | Smallest bulk ESS | Per 1,000 gradients after warm-up |
| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: |
| `growth` | 970 | Standard normal values | 3 | 0 | 157 | 786–841 | 1.29 |
| `growth` | 970 | Group means | 3 | 0 | 90 | 8–13 | 0.03 |
| `growth` | 970 | Mixed | 3 | 0 | 143 | 9–20 | 0.02 |
| `growth` | 970 | Whole curve | 3 | 2 | 63 | 720–1,347 | 4.13 |
| `growth` | 4,990 | Standard normal values | 1 | 0 | 510 | 586 | 0.57 |
| `growth` | 4,990 | Whole curve | 2 | 0 | 127 | 503–655 | 2.26 |
| `items` | 1,000 | Standard normal values | 3 | 3 | 31 | 742–869 | 6.35 |
| `items` | 1,000 | Item means | 3 | 3 | 26 | 1,335–1,570 | 13.7 |
| `items` | 5,000 | Standard normal values | 2 | 0 | 63 | 129–135 | 1.05 |
| `items` | 5,000 | Item means | 2 | 2 | 31 | 764–786 | 12.5 |

- **Group means make `growth` much worse.** This is the form of
  [issue 1545](https://github.com/axiotypic/axiotypic-dotnet/issues/1545). The posterior of `a` is wide because of the
  curve. If each group carries its own level, all 469 levels must then move together with `a`. A mixture, with a mean
  for the level and a standard normal value for the slope, fails in the same way. With about three rows per group, the
  [guide](../../Groups.md#choose-what-the-sampler-moves) already advises against group means.
- **Group means make `items` much better,** if they are used for the 57 items and not for the pupils. Each item has
  about 165 answers or more, so its level is well known. This also follows the guide's advice.
- **The whole-curve form makes `growth` much better.** It samples the level and the slope of the whole curve in place of
  `a` and `b`. The model shifts their priors to match, so the posterior is the same. The posterior standard deviation of
  the sampled level is 0.046, against 0.30 for `a`. The checks and the ESS in the table use the original `a` and `b`,
  which we work out from each draw.

## The mass

The mass gives the sampler a scale for each parameter. By default it comes from the variance of the draws. nutpie also
uses the gradients. Its scale lies between the posterior spread and the spread given all others, so it can take longer
steps on a ridge. We tried that kind of mass here ("Fisher"), and a low-rank mass in both libraries that can also follow
a few ridges.

| Sampler | Warm-up | Seeds | Steps per draw | Smallest bulk ESS | Per 1,000 gradients after warm-up |
| --- | ---: | ---: | ---: | ---: | ---: |
| Axiotypic, default mass | 1,000 | 3 | 157 | 786–841 | 1.29 |
| Axiotypic, Fisher mass | 1,000 | 2 | 51 | 106–187 | 0.69 |
| Axiotypic, default mass | 500 | 2 | 173 | 789–1,099 | 1.35 |
| Axiotypic, low-rank mass | 500 | 2 | 43 | 145–161 | 0.90 |
| nutpie, default mass | 1,000 | 3 | 31 | 24–83 | 0.37 |
| nutpie, low-rank mass | 1,000 | 2 | 31 | 50–103 | 0.58 |

All of these fits are for `growth` with 970 parameters in the standard form and 1,000 draws, and all failed the checks.

- **Fewer steps did not mean a better fit.** nutpie takes a fifth of the steps, but each draw moves only a short way
  along the ridge. For `a` it gets about a seventh of the ESS per gradient. For the concentration and the scales, which
  are not on the ridge, it gets about 4.5 times as much.
- **Low-rank mass did not remove the ridge** in either library, with default settings. `a` still had the smallest ESS in
  every fit. In this library it gave about two thirds of the ESS per gradient of the default mass.
- **This library's low-rank mass needs a short warm-up.** It drops the correction if its last window has more than 200
  draws. Our first trial used 1,000 warm-up iterations, whose last window has 500, so its draws used no correction at
  all. With 500 iterations all eight chains used four directions. [Results.md](Results.md#low-rank-corrections) has
  both.
- **In the whole-curve form Fisher mass did not help.** It halved the steps per draw to 31 and gave about the same ESS
  per gradient after warm-up, but less once warm-up is counted. One of three fits passed, against two with the default
  mass.

## Warm-up

We added this trial after the main runs, because warm-up took 51–82% of all gradients in the main fits here, against
49–57% in nutpie.

The sampler starts with the same mass for every parameter and first changes it after 100 iterations. Until then the
narrowest parameter sets the step for all of them. The second arm starts with an inverse mass of 1 / |gradient| for each
parameter, at most 1, from the gradient at the starting point. Nothing else differs. The first arm repeats the main fits
exactly.

| Model | Parameters | Warm-up | Share of gradients in the first 100 iterations | Warm-up gradients, mass from the gradient / equal mass |
| --- | ---: | ---: | ---: | ---: |
| `linear` | 1,006 | 1,000 | 52% | 0.66 |
| `linear` | 5,006 | 500 | 77% | 0.44 |
| `items` | 1,000 | 1,000 | 37% | 0.75 |
| `items` | 5,000 | 500 | 61% | 0.49 |
| `growth` | 970 | 1,000 | 20% | 0.90 |

- **The cost grows with the data.** More rows make the population parameters narrower, while the group values keep a
  spread near 1.
- **The later stages cost the same in both arms,** and so did the steps per draw. The smallest bulk ESS was similar.
- **One fit of `items` lost its pass.** Its R-hat was 1.015 with the new mass and 1.004 without it. The other eleven
  pairs had the same result in both arms. This trial is too small to show that the change is safe.

## Whole fits

Times compare only for fits that pass the same checks. This table has every such group of fits. The times and rates
cover only the fits that passed. The rate is the smallest bulk ESS of the shared parameters per second, including
warm-up.

| Model | Parameters | Form | Sampler | Passed | Time (s) | ESS per second |
| --- | ---: | --- | --- | ---: | ---: | ---: |
| `growth` | 970 | Whole curve | nutpie | 2 of 3 | 25.8–30.3 | 19–21 |
| `growth` | 970 | Whole curve | Axiotypic | 2 of 3 | 92.5–96.1 | 7–15 |
| `growth` | 970 | Whole curve | Axiotypic, Fisher mass | 1 of 3 | 71.0 | 8 |
| `linear` | 1,006 | Standard | nutpie | 3 of 3 | 1.0–1.5 | 482–742 |
| `linear` | 1,006 | Standard | Axiotypic | 3 of 3 | 5.3–5.6 | 192–205 |
| `linear` | 5,006 | Standard, 1,000 warm-up and 2,000 draws | nutpie | 2 of 2 | 10.8–14.2 | 79–88 |
| `linear` | 5,006 | Standard, 1,000 warm-up and 2,000 draws | Axiotypic | 2 of 2 | 63.4–65.6 | 15–17 |
| `items` | 1,000 | Standard | nutpie | 2 of 3 | 19.7–20.2 | 26–29 |
| `items` | 1,000 | Standard | Axiotypic | 3 of 3 | 15.9–19.3 | 45–48 |
| `items` | 1,000 | Item means | Axiotypic | 3 of 3 | 16.5–17.1 | 78–95 |
| `items` | 5,000 | Item means | Axiotypic | 2 of 2 | 81.3–84.8 | 9 |

The three `growth` rows come from one evening. In an earlier run that day the machine was faster. The same Axiotypic
fits took 81 seconds, and two of three nutpie fits passed, in 18.9 and 20.5 seconds. nutpie does not repeat its draws
for a fixed seed, so those are other fits.

**These groups of fits had no pass.** [Results.md](Results.md#fits) gives the checks that each one failed.

- **`growth` with 970 parameters:** every fit in the standard form, with group means or in the mixed form, for both
  libraries and all kinds of mass.
- **`growth` with 4,990 parameters:** nutpie in the standard form, and Axiotypic in the standard and whole-curve forms.
- **500 draws per chain:** both libraries for `linear` with 5,006 parameters and `items` with 5,000, and Axiotypic for
  both models with about 15,000. Most of these need more draws. `linear` passed with 2,000.

## Models and data

All data are simulated from fixed seeds. [Models.cs](Models.cs) defines the models, and [models.py](models.py) defines
the same ones in PyMC.

| Name | Model | Rows | Parameters |
| --- | --- | --- | --- |
| `growth` | Beta-binomial counts out of 800, an approximate curve, and a level and a slope for each group that correlate. There are about three rows per group. | 1,500, 7,800, 23,700 | 970, 4,990, 15,084 |
| `linear` | Normal measurements, eight per group, with a level and a slope that correlate | 4,000, 20,000, 60,000 | 1,006, 5,006, 15,006 |
| `items` | Right or wrong answers, ten per pupil, from 57 items | 9,400, 49,400, 149,400 | 1,000, 5,000, 15,000 |

The **shared parameters** are the ones that no group owns, such as the population level and the concentration. The
checks apply to them alone.

## How we measured

- **One gradient.** [Profile.cs](Profile.cs) runs the library's own kernels with a clock around each one, at a position
  near the values that generated the data. Each time is the median of 15 batches of about 50 ms on one thread. The
  program stops if the density or the gradient differs from `Evaluate` in any bit. The position gives the same density
  in PyMC, to a relative error of about 10⁻¹⁴.
- **The step that meets the target.** [StepCurve.cs](StepCurve.cs) keeps the final mass of each chain and tries steps in
  ratios of 1.2 until the mean acceptance lies on both sides of 0.9. Then it interpolates. Each trial step makes 100
  transitions from draws spread over all chains, with the same starts and random numbers for every step.
- **Longer final windows.** From a fresh search, the library's own rule updates the step 400 times with the mass fixed.
  We record the smoothed step after 50, 100, 200 and 400 updates. A default warm-up makes 50.
- **Checks.** A fit passes if every parameter that all groups share meets the default limits of `CheckSampling`: no
  divergence, no trajectory at the depth limit, R-hat at most 1.01, bulk and tail effective sample size (ESS) at least
  400, and E-BFMI at least 0.3. The draws of both libraries go through the same code. In `growth` the shared parameters
  are the eight single ones and the 24 weights of the curve.
- **The same quantities in every form.** The whole-curve form samples another level and slope than `a` and `b`. For the
  checks and the ESS we turn each draw back into the original `a` and `b`. The standard form gives the same density at
  the converted draw, to a relative error of 10⁻¹⁰.
- **ESS per 1,000 gradients** uses the smallest bulk ESS of the shared parameters. The two columns divide by the
  gradients of the retained draws alone, and by all gradients including warm-up.
- **Spread given all others.** This is 1 / √(−d), where d is the second derivative of the log density for that parameter
  at the position used for the gradient times. The posterior standard deviation comes from the fit with seed 1.

The [plan](https://github.com/axiotypic/axiotypic-dotnet/issues/1599#issuecomment-8222910047) fixed the models, sizes,
seeds, measures and rules before the main runs. We added these after we saw the main results: the table of spreads, the
warm-up trial, the low-rank mass, the item means, the whole-curve form, the longer `linear` fits and the fits of
`growth` with 500 warm-up iterations and 1,000 draws. They explain the main results and suggest changes. They had no
rules set in advance.

## Limits

- **One machine.** It is a shared virtual machine with four processors (Intel Xeon at 2.1 GHz), Linux x64 and .NET SDK
  11.0.101, using the Release JIT with default settings. The library was at commit fca57c5b. We ran this library's
  `growth` fits again at commit ff2891d9 to score them on the shared parameters, and each took the same number of steps
  as before. The recorded times are from the second run. The issue used a faster desktop computer. The ratios can differ
  there.
- **Few seeds.** Each group has one to three. The data are simulated, with one dataset for each model and size.
- **Two departures from the plan.** We ran one seed of `growth` with 4,990 parameters in the standard form, not two, and
  no fit with 15,084. The larger fit would take hours and would fail its checks with so few draws. The gradient was
  timed at all three sizes.
- **Other work ran at the same time as some fits.** This affected the warm-up trial, the Fisher fits in the standard
  form and the `growth` fits with 4,990 parameters. We draw nothing from their times. The draws do not depend on the
  load.
- **Low-rank mass has settings** that we did not tune.

## Reproduce

Run from this folder with the SDK in `global.json` and [uv](https://docs.astral.sh/uv/). Python is needed only for the
nutpie fits. `<results>` is any folder outside the repository.

```shell
dotnet run --file Study.cs -c Release -- data <results>/data
dotnet run --file Study.cs -c Release -- profile <results>/gradients.jsonl
dotnet run --file Study.cs -c Release -- spread <results>/gradients.jsonl
uv run fit.py gradient <results>/data <results>/gradients.jsonl
dotnet run --file Study.cs -c Release -- fit <results>/fits.jsonl growth 1000 standard Position 1-3 1000 1000 again
uv run fit.py fit <results>/data <results>/nutpie growth 1000 standard diag 1000 1000 1 2 3
dotnet run --file Study.cs -c Release -- score <results>/fits.jsonl <results>/nutpie growth-1000-standard-diag-1000-1000-1.json
dotnet run --file Study.cs -c Release -- warmup <results>/fits.jsonl linear 5000 1-2 500 500
dotnet run --file Study.cs -c Release -- report results/gradients.jsonl results/fits.jsonl
```

`fit` takes the model, the size, the form, the kind of mass, the seeds, the warm-up and the draws. It needs at least 150
warm-up iterations and 100 draws. The last command rebuilds every table in [Results.md](Results.md) from the recorded
results.
