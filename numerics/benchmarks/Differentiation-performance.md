# Reverse-mode differentiation performance

[DifferentiationBenchmarks](Axiotypic.Numerics.Benchmarks/DifferentiationBenchmarks.cs) measures a dense layer
with 16 inputs and eight outputs per observation. Each call computes `Y = ReLU(XW + b)` and propagates a fixed
output gradient to the inputs, weights and bias. Setup checks every output and derivative for exact agreement
on the same Philox data. Compilation, buffer allocation, [loss evaluation](Losses-performance.md) and the
[optimizer step](Stochastic-optimizers-performance.md) are outside the measurements.

On the virtual machine described below, the
[compiled plan](../src/Axiotypic.Numerics.AutomaticDifferentiation/README.md) took 1–14% longer than the direct
implementation at 128 and 512 rows, and 17–29% longer at four rows. Both use the existing matrix products. The direct
implementation combines the bias, activation, derivative mask and bias gradient in one scalar loop. The plan handles
these as separate vectorized operations and checks values and derivatives for finiteness.

## Timings

The table comes from the Windows computer described below and predates the vectorized elementwise operations
and ReLU gradient. The current plan was compared with the direct implementation on a shared virtual machine, in
four runs of 300 alternating rounds. There the earlier plan gave the ratios in the table to within 0.06, and the
current plan gave 1.17–1.29 at four rows and 1.01–1.14 at 128 and 512 rows. Separate benchmark runs on that machine
varied too much to replace the table.

The table gives mean ± standard deviation in microseconds per forward and reverse evaluation. The ratio is planned time
divided by direct time. All 12 cases measured zero managed bytes allocated per call after warm-up.

| Precision | Rows | Direct (µs) | Planned (µs) | Ratio |
| --- | ---: | ---: | ---: | ---: |
| float | 4 | 0.850 ± 0.028 | 1.093 ± 0.036 | 1.29 |
| float | 128 | 17.508 ± 0.911 | 19.175 ± 0.281 | 1.10 |
| float | 512 | 64.248 ± 1.163 | 71.741 ± 0.328 | 1.12 |
| double | 4 | 0.888 ± 0.018 | 1.176 ± 0.018 | 1.32 |
| double | 128 | 16.882 ± 0.276 | 19.823 ± 0.256 | 1.17 |
| double | 512 | 66.201 ± 0.550 | 79.799 ± 1.229 | 1.21 |

For B rows the plan reserves 8B elements for the saved output, 16B + 136 for input and parameter derivatives and 16B
for two reusable temporary blocks. At 512 rows this is 20,616 elements, or 164,928 bytes in double precision. Inputs,
weights, the seed and the immutable plan are separate. Query `WorkspaceLength` for each compiled graph.

## Elementwise operations

[BroadcastBenchmarks](Axiotypic.Numerics.Benchmarks/BroadcastBenchmarks.cs) multiplies a matrix of 128 rows by a row or
a column that repeats, and differentiates both operands. Rows with fewer than four columns use a scalar loop, because
the calls to `TensorPrimitives` cost more than they save. The table compares the current plan with the earlier code,
which was scalar for every width, in alternating rounds on the same virtual machine. Each of the four cases, a row or a
column in either precision, has the median ratio of five runs. The table gives the lowest and highest of these. A single
run differed from its median by up to 0.25.

| Columns | Current time / earlier time |
| ---: | ---: |
| 2 | 0.95–1.12 |
| 4 | 0.71–0.99 |
| 8 | 0.39–0.66 |
| 32 | 0.20–0.40 |

## Reproduce

Run in a clean checkout. BenchmarkDotNet searches for the project by name, including
copies under previous build artifacts.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*DifferentiationBenchmarks*" "*BroadcastBenchmarks*" --job Short `
    --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/Differentiation
```

This measures the current plan and the direct implementation, but not the earlier plan. The earlier plan is the library
at commit `00af71e`. To measure it, copy `BroadcastBenchmarks.cs` into the same benchmark project in a checkout of that
commit. Then run the same command with a distinct artifacts directory.

The alternating rounds came from a separate program, which is not in this repository. It loaded both versions into one
process and ran them in turn. The command runs one version at a time, so expect its ratios to vary more.

For the table under Timings, BenchmarkDotNet 0.16.0-preview.2 ran on an Intel Core Ultra 9 285H under Windows 11, .NET
11.0.1 x64, SDK 11.0.101. Each case used one launch, three warm-ups and five measurement iterations targeting 150 ms.
The virtual machine ran Linux on a 2.1 GHz Intel Xeon with AVX-512 and the same runtime.

Scalar Bayesian densities still use their specialized evaluator.
