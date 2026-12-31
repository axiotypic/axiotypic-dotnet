# Numerical methods compared with SciPy

How fast are five numerical methods in Axiotypic next to SciPy, and do the two give the same answers?

## Results

The table divides the time of SciPy by that of Axiotypic. Above 1, Axiotypic is faster. A `~` marks a pair whose three
repeats overlap, so the order is not clear.

| Case | Size | One thread | Default threads |
| --- | --- | ---: | ---: |
| `bootstrap` | 100 observations | 1.48 | 4.40 |
| `bootstrap` | 1,000 observations | 1.72 | 4.94 |
| `fourier` | 1,024 values | ~1.01 | 1.03 |
| `fourier` | 100,000 values | 0.151 | 0.143 |
| `l-bfgs-b` | 10 coordinates | 13.5 | 14.5 |
| `l-bfgs-b` | 1,000 coordinates | 2.28 | 2.25 |
| `least-squares` | 5 columns | 1.85 | 1.84 |
| `least-squares` | 100 columns | 0.534 | 0.597 |
| `rk45` | 2 equations | 228 | 218 |
| `rk45` | 200 equations | 16.4 | 15.7 |

- **SciPy is faster on two large problems.** It took a seventh of the time for the transform of 100,000 values, and about
  half of the time for least squares with 100 columns. Axiotypic uses
  [Bluestein's algorithm](../../Signal-processing.md) for any length that is not a power of 2, and that length is not one.
- **The largest gaps come from Python.** Each step of `solve_ivp` runs as Python code, so with two equations most of the
  time goes to that code and not to arithmetic. With 200 equations, NumPy does more work in each step, and the gap
  shrinks from 228 to 16. The function to solve or minimize is also in Python. Its calls took 13% to 37% of the time of
  SciPy in these four rows.
- **Only the bootstrap uses more threads in Axiotypic.** With its default threads, SciPy was at most 4% faster than
  with one.

Microseconds for one call on one thread:

| Case | Size | Axiotypic | SciPy |
| --- | --- | ---: | ---: |
| `bootstrap` | 100 observations | 6,816 | 10,088 |
| `bootstrap` | 1,000 observations | 57,569 | 99,144 |
| `fourier` | 1,024 values | 11.3 | 11.4 |
| `fourier` | 100,000 values | 13,430 | 2,032 |
| `l-bfgs-b` | 10 coordinates | 115 | 1,552 |
| `l-bfgs-b` | 1,000 coordinates | 3,647 | 8,333 |
| `least-squares` | 5 columns | 16.8 | 31.1 |
| `least-squares` | 100 columns | 14,204 | 7,583 |
| `rk45` | 2 equations | 24.4 | 5,579 |
| `rk45` | 200 equations | 594 | 9,715 |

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
Axiotypic alone on five GitHub runners.

## Check a change for slowdowns

This times an older commit against your checkout, edits included, and exits with 1 when a case is slower:

```bash
dotnet run --file Compare.cs -c Release -- versions origin/main
```

It needs no Python and took about 14 minutes. The PyMC comparison explains
[how it decides](../../../bayesian/benchmarks/PyMCComparison/README.md#check-a-change-for-slowdowns). If the older version
lacks a member that a case uses, the table marks that case as new and still compares the others.

With the same code on both sides, no case was marked slower or faster:

| Case | Time on one thread | Time on all threads |
| --- | --- | --- |
| bootstrap, 100 observations | 1.00 (0.85 to 1.22) *unclear* | 0.97 (0.92 to 1.15) *unclear* |
| bootstrap, 1,000 observations | 0.99 (0.99 to 1.02) | 1.01 (0.74 to 1.36) *unclear* |
| fourier, 1,024 values | 1.01 (0.97 to 1.04) | |
| fourier, 100,000 values | 0.98 (0.98 to 1.00) | |
| l-bfgs-b, 10 coordinates | 1.00 (0.98 to 1.06) | |
| l-bfgs-b, 1,000 coordinates | 1.00 (1.00 to 1.01) | |
| least-squares, 5 columns | 1.00 (0.99 to 1.01) | |
| least-squares, 100 columns | 1.00 (0.98 to 1.01) | |
| rk45, 2 equations | 1.01 (0.91 to 1.07) | |
| rk45, 200 equations | 1.01 (0.98 to 1.05) | |

The bootstrap with 100 observations settles at one of two speeds, about a quarter apart, when its process starts. With all
threads its time also varies more. So the check can miss a slowdown of a tenth in those rows. Use `--pairs` for a sharper
answer.

With RK45 made 1.5 times as slow on purpose, the check gave 1.65 and 1.54 for its two sizes and marked both as slower.

To add a case, see [the steps](../../../eng/benchmarks/README.md#add-a-case).
