# Beta-binomial gradients

[Measure.cs](Measure.cs) times one log density and gradient for the 1,200 rows and 680 trials per row in
[issue #439](https://github.com/axiotypic/axiotypic-dotnet/issues/439). Two changes have made them faster:

- [Several rows at once](#several-rows-at-once), for
  [issue #1822](https://github.com/axiotypic/axiotypic-dotnet/issues/1822).
- [New gamma corrections](#new-gamma-corrections) for small shapes, for issue #439.

## Several rows at once

A processor can apply one instruction to several numbers together: four `double` values with AVX2 on x64, and two on
Arm64. The likelihood now works on that many rows at a time. We set two goals before the work:

- The gradient of the [`growth` model](../ManyGroups/README.md) is at least 1.5 times as fast at all three sizes.
- No beta-binomial, beta likelihood or beta prior row below takes more than 10% longer.

Both were met on x64. Times in microseconds come before and after the change, on the same machine.

**The `growth` model.** The `profile` command of that study gives these times. Each is the median of three runs.

| Rows | Parameters | Gradient | Speedup | Beta-binomial | Its shapes from the log odds |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1,500 | 970 | 441 → 178 | 2.5× | 329 → 108 | 75 → 28 |
| 7,800 | 4,990 | 2,462 → 956 | 2.6× | 1,805 → 563 | 409 → 151 |
| 23,700 | 15,084 | 7,594 → 2,883 | 2.6× | 5,521 → 1,744 | 1,279 → 463 |

The slowest run after the change was still 1.6 times as fast as the fastest run before it.

**This benchmark.** Each time is the median of twelve runs.

| α + β | α = β | Beta-binomial | Speedup | Beta likelihood | Beta prior | Log gamma |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 0.5 | 257 → 91 | 2.8× | 169 → 168 | 248 → 249 | 37 → 39 |
| 4 | 2 | 261 → 91 | 2.9× | 166 → 171 | 250 → 252 | 38 → 38 |
| 10 | 5 | 261 → 92 | 2.8× | 172 → 170 | 252 → 250 | 38 → 38 |
| 33 | 16.5 | 218 → 78 | 2.8× | 124 → 125 | 195 → 196 | 21 → 21 |
| 100 | 50 | 221 → 77 | 2.9× | 124 → 125 | 196 → 201 | 21 → 21 |

No median of a beta row is more than 3% slower. These beta likelihoods and priors multiply the mean by the
concentration, so none of the new code reaches them. They only check that nothing else became slower.

**Beta models that use the new code.** `Beta.FromMeanAndConcentration` with a logistic mean converts log odds straight
to shapes. This conversion now takes several rows at once, but the beta density itself does not. The gain is therefore
small, from 8% to 15%.

| α + β | Beta likelihood | Less time | Beta prior | Less time |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 204 → 188 | 8% | 283 → 261 | 8% |
| 4 | 208 → 190 | 9% | 288 → 262 | 9% |
| 10 | 210 → 192 | 9% | 288 → 260 | 10% |
| 33 | 160 → 142 | 11% | 235 → 212 | 10% |
| 100 | 161 → 142 | 12% | 238 → 202 | 15% |

Log densities and gradient norms were identical across the two builds for all 30 cases.

The machine switches between two speeds about 1.35 times apart, so a few runs can mislead. In an earlier set of three,
log gamma looked up to 23% slower, although its code is the same. That is why we ran each build twelve times.

**Other processors.** The [benchmark workflow](../PyMCComparison/README.md#run-it-on-the-github-runners) compared the
two versions on GitHub's runners, each on one machine. It timed the `growth` model of that comparison, which is another
one: 300 rows and a curve of 28 waves. Each ratio is the median over nine pairs of processes.

| Processor | System | Rows at once | New time divided by old | Speedup |
| --- | --- | ---: | ---: | ---: |
| AMD EPYC 7763 | Linux x64 | 4 | 0.40 (0.39 to 0.41) | 2.5× |
| Apple M1 | macOS Arm64 | 2 | 0.48 (0.45 to 0.49) | 2.1× |
| Microsoft Cobalt 200 | Windows Arm64 | 2 | 0.67 (0.67 to 0.68) | 1.5× |
| Arm Neoverse-N2 | Linux Arm64 | 2 | 0.73 (0.72 to 0.73) | 1.4× |

With two rows at once the gain is smaller. We did not time the larger `growth` model of this page on Arm64. A
[review](https://github.com/axiotypic/axiotypic-dotnet/pull/2289#pullrequestreview-6582837059) of an earlier version
did, on an Apple M3 Max with other work running. The gradient was 1.6, 1.9 and 2.0 times as fast at the three sizes.

### What changed

- **Every formula in one pass.** The corrections to the gamma function use one formula below 0.5, another from 0.5 to
  12 and a third above 12. Rows in one group can need different ones. The code calculates each formula that any of the
  rows needs, and then picks the right result for each row.
- **Logarithms and exponentials too.** Each density needs several logarithms. One short polynomial gives both `ln(1 + x)`
  and the small difference `x - ln(1 + x)`, which would lose its digits if it came from a rounded logarithm.
- **Fewer logarithms.** Six of them have the same weight. Their sum is the logarithm of one ratio, and the code already
  has most of its parts.
- **Rows outside the range.** A shape below 10⁻¹⁰⁰ or above 10¹⁰⁰ still goes through the code for one row. So does a
  shape that rejects the position.

A row gives the same bits wherever it is and whatever is beside it. So the number of workers does not change a result. If
rows share a shape, their derivatives are added in row order, as before.

An earlier trial took four rows at once only for the corrections, and only when both shapes and their sum were from 0.5
to 12. At concentration 1 it reduced the time from 149 to 118 µs. At 33 and 100 it fell back to one row at a time and
took 158 and 152 µs, compared with 127 and 128 µs without it. The logarithms and exponentials were not part of it.

### Where it does not help

- **Beta likelihoods and priors** gain little or nothing, because their densities still take one row at a time.
- **A model with one row** became slower. A vector does the work of four rows even if only one is there. We timed a model
  with separate log odds for each row, one shared concentration and 100 trials per row on the same x64 machine. Its
  gradient took 0.63 µs before and 0.84 µs after with one row, and 0.87 and 0.88 µs with two. With three rows it is
  faster, at 1.08 and 0.94 µs. These are medians of five runs. We did not time such small models on Arm64, and the
  program is not in the repository.
- **Processors without AVX2 and fused multiply-add** use the code for one row, because there each lane would need a
  function call. The same holds for a Native AOT build with default settings, which cannot assume these instructions.
  Name a newer instruction set to get them. With `-p:IlcInstructionSet=native` the beta-binomial rows were about four
  times as fast as before. We made only a few runs of these builds.

### Accuracy

- **Reference values.** [The tests](../../test/Axiotypic.Statistics.Bayesian.Tests/BetaKernelsTests.cs) compare every
  density and derivative with values from 700 digits. The cases lie on both sides of each change of formula and include
  shapes from 10⁻³⁰⁵ to 10³⁰⁵. They cover every number of rows from 1 to 9 with four lanes, in every place and beside
  other ranges. The tolerances of the density are those of the earlier tests.
- **Old against new.** We compared both builds at 7,200 positions of `growth`, from close to the typical one to far
  outside the posterior. The densities differ by about 4 × 10⁻¹⁶ of their size at most, and both builds reject the
  same positions.
- **Whole fits.** We fitted `growth` with 970 parameters before and after: three seeds in the whole-curve form and two in
  the standard form, each with four chains, 1,000 warm-up iterations and 1,000 draws. For every parameter and seed, the
  posterior means agree within 3.7 standard errors of their difference. The limit, set in advance, was five. With the
  seeds of one form together, the largest value is 4.4.

The same seed gives other draws after the change, because the last digits differ. The number of divergences changed too:
from 1 to 8 over the three whole-curve fits, and from 37 to 21 over the two standard fits. The two densities agree so
closely that we take both changes as chance. The programs for these last two checks are not in the repository.

## New gamma corrections

Each pair gives the time at `2fbad585` and the time with the new corrections, in microseconds. The speedup column
applies to the beta-binomial model. With both shapes at 0.5 the target was at least twice as fast. No beta-binomial row
could take more than 10% longer.

| α + β | α = β | Beta-binomial | Speedup | Beta likelihood | Beta prior | Log gamma |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 0.5 | 587.92 → 154.35 | 3.81× | 513.44 → 99.62 | 541.25 → 137.04 | 151.07 → 19.95 |
| 4 | 2 | 491.41 → 149.96 | 3.28× | 419.42 → 99.79 | 447.77 → 137.06 | 126.59 → 19.45 |
| 10 | 5 | 341.50 → 150.60 | 2.27× | 270.45 → 100.27 | 297.00 → 136.69 | 92.27 → 19.56 |
| 33 | 16.5 | 157.64 → 127.40 | 1.24× | 91.33 → 75.99 | 126.07 → 110.73 | 13.64 → 12.27 |
| 100 | 50 | 158.56 → 128.42 | 1.23× | 91.57 → 76.19 | 125.93 → 110.79 | 13.68 → 12.28 |

All five beta-binomial evaluations were faster. Log densities were identical across the two builds for all 20 cases.
The largest relative difference in a gradient norm was below 4 × 10⁻¹⁶.

The likelihood needs small differences that can lose digits if computed from rounded values of log gamma and its
derivative. The new polynomials approximate the corrections directly. Multiplying by the argument keeps the fitted
values small. For arguments below 0.5 a single recurrence step brings them into range. From 12 up, the code uses the
existing asymptotic series. The two digamma corrections differ only in the sign of the leading term once the argument
reaches 0.5.

[The coefficient generator](../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/coefficients.py) fits the
polynomials at 50 digits. [The tests](../../../numerics/test/Axiotypic.Numerics.Tests/LogGammaTests.cs) compare the
corrections with 80-digit reference values on both sides of each boundary.

These times come from a Windows x64 machine with an Intel Core i9-14900K and .NET SDK 11.0.101. Each process used
logical processor 12 at above-normal priority. Other jobs were running, so absolute times can vary.

## Reproduce

Run from the repository root with the SDK in `global.json`. For a baseline, copy `Measure.cs` to the same relative path
in a checkout of `2fbad585` for the gamma corrections, or of `6c688945` for several rows at once.

```shell
dotnet run --file bayesian/benchmarks/BetaBinomialPerformance/Measure.cs -c Release --
```

The machine for several rows at once was a shared virtual machine with four processors (Intel Xeon at 2.1 GHz with
AVX2 and AVX-512), Linux x64 and .NET SDK 11.0.101. Nothing else ran at the time. For the `growth` times, run the
[`profile` command](../ManyGroups/README.md#reproduce). At `6c688945` it stops with an exception. Take `Profile.cs` from
a later version.

For each model, the program warms up for at least three seconds at the first concentration and 1,000 evaluations at
each later concentration. It reports the median of seven batches of 1,000 evaluations, excluding compilation and
startup. The tables take the median of three runs per build, alternating which build ran first. Tiered compilation,
dynamic PGO and ReadyToRun kept their defaults.

The three beta models use a separate logit per row, all set to zero, and one shared concentration. The beta likelihood
uses the fraction of successes with half a success and half a failure added. The beta prior adds one parameter per row
with log odds zero. The last column sums `Functions.LogGamma` over 1,200 free parameters, each set to half the
concentration.
