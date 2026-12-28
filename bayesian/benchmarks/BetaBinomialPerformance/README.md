# Beta-binomial gradients with small shapes

[Measure.cs](Measure.cs) times one log density and gradient for the 1,200 rows and 680 trials per row in
[issue #439](https://github.com/axiotypic/axiotypic-dotnet/issues/439). With both shapes at 0.5 the target was at least
twice as fast. No beta-binomial row could take more than 10% longer.

## Time per evaluation

Times are in microseconds. Each pair gives the time at `2fbad585` and the time with the new gamma corrections.
The speedup column applies to the beta-binomial model.

| α + β | α = β | Beta-binomial | Speedup | Beta likelihood | Beta prior | Log gamma |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 0.5 | 587.92 → 154.35 | 3.81× | 513.44 → 99.62 | 541.25 → 137.04 | 151.07 → 19.95 |
| 4 | 2 | 491.41 → 149.96 | 3.28× | 419.42 → 99.79 | 447.77 → 137.06 | 126.59 → 19.45 |
| 10 | 5 | 341.50 → 150.60 | 2.27× | 270.45 → 100.27 | 297.00 → 136.69 | 92.27 → 19.56 |
| 33 | 16.5 | 157.64 → 127.40 | 1.24× | 91.33 → 75.99 | 126.07 → 110.73 | 13.64 → 12.27 |
| 100 | 50 | 158.56 → 128.42 | 1.23× | 91.57 → 76.19 | 125.93 → 110.79 | 13.68 → 12.28 |

All five beta-binomial evaluations were faster. Log densities were identical across the two builds for all 20 cases.
The largest relative difference in a gradient norm was below 4 × 10⁻¹⁶.

## What changed

The likelihood needs small differences that can lose digits if computed from rounded values of log gamma and its
derivative. The new polynomials approximate the corrections directly. Multiplying by the argument keeps the fitted
values small. For arguments below 0.5 a single recurrence step brings them into range. From 12 up, the code uses the
existing asymptotic series. The two digamma corrections differ only in the sign of the leading term once the argument
reaches 0.5.

[The coefficient generator](../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/coefficients.py) fits the
polynomials at 50 digits. [The tests](../../../numerics/test/Axiotypic.Numerics.Tests/LogGammaTests.cs) compare the
corrections with 80-digit reference values on both sides of each boundary.

A four-row SIMD experiment evaluated the shape corrections together when both shapes and their sum were in the fitted
interval. In one comparison it reduced the time at concentration 1 from 149 to 118 µs. At 33 and 100 its scalar
fallback took 158 and 152 µs, compared with 127 and 128 µs without the extra path. The implementation keeps the
scalar calculation shared by all four models.

## Reproduce

Run from the repository root with the SDK in `global.json`. For the baseline, copy `Measure.cs` to the same relative path
in a checkout of `2fbad585`.

```shell
dotnet run --file bayesian/benchmarks/BetaBinomialPerformance/Measure.cs -c Release --
```

The machine ran Windows x64 on an Intel Core i9-14900K with .NET SDK 11.0.101. Each Release JIT process used logical
processor 12 at above-normal priority. Tiered compilation, dynamic PGO and ReadyToRun kept their defaults. Other jobs
were running, so absolute times can vary.

For each model, the program warms up for at least three seconds at the first concentration and 1,000 evaluations at
each later concentration. It reports the median of seven batches of 1,000 evaluations, excluding compilation and
startup. The table takes the median of three runs per build, alternating which build ran first.

The three beta models use a separate logit per row, all set to zero, and one shared concentration. The beta likelihood
uses the fraction of successes with half a success and half a failure added. The beta prior adds one parameter per row
with log odds zero. The last column sums `Functions.LogGamma` over 1,200 free parameters, each set to half the
concentration.
