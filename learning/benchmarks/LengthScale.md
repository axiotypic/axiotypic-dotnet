# Time and memory to estimate a length scale

In this trial, a search for the length scale tried nine of them. From 500 rows up, each took about three times as long as
a fit with a fixed kernel. At 2,000 rows the search took 4.2 seconds and a fixed fit took 0.18 seconds.

The table gives the median elapsed time of five fits, and the growth of the peak working set during the first fit of the
process. Each case ran in its own process. The fixed fit used the length scale that the search found. Every search
converged.

| Rows | Fit | Factorizations | Milliseconds | Peak growth (MiB) |
| ---: | --- | ---: | ---: | ---: |
| 250 | Search | 9 | 22.4 | 19 |
| 250 | Fixed | 1 | 1.2 | 14 |
| 500 | Search | 9 | 134.6 | 34 |
| 500 | Fixed | 1 | 4.5 | 18 |
| 1,000 | Search | 9 | 681.8 | 94 |
| 1,000 | Fixed | 1 | 23.9 | 29 |
| 2,000 | Search | 9 | 4,210.7 | 356 |
| 2,000 | Fixed | 1 | 181.2 | 76 |

**Time.** Each trial factors the covariance matrix, as a fixed fit does. It then needs the inverse for the derivative.
For n rows the factorization takes about n³/3 additions and multiplications, and the inverse takes about 2n³/3 more. An
earlier version of this program took 146 ms for the fixed fit at 2,000 rows, so read small differences between times
with care.

**Memory.** A fixed fit uses two n × n matrices at a time and a search uses three. At 2,000 rows, one matrix is 30.5
MiB. The peak of the search is higher than three matrices, because each trial allocates a new factor and a new inverse.
The old ones take up memory until the garbage collector runs. Each value also includes the code that the runtime loads
and compiles during the first fit. At 250 rows one matrix is only 0.5 MiB, so most of the growth there is not matrices.

## Repeat the trial

Run [LengthScale.cs](LengthScale.cs) from the repository root. It takes less than a minute. This run used Release JIT with
the default runtime settings, SDK 11.0.101 and Linux x64, on a virtual machine with four processors of an Intel Xeon at
2.30 GHz.

```shell
dotnet run --file learning/benchmarks/LengthScale.cs -c Release --
```

The rows are random points in a square with sides of 10. The responses are `sin(a) + 0.5 cos(0.7 b)` plus normal noise of
variance 0.01, which is also the noise variance of the fit. The kernel is squared exponential with variance 1. The search
starts at a length scale of 1 and ends between 2.3 and 2.6.
