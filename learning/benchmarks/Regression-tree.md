# Compare one regression tree with LightGBM

[TreeComparison.cs](Axiotypic.Learning.Benchmarks/TreeComparison.cs) fits one tree in a fresh process. Both methods
start from the same row-major matrix of 2,400,000 rows and 48 columns. Each process regenerates the data from Philox
seed 42. The features are uniform on [0, 1), with one chance in 32 of a missing value. Two thresholds, one missing
value indicator and a linear term determine the signal. The target includes uniform noise. Both methods receive the
same targets rounded to single precision because LightGBM stores labels at that precision.

The limits are 31 leaves, depth 8, at least 20 rows per leaf, at most 255 bins per column and eight workers.
Both penalties and the minimum gain are zero. LightGBM makes one update with squared error and a learning rate of
one. Both methods sample 65,536 training rows to choose bin boundaries. They can choose different rows and cuts.

## Run on macOS

Build the Release executable. Use the [LightGBM 4.7.0 library](https://pypi.org/project/lightgbm/4.7.0/#files)
for your processor. On Apple silicon, extract `lightgbm/lib/lib_lightgbm.dylib` from the Arm64 wheel to a directory
outside the checkout. The library needs the OpenMP runtime. Neither the managed fit nor the tests need LightGBM.

```shell
project=learning/benchmarks/Axiotypic.Learning.Benchmarks
dotnet build "$project" -c Release
bench="$project/bin/Release/net11.0/Axiotypic.Learning.Benchmarks"
/usr/bin/time -l "$bench" --tree managed
/usr/bin/time -l env DYLD_LIBRARY_PATH=/path/to/library "$bench" --tree lightgbm
```

Use the seconds printed by the benchmark. The timer includes input checks, binning and fitting. It excludes data
generation, prediction and the check of training error. The command's maximum resident set size is the peak for the
entire process in bytes, including the input matrix, runtime and native allocations. Divide by 1,048,576 for MiB.
Run each method in its own process and alternate the order across pairs. For repeated work, add `--repeat` to each
command. The first fit warms up the process. Compare the next five fits separately from fresh launches.

Compare the median training times. Under [decision #447](https://github.com/axiotypic/axiotypic-dotnet/issues/447),
if the managed tree takes more than 1.5 times as long as LightGBM, review the design before boosting. The decision
sets no limit on peak memory.

## Results on Apple silicon

On December 26, 2026, the managed tree took 1.25 times as long to fit as LightGBM by the ratio of median times.
The machine was an Apple M3 Max with 16 cores and 48 GiB of memory. It ran macOS 27.3.1, .NET SDK 11.0.101,
.NET 11.0.1 with the Release JIT defaults, and LightGBM 4.7.0 for Arm64.

| Tree | Median fit (s) | Range (s) | Median peak (MiB) | Highest peak (MiB) | Training RMSE |
| --- | ---: | ---: | ---: | ---: | ---: |
| Managed | 10.838 | 9.615 to 11.768 | 1,175 | 1,175 | 0.144795 |
| LightGBM | 8.696 | 7.216 to 9.751 | 1,245 | 1,248 | 0.149547 |

Each pair used two fresh processes. Both fits produced 31 leaves every time. The root mean squared error (RMSE)
checks the fit on its training data. It does not measure accuracy on new rows.

| Pair | First to run | Managed (s) | LightGBM (s) | Time ratio |
| ---: | --- | ---: | ---: | ---: |
| 1 | LightGBM | 11.768 | 8.319 | 1.41 |
| 2 | Managed | 10.540 | 9.751 | 1.08 |
| 3 | LightGBM | 11.136 | 7.216 | 1.54 |
| 4 | Managed | 9.615 | 9.073 | 1.06 |

Other builds and tests kept the machine busy. One pair exceeded the 1.5 limit. Repeat the comparison on an idle
machine before relying on the margin. These times include making the bins for a single tree. They do not tell us
how long a sequence of trees would take if it reused the bins.

### Repeated fits

Each implementation also ran six fits in one process, with the managed process first. The table excludes the first
fit from the times. Peak memory covers all six fits, including the warmup.

| Tree | Median fit (s) | Range (s) | Process peak (MiB) |
| --- | ---: | ---: | ---: |
| Managed | 12.329 | 10.319 to 13.616 | 2,024 |
| LightGBM | 9.502 | 8.356 to 10.054 | 1,285 |

The median time ratio was 1.30. The managed process used more peak memory across repeated fits. Each call to
`Fit` allocates fresh arrays for the bins and training rows. Measure how much memory a shared set of bins would
save before estimating the cost of boosting.
