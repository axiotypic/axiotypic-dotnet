# How precise is a posterior probability?

Run the [C# file-based app](Precision.cs) or the [F# script](Precision.fsx) from the root of the repository.

```shell
dotnet run --file bayesian/samples/Precision/Precision.cs -c Release --
dotnet fsi --exec bayesian/samples/Precision/Precision.fsx
```

Three instruments read 0.5, 1 and 1.5. Each has independent normal error with standard deviation 1.
With a standard normal prior, the signal has a normal posterior with mean 0.75 and standard deviation 0.5.
The chance that the signal exceeds 1 is about 31%. How precisely can a short run estimate it?

Both programs fit four chains with seed 720. The first line tells you whether the sampling checks passed. The table
gives the effective sample size (ESS) and Monte Carlo standard error (MCSE) for each estimate. Read `Met` to see whether
the MCSE is at most the chosen tolerance. The probability meets a tolerance of two percentage points. The 95th
percentile misses its tighter tolerance of 0.01 signal units. Run longer if the latter matters.

No draw in this run exceeds 5. The estimated probability is zero, but the sampler has too little information to
say how precise that estimate is. The ESS and MCSE cells are empty and `Reason` shows `InsufficientEvents`.

See [how the estimates work](../../Convergence.md#check-the-precision-of-a-reported-statistic)
and [how the tests check them](../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#monte-carlo-precision).
