# How much does one launch matter?

The data cover 23 launches of the space shuttle before the Challenger accident. On seven of them, hot gas eroded or passed
at least one of the rubber seals, called O-rings. All four launches below 65 °F had trouble. Does the chance of trouble
rise in the cold, and how much of that answer comes from the model, from one launch or from what we believed before?

The program fits three models with the sampler. The models have only two parameters, so it can also check the sampler
with two other calculations.

## Run the sample

From the repository root, run [LaunchRisk.cs](LaunchRisk.cs) or [LaunchRisk.fsx](LaunchRisk.fsx). Both print the same
results.

```shell
dotnet run --file bayesian/samples/LaunchRisk/LaunchRisk.cs -c Release --
dotnet fsi bayesian/samples/LaunchRisk/LaunchRisk.fsx
```

## The model and three links

Each launch had trouble or not. A straight line in the temperature sets the chance:

```text
trouble[i]         ~ Bernoulli(chance[i])
height[i]          = a + b × (temperature[i] − 65) / 10
curve(height[i])   = chance[i]
```

A line can take any value, and a chance must be between 0 and 1. The curve turns one into the other. Its inverse is
called the link. The program tries three:

| Link | Chance at height h | Shape |
| --- | --- | --- |
| Logit | 1 / (1 + exp(−h)) | Symmetric |
| Probit | The chance that a standard normal value is below h | Symmetric, with shorter tails |
| Cloglog | 1 − exp(−exp(h)) | Reaches one much faster than it leaves zero |

The coefficients of two links are on different scales. A slope of −0.20 per °F for the logit and −0.12 for the probit
describe nearly the same chances, so do not compare the slopes.

## A prior that means the same for every link

A prior says what we believe before we see the data. It is hard to have a belief about `b`, and the same prior for `b`
means different things for different links. So [LaunchModel.cs](LaunchModel.cs) states beliefs about two chances:

| Temperature | Prior for the chance | Mean chance |
| ---: | --- | ---: |
| 55 °F | Beta(1, 0.577) | 0.63 |
| 75 °F | Beta(0.577, 1) | 0.37 |

`InducedPrior.Logit`, `InducedPrior.Probit` and `InducedPrior.Cloglog` turn these into the prior for `a` and `b`. The
three models then start from the same belief at those two temperatures. The shapes are from chapter 13 of
[Christensen's book][christensen].

## Three ways to get the same average

A fit reports averages over all the lines that remain plausible. The program calculates each one in three ways.

- **The sampler** walks through the plausible lines. It works for models with many parameters. Use it for your own work.
- **Weighted draws** come from a simple distribution that is close to the answer. Each draw gets a weight, the density of
  the model there over the density of the simple distribution. The average weight estimates the total of the model's
  density, which the sampler does not give.
- **A grid** adds up the model over evenly spaced points. It uses no random numbers and has an error below 1e-8 here. The
  number of points grows too fast for more than a few parameters.

| Mean slope per °F | Sampler | Error | Weighted draws | Error | Grid |
| --- | ---: | ---: | ---: | ---: | ---: |
| Logit | −0.2006 | 0.0013 | −0.2013 | 0.0010 | −0.2011 |
| Probit | −0.1194 | 0.0008 | −0.1181 | 0.0005 | −0.1188 |
| Cloglog | −0.1489 | 0.0007 | −0.1502 | 0.0006 | −0.1491 |

### How the weighted draws work

[Peak.cs](Peak.cs) finds the most likely line and measures how fast the density falls around it. It refuses a point where
the density does not fall in every direction. [SplitT.cs](SplitT.cs) then builds a t distribution around the peak. It has
a separate width on each side, because the density can fall slowly on one side and fast on the other. This choice of
widths is from [Geweke (1989)][geweke].

[WeightedDraws.cs](WeightedDraws.cs) reports how evenly the draws share the weight. If a few hold most of it, the average
rests on those few, and the program refuses the result. A small first run also shows how many draws a target needs. The
error falls with the square root of the number of draws, so half the error takes four times as many.

**A pass does not prove that the answer is right.** We tried a target with long tails, and draws from a distribution with
short ones. Of 100 runs with 20,000 draws, 70 passed the check on the weights. Yet 39 of the 100 missed the exact total
by more than four of their own standard errors. The draws that would have shown the problem almost never came. This is
why the program uses long tails, and compares the result with other methods.

## Which link do the launches support?

The evidence of a model is the chance that it gave to exactly these 23 results before seeing them. It is the average of
the likelihood over the prior. All the values below are in millionths.

| Link | Prior draws | Error | Weighted draws | Error | Grid | Ratio to logit |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Logit | 4.333 | 0.013 | 4.371 | 0.021 | 4.335 | 1.000 |
| Probit | 4.725 | 0.014 | 4.763 | 0.022 | 4.726 | 1.090 |
| Cloglog | 6.133 | 0.019 | 6.119 | 0.029 | 6.125 | 1.413 |

If logit and cloglog are equally likely at the start, a ratio of 1.413 gives cloglog a chance of 0.586. The launches
hardly tell the links apart.

- **The prior needs a total of one.** A flat prior treats every line as equally likely, so it has no total. The program
  tries this first and prints the refusal of `EstimateEvidence`. With a flat prior, the weighted draws still give a
  finite number. It is 10 times as large for a slope per 10 °F as for a slope per °F, although the lines are the same.
- **The priors must match.** The library checks that two models predict the same launches and the same event. It cannot
  tell whether their priors state the same belief. That is up to you.
- **A small error needs many draws from the prior.** Many lines that the prior allows fit the launches badly and add
  little. The 400,000 draws are worth about 84,000 equal ones, which gives an error of 0.3%. With 300 draws, the result
  does not pass the check of its weights, and `ProbabilityAgainst` returns nothing.

## What changes without one launch?

The program leaves out each launch in turn and fits the model again. These are the five with the largest effects:

| Launch | °F | Trouble | Chance from the rest | Change in slope | Error | All to rest | Rest to all | Predictions |
| ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 21 | 75 | yes | 0.072 | −0.068 | 0.003 | 0.319 | 0.391 | 0.260 |
| 2 | 70 | yes | 0.209 | −0.020 | 0.002 | 0.103 | 0.115 | 0.088 |
| 11 | 70 | yes | 0.209 | −0.017 | 0.003 | 0.103 | 0.115 | 0.088 |
| 10 | 63 | yes | 0.510 | 0.016 | 0.002 | 0.044 | 0.048 | 0.033 |
| 23 | 58 | yes | 0.697 | 0.018 | 0.002 | 0.034 | 0.038 | 0.023 |

- **Chance from the rest** is the chance of what happened on that launch, given the other 22. Launch 21 had trouble at
  75 °F, and the others gave that a chance of 0.072.
- **Change in slope** comes from the sampler. The program also prints whether each refit succeeded. If one fails, its
  change and error stay blank, and the rest of the table is still there. Launches 2 and 11 have the same temperature and
  result, so their exact changes are equal. The two numbers differ only because each fit has its own random draws.
- **All to rest** and **rest to all** compare the posterior with and without the launch. Each is a Kullback-Leibler
  divergence, the average log ratio of the two densities. It is zero if nothing changes. The two directions average over
  different posteriors, so they differ. For scale, two normal distributions with the same spread and means 0.8 standard
  deviations apart have a divergence of 0.32.
- **Predictions** compares the chances of trouble with and without the launch, added over the 23 temperatures.

The first columns say that launch 21 is unusual. They do not say that it is wrong, and we have no reason to drop it.
[Omission.cs](Omission.cs) calculates the divergences from the grid or from two fits. For launch 21 the fits give 0.314
and 0.409, with errors of 0.016 and 0.029.

The preference between links also depends on this launch:

| Left out | Probit / logit | Cloglog / logit | Cloglog / probit |
| --- | ---: | ---: | ---: |
| None | 1.090 | 1.413 | 1.296 |
| Launch 21 | 1.174 | 1.142 | 0.973 |
| Launch 2 or 11 | 1.011 | 1.472 | 1.457 |

Without launch 21, the evidence no longer favors cloglog over probit.

## What changes without a part of the prior?

The next table keeps only one of the two beliefs, or neither. The last column compares the predictions with those of the
whole prior, in the same way as above.

| Prior | Slope | Error | Predictions |
| --- | ---: | ---: | ---: |
| Both chances | −0.201 | 0.001 | 0 |
| Only the chance at 55 °F | −0.228 | 0.001 | 0.049 |
| Only the chance at 75 °F | −0.246 | 0.001 | 0.066 |
| Neither, a flat prior | −0.289 | 0.001 | 0.193 |

So the prior still matters after 23 launches. Without any of it, the predictions change by 0.193. Without launch 21 they
change by 0.260.

## Would the prior expect data like these?

If the real launches would have surprised the prior, one of the two is suspect. The program draws 2,000 sets of 23
launches from the prior and counts how many are no likelier than the real set. [Box (1980)][box] proposed this check. A
tie counts. With the logit link, two sets tie if they have the same number of launches with trouble and the same sum of
their temperatures.

| Simulated launches | Share | Exact |
| --- | ---: | ---: |
| No likelier than the real launches | 0.547 | 0.562 |
| 7 or fewer launches with trouble | 0.385 | 0.390 |
| 7 or more launches with trouble | 0.668 | 0.665 |

A share near zero would be a warning, and none of these is. The last two add up to more than one, because both count the
sets with exactly seven.

## A predictive score is not evidence

The last table ranks the links by how well they predict each launch from the other 22. This asks a different question.
Evidence predicts all the launches from the prior alone, so it depends more on the prior.

Here both put cloglog first. The exact difference between cloglog and logit is 0.52 log units for the predictive score
and 0.35 for the evidence, so one cannot replace the other. Also read the errors. The program puts logit just above probit,
and the exact scores have the opposite order, −11.863 and −11.850.

## Data and checks

[Flights.csv](Flights.csv) comes from David Draper (1993), [Challenger USA Space Shuttle O-Ring][data], UCI Machine
Learning Repository, [CC BY 4.0][license]. We kept the launch number and temperature, turned the count of damaged seals
into yes or no, and sorted the rows. The [reference notes][reference] describe the source file and the independent
calculations. The tests compare them with the [grid][grid-tests], the [weighted draws][split-tests], the
[omissions][omission-tests] and the [evidence][evidence-tests].

[box]: https://doi.org/10.2307/2982063
[christensen]: https://doi.org/10.1007/978-3-031-69038-9
[data]: https://doi.org/10.24432/C5PW2T
[evidence-tests]: ../../test/Axiotypic.Statistics.Bayesian.Tests/LinkEvidenceTests.cs
[geweke]: https://doi.org/10.2307/1913710
[grid-tests]: ../../test/Axiotypic.Statistics.Bayesian.Tests/FlightIntegralTests.cs
[license]: https://creativecommons.org/licenses/by/4.0/
[omission-tests]: ../../test/Axiotypic.Statistics.Bayesian.Tests/OmissionTests.cs
[reference]: ../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#what-one-flight-or-one-prior-changes
[split-tests]: ../../test/Axiotypic.Statistics.Bayesian.Tests/SplitTTests.cs
