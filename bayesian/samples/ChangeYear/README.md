# When did the rate of coal mining accidents change?

The annual counts suggest a drop in the accident rate. Suppose the rate changed once. Which year was the first
at the new rate, and how uncertain is that date?

## Run the sample

From the repository root, use the .NET SDK to run [ChangeYear.cs](ChangeYear.cs) or [ChangeYear.fsx](ChangeYear.fsx).
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/ChangeYear/ChangeYear.cs -c Release --
dotnet fsi bayesian/samples/ChangeYear/ChangeYear.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/ChangeYear/ChangeYear.cs` or
`./bayesian/samples/ChangeYear/ChangeYear.fsx` directly.

## Read the results

Check the number of divergences and the highest rank-normalized R-hat of the two rates. Look for zero divergences
and an R-hat close to one. The program then prints the mean rates in accidents per year, the posterior mean and
standard deviation of the change year, and the five most likely years.

The most likely year is 1892, with about 22% of the probability. The mean is about 1890.8, with a standard deviation
of about 2.4 years. The mean rate falls from about 3.09 to 0.93. The probabilities for 1890 and 1891 agree because
the count for 1890 is missing. Either change year assigns the same observed counts to each rate.

## Sum over one shared year

[ChangeYearModel.cs](ChangeYearModel.cs) and the F# script give each of the 111 years equal prior probability.
Each rate has an independent exponential prior with mean one. NUTS samples the two rates.

1. Use `Poisson.LogProbabilities` to get the log probability of each observed count at each rate.
2. Start with every observation at the late rate. Moving the change one observed row later replaces one late term
   with an early term. `CumulativeSum` computes all these adjustments in one pass. `changes[earlier]` selects the
   adjustment for each candidate, including years with missing counts.
3. Add the log prior probability of each year to its total log likelihood. `LogSumExp` combines these alternatives.
   Pass this one number to `AddLogDensity`.
4. At each draw, `Exp(joint - total)` gives the conditional probabilities of all years. The means from
   `fit["year"].Summaries()` use the draw weights. Compute the spread across years from these probabilities.

The [model tests](../../test/Axiotypic.Statistics.Bayesian.Tests/MarginalizationTests.cs) integrate out both rates for
an exact comparison. In [NormalMixture](../NormalMixture/), each reading makes its own choice, so the order of the sums
changes.

## Data

[coal.json](coal.json) contains the annual counts from Code 1 of [Abril-Pla et al. (2023), *PyMC: a modern, and
comprehensive probabilistic programming framework in Python*](https://doi.org/10.7717/peerj-cs.1516), PeerJ Computer
Science 9:e1516. Copyright 2023 Abril-Pla et al., [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
Transcribed on December 27, 2026. The file gives the first year, 1851, followed by one count per year through 1961.
Null marks the missing counts in 1890 and 1934.
