# Stochastic optimizer performance

[StochasticOptimizerBenchmarks](Axiotypic.Numerics.Benchmarks/StochasticOptimizerBenchmarks.cs)
measures one warm `Step` with a precomputed gradient. Each call validates the gradient,
measures its norm, updates the optimizer history and writes all parameters. Setup creates
the states and checks a clipped Adam update analytically. Computing gradients, choosing
batches and copying state are outside the timed region.

All 16 cases measured zero managed bytes allocated per call after warm-up. Entries
are mean ± standard deviation in microseconds per update.

| Rule | 128 float | 128 double | 16,384 float | 16,384 double |
| --- | ---: | ---: | ---: | ---: |
| SGD | 0.8705 ± 0.0197 | 0.2913 ± 0.0003 | 116.16 ± 2.40 | 35.96 ± 0.31 |
| SGD with momentum | 0.8838 ± 0.0041 | 0.3546 ± 0.0099 | 121.61 ± 2.39 | 36.76 ± 4.52 |
| Adam | 4.2581 ± 0.1247 | 0.9455 ± 0.0254 | 248.69 ± 0.23 | 161.93 ± 11.68 |
| Adam clipped at 1 | 3.5897 ± 0.0070 | 1.0283 ± 0.0172 | 253.20 ± 0.65 | 176.68 ± 1.32 |

Both precisions use double precision for norms and optimizer history. The float cases
also convert gradients and parameters. Some short runs had substantial variation.
The measurements do not establish a consistent timing difference between the two Adam cases.

The state keeps two parameter buffers so it can reject a failed step without applying
a partial update. Momentum adds two velocity buffers. Adam uses two buffers each for
the first moment and root mean square. For n double parameters, the corresponding
array payloads are 16n, 32n and 48n bytes for SGD, momentum and Adam. This excludes
object headers, the block layout, the caller's gradient and any saved copies.

## Reproduce

Run from a clean checkout with the pinned SDK.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*StochasticOptimizerBenchmarks*" --job Short `
    --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/StochasticOptimizers
```

BenchmarkDotNet 0.16.0-preview.2 ran on an Intel Core Ultra 9 285H under Windows 11,
.NET 11.0.1 x64, SDK 11.0.101. Each case used one launch, three warm-ups and five
measured iterations targeting 150 ms. See the [update rules and replay examples](../Optimization.md#stochastic-gradient-updates).
