# Within-orbit step refinement for NUTS

Keep this variant experimental. It reached the deep centered funnel tail on three seeds, but all four fits failed
diagnostics. It also lost two passing rotated Gaussian fits. The [measurements](#results) show how the extra work
affected effective sample sizes.

Run the comparison from the repository root with the default Release JIT settings.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Walnuts/Run.cs -c Release --
```

## Protocol and decision rule

Keep the [baseline accuracy checks](../../../../docs/bayesian-nuts/Comparison.md#acceptance-rule), the five models, four
chains, one worker, random starts, ordinary diagonal mass adaptation, step searches and dual averaging. Use target
acceptance 0.8, depth 10, the usual fixed-step energy increase limit of 1,000 and 500 warm-up transitions per chain.
Only the retained transition changes. Each chain uses its frozen step as the macro interval, a maximum energy range of
0.5 and at most 64 equal steps per interval.

Also test two independent standard normals and a linear regression with unit noise, independent standard normal priors,
predictors (−1, 0, 1) and responses (0, 1, 2). Its posterior means are 3/4 and 2/3, with variances 1/4 and 1/3. The
rotated Gaussian is the second multiscale case. Score both principal axes as well as the original coordinates. Keep the
pooled radon regression and its published posterior checks.

Prime both methods with seed 30000. Pair seeds 30001 through 30004, alternating which method goes first. Spend 300,000
gradient calls per centered funnel fit, 160,000 per rotated fit and 100,000 per other fit. Count every start, warm-up
call, failed proposal, discarded subtree and reverse evaluation. Stop after the first complete round of four draws that
reaches the budget. Retain that round and report actual cost. Exclude overshoots above 2% from efficiency claims. This
gives comparable work across methods and different draw counts. Stopping on realized cost can affect finite samples. Use
independent stationarity tests too.

Time three replays of the resulting draw count on the unwrapped model. Include initialization through retained sampling
and exclude compilation, scoring and output. Verify positions, energies, tuning and work against the counted path.
Divide minimum bulk and tail effective sample sizes (ESS) across scored quantities by all gradient calls and the median
seconds. Keep failures and their costs. Compare rates only within pairs passing every baseline check and without failed
intervals. A recovered coarse failure still costs work. It does not count as a fixed-step divergence.

For further development require both centered tail checks and all diagnostics to pass on at least three of four adaptive
seeds, preserve every passing control and avoid a median loss above 10% in either ESS rate per gradient on the other
models. Require at least three passing pairs on the rotated Gaussian. Otherwise keep the prototype experimental. This
screen cannot justify a default change.

## Transition

[WalnutsTrajectory](../../../src/Axiotypic.Bayesian/Sampling/WalnutsTrajectory.cs) implements a bounded variant of
[Bou-Rabee et al., Appendix A](https://www.jmlr.org/papers/volume27/25-1452/25-1452.pdf#page=53). It uses the two
probabilities from section 4.1 with a **dyadic successor**, a finite cap and no jitter.

- Listing 6 maps to `Search` and `Trial`. Try counts 1, 2, 4 through 64. Each trial starts from a fresh
  copy of the cached state and uses equal signed steps of size h divided by the count. Include both
  endpoints and every intermediate energy in the range. Stop a trial early on nonfinite values or
  excessive range. Check cancellation before each attempted step, including reverse checks.
- Listings 4 and 5 map to `Advance`. Given the first successful count c, draw c with probability 2/3 or
  2c with probability 1/3. At the cap take c with probability one. Reuse the successful candidate for c.
  A selected finer path must satisfy the same symmetric range condition. Search from the new endpoint
  with the opposite signed interval for the reverse critical count. The selected path itself satisfies
  the range bound in both directions in exact arithmetic, so the reverse search need go no farther.
- Equations 13 and 14 update the previous endpoint's log weight by subtracting the energy change and
  adding the log of the reverse probability divided by the forward probability for the **same count**.
  The probabilities depend on each endpoint's own critical count. Zero reverse probability gives zero
  weight to that point and every point beyond it on that side. The orbit still grows through them.
- Listings 2 and 3 map to `Turns` and `Grow`. Test both endpoint velocities against displacement in
  increasing time order. A negative dot product in any balanced subtree rejects the proposed half.
- Listing 1 maps to `Build` and `Join`. Sample in proportion to weight within the new half. Adopt the candidate with
  probability `min(1, new weight / old weight)` using sums over each half. Check the full orbit for a turn after
  selection. Each active subtree needs only its two ends, one draw and the log of its total weight.

An unsuccessful search at the cap, failed random finer path or failed reverse search discards the proposed half, ends
expansion and keeps the previous selection. The three reasons have separate counts. Substituting a previously successful
coarse endpoint would change its proposal probability. A recoverable rejection is a failed trial inside a successful
search. `Microsteps` includes retries and reverse work. `ReverseSteps` is a subset. A step can fail before target
evaluation, so a separate target wrapper counts actual gradient calls. Trial counters stay separate from public NUTS
diagnostics.

### Checks on selection

For a standard normal starting at position −1/2 with momentum 1, interval 1.5 and energy range limit 0.2, the first
successful count is two. Its endpoint needs only one step in reverse. With cap four, the forward and reverse
probabilities for two steps are 2/3 and 1/3. This halves the energy-only weight. The four-step endpoint has no reverse
support. The tests enumerate both directions, the cap case and a three-interval orbit with cumulative probability ratios
1/2, 1/2 and 1/4. Temporarily omitting the finite log ratio failed all four corresponding test cases. The tests also
exercise a rejected subtree, a failed finer choice, cancellation, independent Gaussian stationarity and replay on one
and four workers.

## Results

The [56 fit records](results.jsonl) include each seed's warm-up warnings, tuning, calls, trial counts, three timings,
accuracy, diagnostics and failures. SDK 11.0.101 ran on .NET 11.0.1, Windows x64, 32 logical processors. All fits
finished within 0.29% of budget. The two methods matched on starts, warm-up costs, warnings, final step and diagonal for
all 112 chain pairs. A second process reproduced the numerical results and work counts. Timings are from the run with
separate counts for all three interval failure reasons.

### Centered funnel

The expected frequencies below −3 and −6 are 15.87% and 2.28%. Fixed steps yielded 730 and zero such draws out of
37,064. Refinement yielded 1,059 and 168 out of 10,188. The pooled deep tail frequency of 1.65% hides the variation
between seeds. Each fit missed at least one tail check and failed R-hat, both ESS checks and the energy diagnostic.

Draws are per chain. Calls and milliseconds cover the full fit. The last column counts retained divergences for NUTS and
failed intervals for WALNUTS. These have different meanings.

| Seed | Method | Draws | Calls | ms | Below −3 | Below −6 | Bulk ESS | Tail ESS | Stops |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 30001 | NUTS | 1,642 | 300,077 | 260.7 | 1.40% | 0% | 10.6 | 11.6 | 36 |
| 30001 | WALNUTS | 804 | 300,052 | 252.5 | 8.43% | 0.65% | 9.2 | 82.9 | 27 |
| 30002 | NUTS | 2,486 | 300,035 | 264.5 | 1.15% | 0% | 15.6 | 21.5 | 26 |
| 30002 | WALNUTS | 220 | 300,721 | 255.5 | 0.68% | 0% | 10.5 | 28.4 | 1 |
| 30003 | NUTS | 2,941 | 300,043 | 266.2 | 0% | 0% | 160.1 | 116.9 | 41 |
| 30003 | WALNUTS | 921 | 300,628 | 248.0 | 11.56% | 1.49% | 9.2 | 36.6 | 27 |
| 30004 | NUTS | 2,197 | 300,843 | 262.9 | 5.96% | 0% | 17.3 | 50.9 | 30 |
| 30004 | WALNUTS | 602 | 300,072 | 254.4 | 14.78% | 3.82% | 7.5 | 13.8 | 10 |

Each method had 210 warm-up divergences and six warm-up depth hits. Retained depth hits totaled 24 with fixed steps and
four with refinement. Of 54,322 rejected adaptive trials, 43 searches reached the cap without a valid path and 22
randomly selected finer paths failed the range check. No reverse search failed. No other model had failed intervals,
retained divergences or retained depth hits.

### Efficiency at matched cost

The first two columns give passing seeds out of four. The next two give median fit times across all seeds in
milliseconds. The last four give median WALNUTS / NUTS ratios of minimum ESS rates for jointly passing seeds. A ratio
above one favors WALNUTS. There were no jointly passing centered fits.

| Model | NUTS | WALNUTS | NUTS ms | WALNUTS ms | Bulk/call | Tail/call | Bulk/s | Tail/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Centered | 0 | 0 | 263.7 | 253.5 | — | — | — | — |
| Noncentered | 4 | 4 | 93.3 | 86.2 | 0.168 | 0.324 | 0.182 | 0.357 |
| Independent | 4 | 4 | 80.0 | 73.1 | 0.178 | 0.246 | 0.194 | 0.268 |
| Rotated | 4 | 2 | 85.7 | 81.7 | 0.443 | 0.555 | 0.462 | 0.579 |
| Standard | 4 | 4 | 80.0 | 72.9 | 0.326 | 0.316 | 0.356 | 0.355 |
| Linear regression | 4 | 4 | 147.6 | 141.7 | 0.309 | 0.317 | 0.319 | 0.326 |
| Pooled radon | 4 | 4 | 819.8 | 804.3 | 0.260 | 0.293 | 0.265 | 0.301 |

Both methods passed every noncentered fit. The two tail frequencies were 15.54% and 2.25% with fixed steps and 16.15%
and 2.30% with refinement. On the rotated model the adaptive fits failed R-hat and bulk and tail ESS for both
coordinates and the wide axis on seeds 30002 and 30003. Their minimum tail ESS values were 287 and 319, below 400. The
narrow axis passed. The radon fits recorded 21 nonfinite calls per method, all during warm-up.

Across all adaptive fits 1,209,883 of 3,206,114 attempted sampling steps (37.7%) went to reverse checks. All attempted
sampling steps reached a gradient evaluation. Of 1,040,249 reverse checks, 14,052 had unequal positive probabilities and
5,153 gave zero weight. The extra steps reduced draws per chain and every median ESS rate in the table. The result
applies to this bounded implementation, including explicit reverse searches and the fixed-step warm-up. It does not
compare alternative thresholds or macro grids.

## Decision and replay requirements

Stop here for this variant. It missed the centered checks, lost two passing controls and cost more per effective draw
even on well-scaled targets. Prefer the noncentered parameterization when available. A separate study could test cheaper
reverse checks using the symmetry argument in Appendix B. It would need fresh seeds, the same path checks and new cost
measurements.

A public design would need its own versioned transition identifier, mass and step settings, range rule, cap, probability
law, turn rule, failure policy, start attempts, stream scheme, seed, chain index and random draw order. Retain the
warm-up endpoint or enough information to reproduce it. To audit a draw, record directions, chosen and reverse critical
counts, actual subdivisions, log weight changes, selected index, stop reason, energy, retries and target calls split by
direction. Distinguish zero reverse support, discarded subtrees, exhausted searches, failed finer paths and nonfinite
proposals. Existing saved NUTS records cannot describe these choices.
