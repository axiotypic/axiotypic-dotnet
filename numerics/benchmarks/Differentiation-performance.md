# Reverse-mode differentiation performance

[DifferentiationBenchmarks](Axiotypic.Numerics.Benchmarks/DifferentiationBenchmarks.cs)
measures a dense layer with 16 inputs and eight outputs per observation. Each call computes
`Y = ReLU(XW + b)` and propagates a fixed output gradient to the inputs, weights and bias.
Setup checks every output and derivative for exact agreement on the same Philox data.
Compilation, buffer allocation, [loss evaluation](Losses-performance.md) and the
[optimizer step](Stochastic-optimizers-performance.md) are outside the measurements.

The [compiled plan](../src/Axiotypic.Numerics.AutomaticDifferentiation/README.md)
took 10–32% longer than the direct implementation on this machine. Both use the existing
matrix products. The direct implementation combines the bias, activation, derivative mask
and bias gradient in one loop. The plan handles these as separate operations and checks
values and derivatives for finiteness. The largest relative overhead occurred at four rows.

## Timings

The table gives mean ± standard deviation in microseconds per forward and reverse evaluation.
The ratio is planned time divided by direct time. All 12 cases measured zero managed bytes
allocated per call after warm-up.

| Precision | Rows | Direct (µs) | Planned (µs) | Ratio |
| --- | ---: | ---: | ---: | ---: |
| float | 4 | 0.850 ± 0.028 | 1.093 ± 0.036 | 1.29 |
| float | 128 | 17.508 ± 0.911 | 19.175 ± 0.281 | 1.10 |
| float | 512 | 64.248 ± 1.163 | 71.741 ± 0.328 | 1.12 |
| double | 4 | 0.888 ± 0.018 | 1.176 ± 0.018 | 1.32 |
| double | 128 | 16.882 ± 0.276 | 19.823 ± 0.256 | 1.17 |
| double | 512 | 66.201 ± 0.550 | 79.799 ± 1.229 | 1.21 |

For B rows the plan reserves 8B elements for the saved output, 16B + 136 for input
and parameter derivatives and 16B for two reusable temporary blocks. At 512 rows this is
20,616 elements, or 164,928 bytes in double precision. Inputs, weights, the seed and the
immutable plan are separate. Query `WorkspaceLength` for each compiled graph.

## Reproduce

Run in a clean checkout. BenchmarkDotNet searches for the project by name, including
copies under previous build artifacts.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*DifferentiationBenchmarks*" --job Short `
    --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/Differentiation
```

BenchmarkDotNet 0.16.0-preview.2 ran on an Intel Core Ultra 9 285H under Windows 11,
.NET 11.0.1 x64, SDK 11.0.101. Each case used one launch, three warm-ups and five
measurement iterations targeting 150 ms. These results cover one dense layer on one CPU.
Scalar Bayesian densities still use their specialized evaluator.
