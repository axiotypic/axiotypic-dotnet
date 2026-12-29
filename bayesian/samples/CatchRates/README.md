# How many fish will a new angler land?

Twenty-four anglers record their age, their number of trips and the fish that they land. Anglers of the same age do not
all fish equally well. How many fish will one of them land on ten more trips? How many will an angler land whom we have
never seen?

## Run the sample

From the repository root, run [CatchRates.cs](CatchRates.cs) or [CatchRates.fsx](CatchRates.fsx). Both print the same
results.

```shell
dotnet run --file bayesian/samples/CatchRates/CatchRates.cs -c Release --
dotnet fsi bayesian/samples/CatchRates/CatchRates.fsx
```

## The model

The expected number of fish for angler i is the number of trips times a rate, in fish per trip:

```text
fish[i]      ~ Poisson(trips[i] × rate[i])
log(rate[i]) = b0 + b1 × age[i] + b2 × age[i]² + effect[i]
effect[i]    ~ Normal(0, sd)
```

Here `age` is the number of years above the mean age of the 24 anglers, which is 45. The square lets the rate rise and
then fall with age. The effect is the part of an angler's log rate that age does not explain.

- **Trips must be positive.** `Offset.LogExposure` adds log(trips) to the log mean, so twice the trips give twice the
  expected fish. An angler without any trips says nothing about the rate. The program tries such a row first and prints
  the refusal, which names the row.
- **A count can be zero.** Three anglers landed nothing. The model uses the probability of that count and never takes its
  logarithm. Angler 19 made 16 trips without a fish, and still gets a rate above zero because the other anglers inform it.
- **The precision is one over the variance.** The prior is a gamma distribution with shape and rate 0.001 for the
  precision. `Normal` takes a standard deviation, so convert with `sd = precision^(−1/2)`. A precision of 4 is a
  standard deviation of 0.5.
- **Each coefficient has a unit.** The priors have a variance of 1000 with age in years. The sampler uses decades. A
  slope per decade is 10 times the slope per year, so its prior has 10 times the standard deviation. For the square the
  factor is 100. The program converts the coefficients back before it prints them.

The sampler starts each coefficient at a random value between −2 and 2. At 29 years from the mean, a coefficient of 2
for the square in years gives a log rate of 1682. We ran each form from 20 seeds, with four chains of 1,000 draws. With
age in years, 7 of the 20 runs passed `CheckSampling`, for either form. With decades, all 20 passed. Always read this
check before the estimates.

## Two forms of one model

The centered form draws each effect from `Normal(0, sd)`. The noncentered form draws `z` from `Normal(0, 1)` and
multiplies it by `sd`. They describe the same model, so their answers must agree. They can differ in how easily the
sampler moves. Here both work.

| Quantity | Unit | Exact mean | Noncentered | Centered |
| --- | --- | ---: | ---: | ---: |
| Intercept | log fish per trip | −0.63752 | −0.64109 | −0.63143 |
| Age | per year | −0.00296 | −0.00289 | −0.00321 |
| Age squared | per year squared | −0.00101 | −0.00100 | −0.00102 |
| SD of the effects | log fish per trip | 0.70720 | 0.70574 | 0.71029 |

The exact means come from [numerical integration][reference], which uses no random numbers.

## Which angler does the rate describe?

Angler 19 is 55 years old. At that age the program reports four different rates, in fish per trip.

| Rate | How to calculate it in each draw | Median | 90% interval |
| --- | --- | ---: | --- |
| Angler 19 | Use the fitted effect of angler 19 | 0.148 | 0.048 to 0.327 |
| One new angler | Draw a new effect from `Normal(0, sd)` | 0.482 | 0.127 to 1.585 |
| Angler with effect zero | Leave the effect out | 0.468 | 0.309 to 0.665 |
| Average over new anglers | Multiply the row above by exp(sd² / 2) | 0.598 | 0.416 to 0.909 |

The exponential of an average is not the average of exponentials. A few anglers with large effects raise the average
rate above the rate for effect zero. If the coefficients and `sd` are known, exp(sd² / 2) is the exact factor.

Use the second row for one person. An interval for effect zero leaves out the differences between people, and is much too
narrow for a new angler.

**Report the median here, not the mean.** The posterior mean of a new angler's rate does not exist. With a gamma prior on
the precision, the chance of a large `sd` falls slowly, as a power of `sd`. The factor exp(sd² / 2) grows faster than
that, so the average over all values of `sd` is infinite. The mean of a set of draws is still a finite number, but it
does not settle as you add draws. [Fabrizi and Trivisano (2012)][log-normal-means] explain this for log-normal data.
Medians, intervals and probabilities do exist. A half-normal prior for `sd` with a scale below 1 also gives a finite mean.

## Average over the unknown effect

To predict a count, draw one effect for the new angler in each posterior draw, and then draw the count. All ten trips
share the effect. The draws together average over the coefficients, `sd` and the effect.

To score a recorded count, average its probability instead. `CatchModel.LogProbabilities` adds up the Poisson
probability on 161 evenly spaced values of `z`, with the normal density as the weight. Do not average the rate first and
then take one Poisson probability. That describes anglers who are all alike.

The ranking below uses these probabilities, so each score is for an angler that the model has not seen. The fitted effect
of an angler has already used that angler's count.

## Three laws for the counts

For one known rate, the variance of a Poisson count equals its mean. If the rate also varies between anglers, the variance
is the mean count plus the variance of the expected count.

| Law | Differences between anglers | Variance for mean count m |
| --- | --- | --- |
| Poisson | None | m |
| Negative binomial | The rate has a gamma multiplier with mean 1 and precision r | m + m² / r |
| Poisson with a normal effect | The rate has a log-normal multiplier | m + m² × (exp(sd²) − 1) |

The second and third laws can have the same mean and variance and still give different answers. With mean 5 and variance
15, r is 2.5 and sd² is ln(1.4).

| Law | P(no fish) | P(20 or more) |
| --- | ---: | ---: |
| Poisson, with variance 5 | 0.0067 | 0.0000003 |
| Negative binomial | 0.0642 | 0.0049 |
| Poisson with a normal effect | 0.0452 | 0.0072 |

The program fits all three. The two that let anglers differ score about 21 and 22 log units above the one that does not.
They are only 1.04 apart, with a standard error of 0.74, so 24 anglers cannot tell us which of the two is better. The score
of the equal-rate model comes with a warning. Its exact value is −101.14, and the program prints −101.64.

For a new angler of 55 on ten trips:

| Law | P(no fish) | P(20 or more) |
| --- | ---: | ---: |
| Equal rates | 0.002 | 0.000 |
| Gamma multiplier | 0.066 | 0.028 |
| Normal effect | 0.053 | 0.033 |

A beta-binomial or a Dirichlet-multinomial model divides a [fixed total][fixed-totals], such as 20 casts or the fish of
four species in one net. The number of fish here has no upper limit, so neither applies.

## A fit without priors

A mixed model fitted by maximum likelihood finds the coefficients and `sd` that make the counts most likely. For these
anglers its `sd` is 0.596, below the posterior mean of 0.707. The two numbers answer different questions, so do not mix
them in one table of results. The [model tests][tests] make this fit with `GeneralizedLinearMixedModel` and compare it
only with the maximum of the same likelihood.

## Data and checks

[Catches.csv](Catches.csv) is fictional. We wrote the ages, trips and counts by hand for this sample, under the
repository's MIT license. They describe no real person or study.

The [reference notes][reference] give the exact results, the tolerances and the comparison with published results that is
still to do.

[reference]: ../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#fish-per-trip
[tests]: ../../test/Axiotypic.Statistics.Bayesian.Tests/CatchModelTests.cs
[fixed-totals]: ../../Likelihoods.md#fit-counts-that-vary-more-than-a-binomial
[log-normal-means]: https://doi.org/10.1214/12-BA733
