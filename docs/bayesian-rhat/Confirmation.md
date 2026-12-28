# R-hat confirmation plan, version 2

This follow-up uses the stricter accuracy limits and fault settings requested after the [first evaluation](Protocol.md).
Its decision uses **fresh fits**. Keep the same seven diagnostic options, [lookup table](limits.csv), target laws, model
settings, accuracy measures and boundary conventions.

- A material error exceeds **0.05 target SD** for the mean, **0.15 target SD** for the 95th percentile or **0.01** for
  the probability strictly above the target 97.5th percentile. Equality passes. Keep the three flags separate.
- Recommend relaxing 1.01 only if blocking warnings decrease on accurate NUTS controls at 1,000 draws and **no
  additional inaccurate fit passes**. Count each lost detection even if another error is gained. Check all fresh fits,
  including matched controls and later prefixes. Missing evidence cannot establish qualification. Also show the original
  20% benefit and adjusted 1 percentage point risk checks as a sensitivity comparison.
- Re-score the first evaluation with the stricter cutoffs for descriptive comparisons, including the single quantities,
  correlated panels, two sizes per fault, chain counts and 0 or 50 warm-up steps. These reused draws do not enter the
  fresh decision.

## Fresh allocation

Use four chains throughout. Keep the Release JIT settings of the first study. Use Philox seed 74000000 for development
assignment and 75000000 for confirmation assignment. Increment the observation seed before each new matched set. The
22,272 confirmation fits use seeds 75000001 through 75011008. As before use separate streams for assignment and
sampling.

1. For each of shift, stuck, spread, drift, missed mode and missed tail in order, generate 1,536 independent seeds. At
   each seed pair an unchanged control with one altered case at 1,000 draws. Select the first chain or all chains with
   equal probability using the next assignment uniform. Shift by +0.5 target SD throughout, freeze at +1 SD throughout,
   double the spread about zero, drift linearly from zero to +1 SD, omit the positive component of the equal-weight
   mixture, or remove the upper 10% by rescaling uniforms. Keep the original target references.
2. For each of the independent and rotated normals and centered and noncentered funnels in order use 64 new seeds. Warm
   up for 500 steps. Check the same paths at 1,000, 2,000 and 4,000 retained draws per chain.
3. For each of 1,536 new seeds select one of the four NUTS targets using consecutive assignment uniforms and
   equal-probability quartiles. Pair 10 with 500 warm-up steps at 1,000 retained draws.

Use one altered case per seed for each family risk denominator, also for NUTS where the altered arm is 10 steps. The
simultaneous bounds from the first plan quantify uncertainty even when observed losses are zero. They cannot prove zero
population risk. Development uses two matched seeds per family and one per NUTS control target.
