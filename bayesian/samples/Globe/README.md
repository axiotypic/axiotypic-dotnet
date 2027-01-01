# Predict water hits in nine more tosses

You toss a globe nine times. When you catch it, your finger lands on water six times. How many water hits should
you expect in the next nine tosses?

This example comes from Richard McElreath's *Statistical Rethinking*. The model treats the tosses as independent
given the same probability of water, `p`, on every toss.

## Run the sample

From the repository root, run [Globe.cs](Globe.cs) or [Globe.fsx](Globe.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/Globe/Globe.cs -c Release --
dotnet fsi bayesian/samples/Globe/Globe.fsx
```

On macOS and Linux, run `./bayesian/samples/Globe/Globe.cs` or `./bayesian/samples/Globe/Globe.fsx` directly.

## Read the output

The prior `Beta(1, 1)` gives equal probability to intervals of equal width between 0 and 1. Six hits and three misses
update it to `Beta(7, 4)`. The mean probability of water is now 7/11, so the expected number of hits is 9 × 7/11,
about 5.73.

Both programs use the same seeds. One run gave these estimates.

```text
Divergences: 0
R-hat: 1.002
Bulk ESS: 2746

Every sampling check ran and found no problem. This does not prove that the sampler reached every region.

Mean probability of water: 0.6392

Hits         Mean  Variance
---------  ------  --------
Prior      4.5053    8.2708
Expected   5.7528    1.5195
Simulated  5.7334    3.4455

Tolerance for the Monte Carlo standard error: 0.01

Statistic  Estimate    MCSE   ESS  Within tolerance
---------  --------  ------  ----  ----------------
Above 0.5    0.8324  0.0066  3211  yes
Median       0.6488  0.0028  4614  yes
SD           0.1370  0.0016  2880  yes
```

The first three lines help you check the sampler. Look for zero divergences and an R-hat near 1, which indicates
that the four chains agree. Bulk ESS estimates how many independent draws would give similar precision in the
center of the distribution. The next line sums up every check of the sampler. Read it before the estimates.

- **Prior** simulates nine tosses before using the observations. Each count from 0 to 9 has probability 1/10.
- **Expected** gives the average count `9p` for each draw of `p` after seeing the data.
- **Simulated** uses each of those draws to simulate nine fresh tosses.

The expected and simulated counts have the same mean. Simulated counts have more than twice the variance because
the outcome of each toss can vary even when `p` stays fixed.

## How precisely did we estimate the answer?

The mean of `p` is about 0.64. The probability that `p` exceeds 0.5 answers a different question. In this run,
83.24% of the draws were above 0.5. The exact probability under Beta(7, 4) is 848/1024, or about 82.81%.

We chose an error tolerance of 0.01. The estimated Monte Carlo standard error (MCSE) for the probability is
0.0066, about two thirds of a percentage point. The median and standard deviation (SD) have their own errors
and effective sample sizes (ESS). The SD of 0.1370 describes the spread of plausible water probabilities.
The much smaller MCSE of 0.0016 describes the sampling error in that SD.

Check the [precision guide](../../Convergence.md#check-the-precision-of-a-reported-statistic)
for the methods and the reasons an error can be unavailable. The last column shows the reason if that happens.
