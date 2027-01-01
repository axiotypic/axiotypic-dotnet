# Numerical methods compared with SciPy

How fast are five numerical methods in Axiotypic next to SciPy, and do the two give the same answers?

## Results

The table divides the time of SciPy by that of Axiotypic. Above 1, Axiotypic is faster. A `~` marks a pair whose three
repeats overlap, so the order is not clear.

| Case | Size | One thread | Default threads |
| --- | --- | ---: | ---: |
| `bootstrap` | 100 observations | 1.76 | 5.37 |
| `bootstrap` | 1,000 observations | 1.80 | 4.78 |
| `fourier` | 1,024 values | 0.941 | ~0.984 |
| `fourier` | 100,000 values | 0.150 | 0.156 |
| `l-bfgs-b` | 10 coordinates | 13.6 | 15.2 |
| `l-bfgs-b` | 1,000 coordinates | 2.33 | 2.30 |
| `least-squares` | 5 columns | 1.82 | 1.84 |
| `least-squares` | 100 columns | 0.537 | 0.574 |
| `rk45` | 2 equations | 229 | 230 |
| `rk45` | 200 equations | 16.3 | 16.6 |

- **SciPy is faster on two large problems.** It took a seventh of the time for the transform of 100,000 values, and about
  half of the time for least squares with 100 columns. Axiotypic uses
  [Bluestein's algorithm](../../Signal-processing.md) for any length that is not a power of 2, and that length is not one.
- **The largest gaps come from Python.** Each step of `solve_ivp` runs as Python code, so with two equations most of the
  time goes to that code and not to arithmetic. With 200 equations, NumPy does more work in each step, and the gap
  shrinks from 229 to 16. The function to solve or minimize is also in Python. Its calls took 13% to 37% of the time of
  SciPy in these four rows.
- **Only the bootstrap uses more threads in Axiotypic.** The default threads of SciPy changed its time by at most 14%, and
  most for the bootstrap, which uses no matrix routines. So that change shows the noise of this machine.
- **The short transform takes about the same time in both.** The gap is 2% to 6%.

Microseconds for one call on one thread:

| Case | Size | Axiotypic | SciPy |
| --- | --- | ---: | ---: |
| `bootstrap` | 100 observations | 7,102 | 12,484 |
| `bootstrap` | 1,000 observations | 60,258 | 108,711 |
| `fourier` | 1,024 values | 11.9 | 11.2 |
| `fourier` | 100,000 values | 14,836 | 2,230 |
| `l-bfgs-b` | 10 coordinates | 117 | 1,583 |
| `l-bfgs-b` | 1,000 coordinates | 3,642 | 8,485 |
| `least-squares` | 5 columns | 17.0 | 31.0 |
| `least-squares` | 100 columns | 14,020 | 7,527 |
| `rk45` | 2 equations | 25.0 | 5,727 |
| `rk45` | 200 equations | 609 | 9,901 |

These are medians of three repeats on a shared virtual machine with four processors of an Intel Xeon at 2.6 GHz and
Linux. The versions are .NET 11.0.1, Python 3.14.11, NumPy 2.6.0 and SciPy 1.18.1 with its own OpenBLAS 0.3.31. The
run is from 31 December 2026. For every table, run this command from this directory:

```bash
dotnet run --file Compare.cs -c Release -- report results/xeon-2.6ghz-4vcpu.jsonl
```

### Limits

- Five cases on one machine do not rank two libraries. Another size, option or processor can give another order.
- Compile time is left out. A new .NET process runs its first calls more slowly than the times above.
- A repeated call is the best case for both libraries, because the data is already in the cache of the processor.

## The cases

| Case | Axiotypic | SciPy |
| --- | --- | --- |
| `least-squares` | `LeastSquares.Solve`, 20 rows for each column | `linalg.lstsq` with `gelsy` |
| `fourier` | `FourierPlan.Forward` on complex numbers | `fft.fft` |
| `l-bfgs-b` | `LbfgsB.Minimize`, the chained Rosenbrock function inside bounds | `optimize.minimize` |
| `rk45` | `Ode.Solve`, the Lotka-Volterra equations over 12 units of time | `integrate.solve_ivp` |
| `bootstrap` | `Bootstrap.ConfidenceInterval`, a mean with 9,999 resamples | `stats.bootstrap` |

The options ask both libraries for the same work:

- **Least squares.** Both use a QR factorization with pivoting. The default of SciPy, `gelsd`, uses a singular value
  decomposition instead.
- **Fourier transform.** The plan of Axiotypic is made before the timing, because SciPy keeps the plans of recent lengths.
- **L-BFGS-B.** Both keep ten corrections and stop when no part of the projected gradient is above 1e-6. SciPy would also
  stop when the value changes little, so `ftol` is 0.
- **RK45.** Both use a relative tolerance of 1e-7 and an absolute tolerance of 1e-10.
- **Bootstrap.** Both calculate a bias-corrected and accelerated interval, which is the default of SciPy.

### Agreement

The program compares the two answers before it times a case, and refuses to time a case whose answers differ. For all but
the bootstrap, the largest difference was below 1e-9 of the largest number in the answer.

The bootstrap draws random resamples, and the two libraries draw different ones. So the ends of the two intervals differ
by chance. In a test with SciPy alone and 150 pairs of seeds, that difference had a standard deviation of 1.0% to 1.5% of
the width of the interval, and the largest was 4.2%. The limit is 6%. An error that moves an end by less than that goes
unnoticed here, but the tests of the library check the intervals more closely.

## Run it on your machine

You need the .NET SDK that `global.json` names and [uv](https://docs.astral.sh/uv/), which also installs the right
Python. The path of your checkout must not go through a symbolic link, because the build then fails. From this directory:

```bash
dotnet run --file Compare.cs -c Release -- run results/my-machine.jsonl
```

This took six minutes on the machine above. If you stop it, run it again to continue. Name cases, or the parts
`one-thread` and `all-threads`, to run less. Add `--no-python` to time Axiotypic alone, which needs only the .NET SDK. To
compare machines, give `report` more than one file. The [workflow](../../../.github/workflows/benchmarks.yml) runs
Axiotypic alone on five GitHub runners, [every week](../../../eng/benchmarks/README.md#the-weekly-check) and on request.

## Check a change for slowdowns

This times an older commit against your checkout, edits included. It exits with 1 when a case is slower in two
measurements, or when it cannot compare one:

```bash
dotnet run --file Compare.cs -c Release -- versions origin/main
```

It needs no Python and took 10 to 14 minutes. The PyMC comparison explains
[how it decides](../../../bayesian/benchmarks/PyMCComparison/README.md#check-a-change-for-slowdowns). If the older version
lacks a member that a case uses, the table marks that case as new and still compares the others.

With the same code on both sides, no case was marked slower or faster:

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 0.83 (0.81 to 1.01) | 1.03 (1.00 to 1.20) *unclear* |
| bootstrap, 1,000 observations | 1.00 (0.99 to 1.01) | 1.04 (0.98 to 1.31) *unclear* |
| fourier, 1,024 values | 1.00 (1.00 to 1.03) | |
| fourier, 100,000 values | 0.98 (0.97 to 1.00) | |
| l-bfgs-b, 10 coordinates | 0.98 (0.93 to 1.01) | |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.00) | |
| least-squares, 5 columns | 1.00 (0.99 to 1.01) | |
| least-squares, 100 columns | 1.00 (0.99 to 1.02) | |
| rk45, 2 equations | 1.01 (0.99 to 1.09) | |
| rk45, 200 equations | 1.02 (0.98 to 1.05) | |

Do not rely on the rows of the bootstrap for small changes. With 100 observations, a process settles at one of two speeds,
about a quarter apart, when it starts. So the median of the same code can be 0.83, as here. With all threads its time
varies even more. The check can then miss a slowdown of a tenth, or need more `--pairs` to show it.

With RK45 made 1.5 times as slow on purpose, the check gave 1.65 and 1.54 for its two sizes and marked both as slower.

To add a case, see [the steps](../../../eng/benchmarks/README.md#add-a-case).
