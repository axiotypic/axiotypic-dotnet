# Shared cases for the simulation

`study-designer-simulation.json` lets any version of Study Designer check its simulation without thousands of fits. A
version in another language can copy the file alone, because it explains itself. The .NET build and tests do not need
Python. [`SharedCaseTests`](../SharedCaseTests.cs) and [`PosteriorSimulationTests`](../PosteriorSimulationTests.cs) read
the file.

| Section | What it fixes | Needs sampling |
| --- | --- | --- |
| `seeds` | The data and the analysis seed that follow from a seed, a size and the index of a study | No |
| `models` | The log density and its gradient for small datasets | No |
| `outcomes` | The counts, rates and Wilson limits that follow from finished studies | No |
| `referenceRates` | Six rates from 2,000 studies with 70 people in each group | Yes |

No section asks for the same draws from the sampler. Processors round differently, so those paths can differ.

## Where the values come from

[study_designer_simulation.py](study_designer_simulation.py) writes the file. To write it again, run this here:

```shell
uv run --locked study_designer_simulation.py
```

- **Seeds.** NumPy's `SeedSequence` and `Philox` give the random words. The first 53 bits of a word, divided by 2⁵³, are
  a probability, and mpmath turns it into a normal score with 50 digits. A probability of 0 is drawn again.
- **Models.** mpmath adds up the log densities with 50 digits. The script has its own formulas for the gradient and
  stops if a finite difference disagrees.
- **Outcomes.** The expected counts were written down first. The script counts again from the definitions and stops if
  the two disagree. It solves the quadratic equation of the Wilson interval for the limits.
- **Reference rates.** They come from the [StudyPlanning results](../../../../../../bayesian/samples/StudyPlanning/README.md#results),
  which are rounded to 0.1%. That program has its own model, but uses the same libraries.

The tolerances were set before the first comparison. A double has about 16 digits, and 1e-12 leaves room for the rounding
of a few hundred steps.

## Two kinds of uncertainty

A study whose fit is not sound has no answer, so a goal has a lowest and a highest rate. More studies do not bring these
two together. The Wilson limits add the error of the simulation, which more studies do reduce.

A claim is a success only if the true gain is above zero. So a missing fit with a true gain of zero or less cannot be a
success, and must not raise the highest rate. Two cases differ only in the true gain of one missing fit:

| Case | Lowest rate | Highest rate | Upper Wilson limit |
| --- | ---: | ---: | ---: |
| Neither missing fit has a true gain | 40% | 40% | 68.7% |
| One of the two has a true gain | 40% | 50% | 76.3% |

A fault in the program is not a missing fit. The last case expects no counts at all, and the .NET version throws.

## The rule for the reference rates

Let r be a reference rate from N = 2,000 studies, and n = 200 the number of studies in the new run. The middle of the
lowest and highest rate must be within four standard errors of r:

```text
4 √( r (1 − r) (1/n + 1/N) )
```

This treats the two runs as independent. The .NET run is not, because both use the seed 1702. Its 200 studies are the
first 200 of the 2,000, so the difference varies about 10% less than the rule assumes, and the limit is a little wide.
