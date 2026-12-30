# Does a fit agree with an answer worked out by hand?

Run either program from the repository root with the SDK in `global.json`.

```shell
dotnet run --file bayesian/samples/Calibration/Calibration.cs -c Release --
dotnet fsi --exec bayesian/samples/Calibration/Calibration.fsx
```

A workshop buys parts from three suppliers and measures them with a gauge. All the numbers are invented. The
[C# app](Calibration.cs) and the [F# script](Calibration.fsx) each contain the whole analysis and print the same results.
Each run fits about 1,970 small models.

| Section | Question | Exact answer |
| --- | --- | --- |
| Suppliers, box by box | Does one fit agree with arithmetic? | Fractions |
| Prior on the variance | What does a change of variables do? | A one-dimensional integral |
| Recovery | How far off is the average fit when the model is right? | A normal posterior |
| Calibration | Do the truth and the draws follow the same law? | Equal chances for five ranks |
| Stress | What happens when the model is wrong? | A normal posterior, or no posterior at all |

Read the last three separately. Recovery fixes the truth and repeats the data. Calibration draws a new truth from the
prior each time. Stress generates data that break an assumption of the model. A good result in one says nothing about
the others. The [Simulations sample](../Simulations/README.md) applies the same three checks to rates and to a
comparison of groups, and shows how to replay a fit.

## Which supplier sent the box?

Suppliers A, B and C send 60%, 30% and 10% of the boxes. Their rates of faulty parts have Beta(2, 18), Beta(5, 15) and
Beta(10, 10) priors. A box of ten parts has three faulty ones. Under a Beta(a, b) prior the chance of that is
proportional to

`a(a + 1)(a + 2) × b(b + 1)…(b + 6) / ((a + b)(a + b + 1)…(a + b + 9))`.

Multiply each supplier's share by this chance, then divide by the total. The probability of B rises from 0.30 to 0.53, and
the odds of B against A change from 1 to 2 to about 3 to 2.

Now suppose the label says B. Three faulty and seven good parts turn Beta(5, 15) into Beta(8, 22). A second box with
four faulty parts turns that into Beta(12, 28). The program reaches the last answer in two ways. It updates the draws
from the first box, and it fits both boxes together.

## What changes when the prior moves to the variance?

Four readings of a true zero are −0.4, 0.8, 1.6 and −0.8. How noisy is the gauge? Give the standard deviation s a
`HalfNormal(1)` prior, whose density is proportional to exp(−s²/2).

Suppose you would rather work with the variance v = s². Substituting gives exp(−v/2), but that is only half of the job.
A density is probability per unit of its variable, and equal steps in s are unequal steps in v. The missing factor is
the derivative ds/dv = 1/(2√v). With it the prior is the same as before. Without it the prior is an exponential
distribution for v, which is a different belief. Its average s is 1.25 instead of 0.80.

| Prior on | Average noise, 4 readings | Average noise, 40 readings |
| --- | ---: | ---: |
| The standard deviation | 1.0995 | 1.0180 |
| The variance, with the term | 1.0995 | 1.0180 |
| The variance, without the term | 1.2127 | 1.0311 |

The 40 readings repeat the first four ten times, so they have the same spread. The difference falls from 0.113 to 0.013,
because more data leave less for the prior to decide. In the code the term is
`model.AddLogDensity(-0.5 * Functions.Log(variance))`. The library also samples the logarithm of each positive parameter
and adds the term for that itself.

## Known bias

The true value of a part is 3 and the gauge has noise with standard deviation 2. The model gives the value a normal prior
with mean 0 and standard deviation 2, and sees four readings. The readings carry a precision of 4/2² = 1 and the prior
1/2² = 0.25, so the posterior mean is 0.8 times the average reading.

- **Recovery.** With a correct gauge, the estimate averages 0.8 × 3 = 2.4. The bias is −0.6. The prior causes this, and
  the fit is right. The 90% interval contains the truth in 85.7% of datasets, because the 90% describes truths drawn
  from the prior and not this one value.
- **Stress.** The gauge now reads 2.5 too high and the model does not know. The estimate averages 0.8 × 5.5 = 4.4. The
  bias is +1.4 and only 53.5% of the intervals contain the truth. The sampling checks look as good as before. They test
  the draws against the model, and here the model is wrong.

`Exact, all data` averages over every possible dataset. `Exact, same data` uses the exact posterior for the 200 datasets
that the program drew. The gap between those two is luck in the data. The gap between `Fits` and `Exact, same data` is
error from the sampler.

## Do the truth and the draws follow the same law?

Draw a noise level from the half-normal prior and two readings from that. Fit the readings, take the last draw from each
of four independent chains, and count how many are below the truth. If the model and the sampler are right, each count
from 0 to 4 has a chance of one in five. Repeat this for 500 datasets and three models. Do the same for the log
likelihood, which also depends on the data.

Both correct priors stay inside the limits of 65 to 139. The prior without the term expects too much noise, so the truth
falls below most of its draws and rank 0 is too common. This check needs no exact posterior, so it still works for
models that nobody can solve by hand. Staying inside the limits does not prove that a model is right.

## A fit that must fail

The last gauge rounds to whole units, and the true noise is 0.5. In about 22% of datasets all four readings are zero. The
model treats them as exact. Four exact zeros have a likelihood proportional to s⁻⁴, which grows so fast near s = 0 that
its integral is infinite. **No posterior exists.** This happens with a flat prior on the logarithm of the variance and with
the proper `HalfNormal(1)` prior too, since that prior has positive density at zero.

The sampler still returns 4,000 draws for each of these datasets. Only the sampling check shows the problem, so check
every fit before you use its draws. A new seed or a longer run cannot help. The model has to say that a reading of zero
means anything from −0.5 to 0.5.

The program keeps these fits in the denominator and reports no average. An average over the other datasets would leave
out the quietest ones and overstate the noise.

## Limits and seeds

Each limit was chosen before the first run. The [test notes][notes] derive them and list the two choices that came later.

- **One fit.** An estimate may differ from the exact answer by one eighth of the exact posterior standard deviation. That
  is five standard errors at an effective sample size (ESS) of 1,600.
- **Recovery and known bias.** Allow five standard errors for 200 datasets.
- **Ranks.** The chance of any false alarm in the whole table is at most 0.001.

The first section uses seed 826001, the second 826002 to 826004 and the third 826005 to 826010. In each experiment,
dataset i starts at the printed seed plus 10i. That seed draws the data. The next one to three are for the fits, in the
order of the tables. In the calibration, seeds 4 to 9 break ties between the truth and the draws.

`stopped` counts fits without draws. `failed a sampling check` counts fits with a warning, and a table lists their dataset
numbers. About 3% of the calibration fits have one, mostly an R-hat just above 1.01. They stay in the rank counts,
because dropping them would select datasets by their result. Nothing is fitted again with a new seed.

[notes]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#calibration
