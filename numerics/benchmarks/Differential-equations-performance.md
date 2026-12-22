# Non-stiff ODE solver benchmarks

[OdeBenchmarks](Axiotypic.Numerics.Benchmarks/OdeBenchmarks.cs) measures five
methods on the interval [0, 8]. Fixed methods take 256 steps of length 1/32.
RK23 and RK45 select the first step automatically with relative tolerance
1e-7 and absolute tolerance 1e-10. The methods do different amounts of work
and achieve different accuracies. Compare the error and time together.

## Solving without retaining the trajectory

The entries are mean ± standard deviation in microseconds per solve.
The scalar solves y′ = −y/2 from 1. The oscillator solves x′ = v, v′ = −x
from (1, 0). The larger system repeats that pair 64 times in one state.

| Method | Scalar decay | Oscillator | 128 components |
| --- | ---: | ---: | ---: |
| Euler | 1.607 ± 0.018 | 2.309 ± 0.021 | 40.695 ± 0.137 |
| Midpoint | 2.508 ± 0.006 | 3.635 ± 0.064 | 76.594 ± 0.100 |
| RK4 | 6.044 ± 0.039 | 6.686 ± 0.048 | 179.135 ± 1.201 |
| RK23 | 16.380 ± 0.128 | 55.368 ± 0.253 | 900.754 ± 7.625 |
| RK45 | 2.971 ± 0.004 | 7.551 ± 0.026 | 164.912 ± 0.705 |

All five methods allocated 344 B for scalar decay, 280 B for the oscillator
and 2,296 B for the larger system per call after warm-up. The result owns
snapshots of the initial and final state. Small systems use stack workspace.
Larger systems rent a reusable array, so cold calls may allocate more.

### Accuracy and work

The following diagnostics come from the same problems and options. Decay
error is the absolute difference from exp(−4). Oscillator error is the larger
absolute component error relative to the exact values cos(8) and −sin(8).
Calls count derivative evaluations, including the adaptive initial probe and
rejected steps.

| Method | Decay calls | Decay error | Oscillator accepted | Rejected | Calls | Oscillator error |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Euler | 256 | 5.69e-4 | 256 | 0 | 256 | 1.32e-1 |
| Midpoint | 512 | 3.02e-6 | 256 | 0 | 512 | 1.29e-3 |
| RK4 | 1,024 | 3.69e-11 | 256 | 0 | 1,024 | 6.31e-8 |
| RK23 | 791 | 1.11e-8 | 756 | 15 | 2,315 | 6.49e-7 |
| RK45 | 176 | 1.74e-9 | 65 | 8 | 440 | 1.01e-7 |

For the two-component oscillator RK45 needed fewer derivative calls than
RK4. At this fixed step size RK4 took less time and achieved a smaller
endpoint error. The relative cost will vary with the derivative function
and accuracy required.

## Dense output and events

Each column is a separate benchmark. Dense solve retains all accepted steps.
The events solve records three nonterminal position zeros without retaining
the trajectory. The final column measures a batch of 256 queries against
an existing dense solution, at the midpoints of the fixed grid. Setup checks
the solutions, crossing times and sample values against analytical values.

| Method | Dense solve (µs) | Dense allocation (B) | Events solve (µs) | 256 queries (µs) |
| --- | ---: | ---: | ---: | ---: |
| Euler | 8.231 ± 0.422 | 62,216 | 6.009 ± 0.064 | 4.172 ± 0.032 |
| Midpoint | 9.070 ± 0.026 | 62,216 | 7.329 ± 0.090 | 4.132 ± 0.008 |
| RK4 | 13.019 ± 0.346 | 62,216 | 10.649 ± 0.092 | 4.167 ± 0.020 |
| RK23 | 110.450 ± 3.494 | 230,256 | 61.971 ± 0.371 | 4.711 ± 0.013 |
| RK45 | 9.790 ± 0.205 | 29,376 | 9.181 ± 0.038 | 3.546 ± 0.005 |

Dense output stores four polynomial coefficients and a time multiplier per
component for each accepted step. The multiplier lets the solver preserve
tiny slopes when computing the polynomial.

All methods allocated 1,408 B per solve with events. Batch evaluation into
a caller-supplied destination measured zero managed bytes and made no further
derivative calls. Set `DenseOutput = false` when only the final state and
event records are needed.

## Reproduce

Run in a clean checkout from the repository root. BenchmarkDotNet locates
the project by name, so an extracted baseline containing a second copy of
the project under `artifacts` can interfere with discovery.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*OdeBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --artifacts BenchmarkDotNet.Artifacts/Ode
```

BenchmarkDotNet 0.16.0-preview.2 ran 30 cases on Windows 11, Intel Core Ultra
9 285H, .NET 11.0.1 x64 and SDK 11.0.101. Each case used one process launch,
three warm-ups and five measured iterations targeting 150 ms each. These
short local runs are indicative. The standard deviations describe variation
within a single launch. Timings can vary more between launches, particularly
for the 128-component system. See the [solver guide](../Differential-equations.md)
for method selection, event handling and numerical checks.
