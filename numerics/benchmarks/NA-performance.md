# Numerics 0.6.0 NA benchmarks

The baseline used the library at `numerics/v0.5.0` with the new
[reduction benchmarks](Axiotypic.Numerics.Benchmarks/NaReductionBenchmarks.cs) added. Both runs used the same inputs and
BenchmarkDotNet settings on an Intel Core Ultra 9 285H with Windows 11, .NET SDK 11.0.101 and .NET 11.0.1 x64.

The [arithmetic loop](Axiotypic.Numerics.Benchmarks/NaIntOperatorBenchmarks.cs) sums `(value - 1) * 3` for 1,024 present
values. Each reduction reads a span of 4,096 values generated as `(i % 101) - 47`. Cases ending in `Missing` replace
the value at index 2,048 with NA. Sums use `SumChecked` with the input type as accumulator unless the name ends in
`ToDouble` or `ToDoubleMissing`. Means and sample variances return `double`.

## Results

Times are mean nanoseconds per call. Speedup divides the baseline time by the new time.
All 24 cases reported zero managed bytes allocated per call in both runs.

| Benchmark | 0.5.0 (ns) | 0.6.0 (ns) | Speedup |
| --- | ---: | ---: | ---: |
| `Int32Arithmetic` | 331.4 | 338.1 | 0.98× |
| `NaIntWithScalar` | 2542.3 | 874.9 | 2.91× |
| `NaIntWithNaInt` | 3486.5 | 1617.4 | 2.16× |
| `Int32Sum` | 944.8 | 951.2 | 0.99× |
| `NaIntSum` | 3542.3 | 1797.5 | 1.97× |
| `NaIntSumMissing` | 6004.1 | 889.8 | 6.75× |
| `Int32SumToDouble` | 1851.0 | 279.8 | 6.61× |
| `NaIntSumToDouble` | 1857.0 | 440.3 | 4.22× |
| `NaIntSumToDoubleMissing` | 1844.8 | 78.7 | 23.46× |
| `Int32Mean` | 1850.3 | 280.9 | 6.59× |
| `NaIntMean` | 2089.9 | 445.2 | 4.69× |
| `NaIntMeanMissing` | 1861.1 | 79.1 | 23.53× |
| `Int32Variance` | 3716.1 | 2134.0 | 1.74× |
| `NaIntVariance` | 3903.7 | 2295.3 | 1.70× |
| `NaIntVarianceMissing` | 1863.4 | 75.3 | 24.75× |
| `DoubleSum` | 1761.8 | 1755.0 | 1.00× |
| `NaFloatSum` | 1829.0 | 1860.7 | 0.98× |
| `NaFloatSumMissing` | 1819.5 | 941.2 | 1.93× |
| `DoubleMean` | 1788.2 | 1856.7 | 0.96× |
| `NaFloatMean` | 1803.7 | 1861.5 | 0.97× |
| `NaFloatMeanMissing` | 1771.3 | 934.2 | 1.90× |
| `DoubleVariance` | 3780.9 | 3644.4 | 1.04× |
| `NaFloatVariance` | 3777.9 | 3697.2 | 1.02× |
| `NaFloatVarianceMissing` | 1741.7 | 942.7 | 1.85× |

The integer scan can stop at the first NA for floating results. Checked integer sums must first check earlier
additions for overflow and collisions with the reserved value. For `int` inputs, widening to 64-bit vector lanes
preserves the order-independent exact sum through 2²² elements. Beyond that length, the implementation keeps
left-to-right `double` rounding.

The floating-point loop checks for NaN while accumulating. With no missing values, `NaFloat<double>` sum and
mean took about 2–3% longer in this run. With a midpoint NA the three reductions took about half as long. These
timings depend on the host, sample length and position of the first missing value. Later versions add `double` and
`NaFloat<double>` means and variances in eight running sums with SIMD. They look for NaN only when the sum is NaN.
The tables above were not measured again.

## Reproduce

Run from the repository root. For the baseline, copy `NaReductionBenchmarks.cs` into the same benchmark project in a
checkout of `numerics/v0.5.0`. Use a distinct artifacts directory for each run.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*NaIntOperatorBenchmarks*" "*NaReductionBenchmarks*" `
    --job Short --warmupCount 3 --iterationCount 7 --iterationTime 200 `
    --artifacts BenchmarkDotNet.Artifacts/after
```
