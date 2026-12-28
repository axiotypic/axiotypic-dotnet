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
Divergences 0
R-hat 1.002
Bulk ESS 2746
Mean probability of water 0.6392
Hits             Mean  Variance
Prior          4.5053    8.2708
Expected       5.7528    1.5195
Simulated      5.7334    3.4455
```

The first three lines help you check the sampler. Look for zero divergences and an R-hat near 1, which indicates
that the four chains agree. Bulk ESS estimates how many independent draws would give similar precision in the
center of the distribution.

- **Prior** simulates nine tosses before using the observations. Each count from 0 to 9 has probability 1/10.
- **Expected** gives the average count `9p` for each draw of `p` after seeing the data.
- **Simulated** uses each of those draws to simulate nine fresh tosses.

The last two rows have the same mean in theory. The simulated counts have more than twice the variance because
the outcome of each toss can vary even when `p` stays fixed.
