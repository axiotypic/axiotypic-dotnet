# How much evidence does a person want before choosing?

In many experiments a person makes one of two choices as fast as they can. A quick, careless person and a slow, careful
one can be equally good at the task. A diffusion model uses the choices and the response times together to tell the two
apart. This sample defines the model with `CustomDistribution`, fits it to 200 simulated trials and shows a mistake in
the formula that gives a false answer without an error.

## Run the sample

From the repository root, run [Diffusion.cs](Diffusion.cs) or [Diffusion.fsx](Diffusion.fsx). Both print the same
results.

```shell
dotnet run --file bayesian/samples/Diffusion/Diffusion.cs -c Release --
dotnet fsi bayesian/samples/Diffusion/Diffusion.fsx
```

## The model

Evidence starts midway between two boundaries. It drifts toward one of them, with random noise, until it reaches either.
The boundary that it reaches is the choice. The time that it takes, plus a fixed delay for seeing and moving, is the
response time ([Ratcliff, 1978][ratcliff]).

| Parameter | Meaning | Prior |
| --- | --- | --- |
| `drift` | How fast evidence builds up. Positive values lead to the upper boundary | Normal(0, 2) |
| `boundary` | The distance between the boundaries. A careful person has a large one | HalfNormal(2) |
| `delay` | The part of the response time that is not spent on the decision, in seconds | Uniform from 0 to the fastest response |

- **One number per trial.** Store the response time in seconds, and make it negative if the evidence reached the lower
  boundary. A choice of "lower" after 0.62 seconds is −0.62. The mean of such numbers has no use, so the distribution
  does not supply one, and `PredictExpectedResponse` refuses it.
- **The noise sets the scale.** Doubling the drift, the boundary distance and the noise together gives the same data, so
  one of them must be fixed. This sample fixes the noise at 1, as a standard deviation after one second. Some studies
  fix it at 0.1. Multiply their drift and boundary distance by 10 to compare them with these.
- **The fastest response limits the delay.** A single accidental response after 0.05 seconds forces the delay below 0.05
  for all trials. Look for such responses before you fit.

## Why the density needs two formulas

The probability density of a decision time is an infinite sum. There are two such sums, or series, with the same value
([Navarro and Fuss, 2009][navarro]). What matters is the ratio u of the decision time to the squared boundary distance.
One series needs few terms when u is small, and the other when u is large.

It is tempting to use only the series for short times, with enough terms to be safe. This table shows the relative error
of the density in `double` arithmetic. An error of 1 is 100%.

| u | Short times, 11 terms | Short times, 200 terms | Both series |
| ---: | ---: | ---: | ---: |
| 1 | below 1e-13 | below 1e-13 | below 1e-13 |
| 2 | 4e-11 | 3e-14 | below 1e-13 |
| 4 | 4 | 1e-9 | below 1e-13 |
| 8 | 2e12 | 0.05 | below 1e-13 |
| 12 | 5e21 | 5e6 | below 1e-13 |

**More terms do not fix it.** At u = 12 the sum starts with 1 − 2.8 + 3.9, and all its terms together must cancel down
to about 1e-23. A `double` holds about 16 digits, so rounding hides the answer, however many terms you add.

A person with a decision time of 0.5 seconds and a boundary distance of 1.3 has u = 0.3, where 11 terms are exact
enough. But the sampler also tries small boundary distances. At 0.03 the same time has u = 556, and the 11 terms give a
density that is far too high.

## What the false answer looks like

The program fits the same trials with both densities. In each fit, two chains start at a boundary distance of 0.03 and
two at 1. The table shows the mean of the boundary distance in each chain. The true value is 1.3.

| Chain | Start | Both series | 11 terms |
| ---: | ---: | ---: | ---: |
| 0 | 0.03 | 1.326 | 0.035 |
| 1 | 0.03 | 1.333 | 0.035 |
| 2 | 1.00 | 1.324 | 1.324 |
| 3 | 1.00 | 1.325 | 1.325 |

With 11 terms, two chains never leave the false answer. At its best the log density is about −184 there and −88 at the
true answer, but it falls to about −1,095 between the two. A chain moves in small steps and cannot cross. With both
series there is no false answer, because the log density at 0.035 is about −272,000.

There are no divergences, so do not rely on those. `CheckSampling` reports the disagreement between the chains. These
are its first three of nine warnings about the version with 11 terms:

```text
Divergences: 0

The sampling check did not pass. It found 9 problems.

Warning: drift: rank R-hat 1.7331608223891455 (maximum 1.01). Run longer first. If R-hat stays high, compare the chains and their starting points. Model.CompareChains can help to say why they disagree.

Warning: drift: bulk ESS 6.129293816250825 (minimum 400). Run longer and inspect the chains for slow movement.

Warning: drift: tail ESS 143.27944979060794 (minimum 400). Run longer and inspect the chains for slow movement.
```

**You do not need an unusual start to see this.** We fitted the version with 11 terms 200 times, to 50 simulated
datasets, from the sampler's own random starts. In 114 fits, at least one chain ended at the false answer. The check
failed in all 114 and passed in the other 86. Only three of the 114 had a divergence.

**The check needs chains that disagree.** We then started all four chains at 0.04, near the false answer, for 12 of the
datasets. In 7 of them the check passed, with a boundary distance about 40 times too small. A sampling check cannot tell
you that a density is wrong. Compare the density with known values too, as described [below](#how-we-checked-it).

## The fix

[DiffusionModel.cs](DiffusionModel.cs) uses each series only where it needs few terms, and changes over at u = 0.5. A
model has no `if` for this, because u depends on the parameters. `Min` and `Max` do the same job:

```csharp
LogShort(Min(u, 0.5)) + LogLong(Max(u, 0.5)) - LogShort(0.5)
```

```fsharp
logShort 6 (Min(u, half)) + logLong (Max(u, half)) - logShort 6 half // half is Expr.FromDouble 0.5
```

Below 0.5 the last two parts cancel, which leaves `LogShort(u)`. Above it the first and last cancel, which leaves
`LogLong(u)`. The slope is right on both sides too, and the sampler needs it.

Each series divides by its largest exponential before the logarithm. Otherwise all its terms round to zero when u is far
from 0.5, and the logarithm of zero is minus infinity. After the division, both series are the same sum:

```text
1 − 3 exp(−r) + 5 exp(−3r) − 7 exp(−6r) + 9 exp(−10r) − ...    with r = 1/u for short times and r = 4π²u for long times
```

Where each series is used, r is at least 2, and six terms are enough for a `double`.

## Simulate without time steps

A simple simulation moves the evidence forward in steps of, say, 1 ms. It notices a boundary only after a step has
passed it, so its decision times are too long. With a drift of 1 and a boundary distance of 1.3, the mean of 20,000
simulated times was 0.392 seconds. The exact mean is 0.372. The draw function here has no such error, and in that run it
was about 90 times as fast.

1. **Choose the boundary.** The chance of the upper one is 1 / (1 + exp(−drift × boundary)). From a start midway, the
   decision time does not depend on which boundary the evidence reaches.
2. **Propose a time.** Pretend that the only boundary is the one that the drift leads to. The time to reach it has an
   inverse Gaussian distribution, which the method of [Michael, Schucany and Haas (1976)][michael] draws exactly.
3. **Keep it or try again.** Some of those paths would have touched the other boundary first. The chance that a path of
   this time did not is the product of (1 − exp(−n/u))³ over n = 1, 2, 3 and so on. At least half of the proposals are
   kept, whatever the parameters.

The product in the third step equals the sum in the section above ([DLMF 20.2.1][dlmf-sum] and [20.4.2][dlmf-product]).

## Read the output

The estimates come with both series. The true values are those of the simulation.

| Parameter | Truth | Mean | 90% interval |
| --- | ---: | ---: | --- |
| `drift` | 1.00 | 1.010 | 0.822 to 1.198 |
| `boundary` | 1.30 | 1.327 | 1.248 to 1.414 |
| `delay` | 0.30 | 0.306 | 0.291 to 0.319 |

The last table simulates 200 new trials from each posterior draw. It compares the share of upper choices, the median
response time and the time within which 90% of responses came with the observed ones. All three observed values lie
inside their intervals, as they should when the model is right. With real data, a value outside its interval shows what
the model misses. The numbers can differ in the last digits on another processor.

## What this sample leaves out

- **A start that is not midway.** Many studies estimate a bias toward one boundary. The series for long times then needs
  the sine of a parameter, and `Functions` has no sine. The simulation would change too, because the decision time then
  depends on the boundary.
- **Parameters that vary from trial to trial.** The model gives every trial the same drift, start and delay.
- **Bayes factors.** `EstimateEvidence` does not accept a custom distribution.
- **Leave-one-out comparisons.** The fastest trial sets the upper limit on the delay. Leaving it out can allow
  delays that no draw from the full fit can represent. Reweighting those draws with `Loo()` misses that part of
  the distribution. Choose a delay prior independently of the held-out trial and refit for each omission.

This is a sample to copy, not a package. If we correct it later, your copy does not change.

## How we checked it

The [tests][model-tests] compare the C# code with answers that it did not produce. Run the same comparisons on your copy
if you change the formula.

- The log density and its slopes match an 80-digit calculation at 20 points, with u from 0.002 to 2,000. The same test
  fails the version with 11 terms, and shows that 31 or 200 terms fail as well.
- The integral of the density gives the known chance of each boundary, and the known mean and variance of the time.
- 100,000 simulated trials agree with the density for each of four sets of parameters.
- The estimates agree with numerical integration of the posterior. The F# program must print the same results.

The [reference notes][reference] give the formulas and the tolerances.

[ratcliff]: https://doi.org/10.1037/0033-295X.85.2.59
[navarro]: https://doi.org/10.1016/j.jmp.2009.02.003
[michael]: https://doi.org/10.1080/00031305.1976.10479147
[dlmf-sum]: https://dlmf.nist.gov/20.2#E1
[dlmf-product]: https://dlmf.nist.gov/20.4#E2
[model-tests]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/DiffusionModelTests.cs
[reference]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#diffusion
