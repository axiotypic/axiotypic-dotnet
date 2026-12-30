# Time and memory to estimate a length scale

In this trial, a search for the length scale tried nine of them. From 500 rows up, each took about three times as long
as a fit with a fixed kernel. At 2,000 rows the search took 3.9 seconds and a fixed fit took 0.14 seconds.

The table gives the median elapsed time of five fits, and the growth of the peak working set during the first fit of the
process. Each case ran in its own process. The fixed fit used the length scale that the search found. Every search
converged.

| Rows | Noise variance | Fit | Factorizations | Milliseconds | Peak growth (MiB) |
| ---: | ---: | --- | ---: | ---: | ---: |
| 250 | 0.01 | Search | 9 | 22.1 | 19 |
| 250 | 0.01 | Fixed | 1 | 1.5 | 14 |
| 500 | 0.01 | Search | 9 | 117.1 | 34 |
| 500 | 0.01 | Fixed | 1 | 4.6 | 18 |
| 1,000 | 0.01 | Search | 9 | 693.9 | 94 |
| 1,000 | 0.01 | Fixed | 1 | 24.0 | 29 |
| 2,000 | 0.01 | Search | 9 | 3,943.4 | 355 |
| 2,000 | 0.01 | Fixed | 1 | 142.4 | 76 |
| 100 | 10⁻⁹ | Search | 7 | 2,061.6 | 278 |
| 100 | 10⁻⁹ | Fixed | 1 | 275.6 | 231 |

**Time.** Each trial factors the covariance matrix, as a fixed fit does. It then needs the inverse for the derivative.
For n rows the factorization takes about n³/3 additions and multiplications, and the inverse takes about 2n³/3 more. An
earlier run took 181 ms for the fixed fit at 2,000 rows, so read small differences between times with care.

**Memory.** A fixed fit uses two n × n matrices at a time and a search uses three. At 2,000 rows, one matrix is 30.5
MiB. The peak of the search is higher than three matrices, because each trial allocates a new factor and a new inverse.
The old ones take up memory until the garbage collector runs. Each value also includes the code that the runtime loads
and compiles during the first fit. At 250 rows one matrix is only 0.5 MiB, so most of the growth there is not matrices.

**Little noise.** In the last case the covariance matrix is close to singular. Every fit then [works at higher
precision](../../docs/gaussian-processes.md#exact-conditioning), with integers of many digits. With only 100 rows, a
fixed fit takes longer than one with 2,000 rows and more noise. A trial of the search takes about as long as the fixed
fit. The integers also explain most of the growth in memory.

## Repeat the trial

Run [LengthScale.cs](LengthScale.cs) from the repository root. It takes about a minute. This run used Release JIT with
the default runtime settings, SDK 11.0.101 and Linux x64, on a virtual machine with four processors of an Intel Xeon at
2.30 GHz.

```shell
dotnet run --file learning/benchmarks/LengthScale.cs -c Release --
```

The rows are random points in a square with sides of 10. The responses are `sin(a) + 0.5 cos(0.7 b)` plus normal noise
of the variance in the table, which is also the noise variance of the fit. The kernel is squared exponential with
variance 1. The search starts at a length scale of 1 and ends between 2.3 and 2.8.
