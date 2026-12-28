# Non-stiff ODE solver benchmarks

[OdeBenchmarks](Axiotypic.Numerics.Benchmarks/OdeBenchmarks.cs) measures five methods on the interval [0, 8]. Fixed
methods take 256 steps of length 1/32. RK23 and RK45 select the first step automatically with relative tolerance
1e-7 and absolute tolerance 1e-10. The methods do different amounts of work and achieve different accuracies.
Compare the error and time together.

## Solving without retaining the trajectory

The entries are mean ± standard deviation in microseconds per solve. The scalar solves y′ = −y/2 from 1. The oscillator
solves x′ = v, v′ = −x from (1, 0). The larger system repeats that pair 64 times in one state.

| Method | Scalar decay | Oscillator | 128 components |
| --- | ---: | ---: | ---: |
| Euler | 1.518 ± 0.013 | 1.984 ± 0.022 | 44.978 ± 0.619 |
| Midpoint | 2.450 ± 0.004 | 3.237 ± 0.028 | 87.529 ± 1.650 |
| RK4 | 5.618 ± 0.004 | 5.552 ± 0.049 | 157.879 ± 0.437 |
| RK23 | 15.065 ± 0.011 | 46.664 ± 0.137 | 644.104 ± 3.040 |
| RK45 | 2.553 ± 0.028 | 6.245 ± 0.001 | 115.465 ± 0.252 |

For RK4, RK23 and RK45, systems of 16 or more components can combine stage derivatives with SIMD and fused multiply–add
when the processor supports them. Smaller systems combine those stages in the scalar loop.

All five methods allocated 344 B for scalar decay, 280 B for the oscillator and 2,296 B for the larger system per call
after warm-up. The result owns snapshots of the initial and final state. Small systems use stack workspace. Larger
systems rent a reusable array, so cold calls may allocate more.

### Accuracy and work

The following diagnostics come from the same problems and options. Decay error is the absolute difference from exp(−4).
Oscillator error is the larger absolute component error relative to the exact values cos(8) and −sin(8). Calls count
derivative evaluations, including the adaptive initial probe and rejected steps.

| Method | Decay calls | Decay error | Oscillator accepted | Rejected | Calls | Oscillator error |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Euler | 256 | 5.69e-4 | 256 | 0 | 256 | 1.32e-1 |
| Midpoint | 512 | 3.02e-6 | 256 | 0 | 512 | 1.29e-3 |
| RK4 | 1,024 | 3.69e-11 | 256 | 0 | 1,024 | 6.31e-8 |
| RK23 | 791 | 1.11e-8 | 756 | 15 | 2,315 | 6.49e-7 |
| RK45 | 176 | 1.74e-9 | 65 | 8 | 440 | 1.01e-7 |

For the two-component oscillator RK45 needed fewer derivative calls than RK4. At this fixed step size RK4 took less time
and achieved a smaller endpoint error. The relative cost will vary with the derivative function and accuracy required.

## Dense output and events

These timings and allocations predate the use of blocks for dense history and the reuse of event endpoint values.
Each column is a separate benchmark. Dense solve retains all accepted steps. The events solve records three
nonterminal position zeros without retaining the trajectory. The final column measures a batch of 256 queries against
an existing dense solution, at the midpoints of the fixed grid. Setup checks the solutions, crossing times and
sample values against analytical values.

| Method | Dense solve (µs) | Dense allocation (B) | Events solve (µs) | 256 queries (µs) |
| --- | ---: | ---: | ---: | ---: |
| Euler | 6.215 ± 0.248 | 37,232 | 5.450 ± 0.037 | 3.129 ± 0.023 |
| Midpoint | 7.866 ± 0.229 | 37,232 | 6.360 ± 0.027 | 3.084 ± 0.004 |
| RK4 | 10.475 ± 0.005 | 37,232 | 9.265 ± 0.052 | 3.037 ± 0.003 |
| RK23 | 94.012 ± 0.445 | 99,832 | 49.883 ± 0.075 | 3.520 ± 0.019 |
| RK45 | 7.799 ± 0.035 | 10,448 | 8.254 ± 0.016 | 2.663 ± 0.009 |

Dense output stores the state, four polynomial coefficients and a time multiplier per component for each accepted step,
48 bytes per component plus 16 bytes per step for the step length and endpoint time, before storage overhead.
The multiplier lets the solver preserve tiny slopes when computing the polynomial.

All methods allocated 1,440 B per solve with events. Batch evaluation into a caller-supplied destination measured zero
managed bytes and made no further derivative calls. Set `DenseOutput = false` when only the final state and event records
are needed.

## Reproduce

Run in a clean checkout from the repository root. BenchmarkDotNet locates the project by name, so an extracted baseline
containing a second copy of the project under `artifacts` can interfere with discovery.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*OdeBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --affinity 12288 --artifacts BenchmarkDotNet.Artifacts/Ode
```

BenchmarkDotNet 0.16.0-preview.2 ran 30 cases on Windows 11, Intel Core Ultra 9 285H, .NET 11.0.1 x64 and SDK 11.0.101.
Each case used one process launch on two performance cores, which `--affinity 12288` selects on that processor. Leave
that option out on another. Each case had three warm-ups and five measured iterations targeting 150 ms each. The
allocation figures come from a separate run on Linux x64. These short local runs are indicative. The standard deviations
describe variation within a single launch. Timings can vary more between launches, particularly for the 128-component
system. See the [solver guide](../Differential-equations.md) for method selection, event handling and numerical checks.
