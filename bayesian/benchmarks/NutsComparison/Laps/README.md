# Many short chains with LAPS

Keep this sampler out of the library for now. On four cores it took 3.8 to 15 times as long as NUTS on the seven models
here. NUTS also gave 3.5 to 67 times as much information per gradient call. LAPS would need 10 to 102 cores to finish
before NUTS finishes its warm-up. The [results](#results) give the figures for each model.

The Late Adjusted Parallel Sampler (LAPS) of [Robnik and Seljak][paper] runs hundreds of short chains and keeps the last
point of each one. It suits hardware that can run hundreds of chains at once. [Issue
676](https://github.com/axiotypic/axiotypic-dotnet/issues/676) deferred this kind of sampler, and this trial tests that
decision on processors.

Run both parts from the repository root.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Laps/Run.cs -c Release --
dotnet run --file bayesian/benchmarks/NutsComparison/Laps/Run.cs -c Release -- --switch
```

## Method

[LapsSampler](../LapsSampler.cs) runs two phases. All chains share one step size and one momentum scale, which come from
averages over the chains.

1. **Unadjusted phase.** Each step costs one gradient call. The speed of every chain stays fixed and only its direction
   changes (equations 2 and 21 to 26). No step is tested for accuracy, so the draws have a small bias. The step size
   follows an estimate of that bias (equations 8 and 18). The phase ends when the average square of every coordinate
   settles (equations 10 and 11) or after 500 steps.
2. **Adjusted phase.** Each chain makes 16 proposals of 15 steps, at two gradient calls per step. A Metropolis test
   accepts or rejects each proposal, which removes the bias (appendix F). The step size doubles, halves or bisects until
   the average acceptance is within 0.03 of 0.7, and then stays fixed (section 5.1).

The paper and the authors' code, [BlackJAX 1.7.1][blackjax], differ in five places. The `LapsRules` option selects one
set or the other. Under either set this code follows BlackJAX in two more details. It keeps each change of the step size
between 0.3 and 3 times, and halves the step after a value that is not finite.

| Rule | Paper | BlackJAX 1.7.1 |
| --- | --- | --- |
| Target variance of the energy error, for a loss D | 4b^1.5 / (1 + √b)², where b = 0.025 D | 0.1 D^(3/8) |
| Switch when, over the last 100 steps | standard deviation / mean < 0.01 | variance / mean² < 0.01 |
| Momentum scale over the size of the target | 2 | 1.9 |
| Positions in the loss D | centered on their mean | not centered |
| First step | adds noise to the direction | adds none |

The second row matters most. A variance ratio of 0.01 is a standard deviation ratio of 0.1, so the code accepts ten
times as much variation as the paper.

## Protocol

Compare 512 LAPS chains under the BlackJAX rules with NUTS at its defaults: four chains, 500 warm-up transitions, 1,000
draws and target acceptance 0.9. Both use four workers. Seeds 5000 to 5031 cover each cheap model and 5000 to 5007 cover
the two regressions. Discard seed 4999, which pays for compilation.

- **Calls.** Count NUTS evaluations of the log density and gradient in a separate run with the same draws. For LAPS,
  use a nominal count per chain of one start, one call per unadjusted step and 30 per adjusted proposal. Retrying a
  start can add calls. A nonfinite position or an early stop can save calls.
- **Independent draws.** The average of n independent draws has an expected squared error of variance / n. Take the
  squared error of each estimate against its reference, divide by the variance, and average over quantities and seeds.
  One over that average is the number of independent draws with the same error (equation 12). The paper judges the
  averages of squares, so the ratios here use those.
- **References.** Use exact values for the normals and funnels. For the two regressions use a NUTS fit with eight chains
  of 10,000 draws and other seeds. These references have a small error of their own.
- **Break-even cores.** Estimate NUTS warm-up calls by subtracting the leapfrog steps in retained transitions from
  total calls and dividing by the chain count. Divide the nominal LAPS calls across all chains by that estimate.
  This estimates how many cores LAPS needs to finish before a NUTS chain makes its first draw. It assumes that
  LAPS speeds up in proportion to the cores, which favors LAPS.

[LapsProblem](../LapsProblem.cs) defines the models. They are independent normals in 2 and 50 dimensions, the rotated
normal and both funnels from the [NUTS comparison](../../../../docs/bayesian-nuts/Comparison.md), the pooled radon
regression, and a logistic regression on 1,000 simulated rows with 30 group intercepts and 37 parameters.

## Results

The [comparison records](results.jsonl) hold each seed and the summary of each model. SDK 11.0.101 ran on .NET 11.0.1,
Ubuntu 24.04, x64, with four logical processors. Times are medians. The number after each name counts its coordinates.

| Model | NUTS ms | LAPS ms | Time ratio | NUTS calls | LAPS calls | Break-even cores |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Independent, 2 | 3.5 | 51.7 | 15 | 32,632 | 310,336 | 83 |
| Rotated, 2 | 8.7 | 41.2 | 4.7 | 106,318 | 312,912 | 34 |
| Independent, 50 | 49.6 | 385.0 | 7.8 | 184,319 | 360,528 | 10 |
| Noncentered funnel, 10 | 8.4 | 118.8 | 14 | 43,395 | 302,080 | 77 |
| Centered funnel, 10 | 39.4 | 267.7 | 6.8 | 298,097 | 502,272 | 26 |
| Pooled radon, 3 | 222.8 | 1,920.3 | 8.6 | 34,170 | 308,800 | 102 |
| Grouped logistic, 37 | 1,368.4 | 5,234.9 | 3.8 | 100,438 | 410,624 | 40 |

The next table gives independent draws. The information ratio divides NUTS draws per call by LAPS draws per call, for
squares. A ratio above one favors NUTS.

| Model | NUTS, squares | LAPS, squares | NUTS, means | LAPS, means | Information ratio |
| --- | ---: | ---: | ---: | ---: | ---: |
| Independent, 2 | 1,482 | 405 | 2,195 | 617 | 35 |
| Rotated, 2 | 707 | 547 | 418 | 435 | 3.8 |
| Independent, 50 | 1,738 | 509 | 6,554 | 527 | 6.7 |
| Noncentered funnel, 10 | 1,202 | 543 | 6,130 | 457 | 15 |
| Centered funnel, 10 | 35 | 17 | 12 | 81 | 3.5 |
| Pooled radon, 3 | 4,451 | 600 | 4,257 | 585 | 67 |
| Grouped logistic, 37 | 2,907 | 399 | 4,373 | 372 | 30 |

LAPS worked as intended on every model except the centered funnel. If all 512 last points were exact and independent,
the LAPS columns would read 512. The six other figures for squares lie between 399 and 600, all within 2.3 standard
errors of 512. The largest gap is on the logistic regression, so a small remaining bias there is possible.

The cost comes from repeating the approach to the target in every chain. Each LAPS chain spent about 590 to 800 calls on
these six models and gave one draw. NUTS pays for its warm-up four times and then takes 4,000 draws.

### Centered funnel

Neither method is reliable here. The first coordinate ω should fall below −3 in 15.87% of draws and below −6 in 2.28%.

| Method | Below −3 | Below −6 | Seeds with a warning |
| --- | ---: | ---: | ---: |
| NUTS | 6.18% | 0.17% | 28 of 32 |
| LAPS | 8.45% | 0.00% | 32 of 32 |

The NUTS warning is a divergence in a retained draw. The LAPS warning is a run that reached 500 unadjusted steps or
never reached the target acceptance. LAPS estimated the mean of ω better than NUTS did, and its square worse. The
noncentered form of the same model gave both methods the right frequencies and no warnings.

### Switching rule

The [switching records](switch.jsonl) count how often the unadjusted phase ended before its limit of 500 steps. The
larger runs used 1,024 chains for the two regressions and 4,096 for the others.

| Model | Paper, 256 chains | BlackJAX, 256 chains | Paper, larger | BlackJAX, larger |
| --- | ---: | ---: | ---: | ---: |
| Independent, 2 | 0 of 6 | 6 of 6 | 0 of 3 | 3 of 3 |
| Rotated, 2 | 0 of 6 | 6 of 6 | 3 of 3 | 3 of 3 |
| Independent, 50 | 0 of 6 | 5 of 6 | 0 of 3 | 3 of 3 |
| Noncentered funnel, 10 | 0 of 6 | 6 of 6 | 0 of 3 | 3 of 3 |
| Centered funnel, 10 | 0 of 6 | 0 of 6 | 0 of 3 | 3 of 3 |
| Pooled radon, 3 | 2 of 4 | 4 of 4 | 2 of 2 | 2 of 2 |
| Grouped logistic, 37 | 0 of 4 | 4 of 4 | 0 of 2 | 2 of 2 |

The published rule rarely switched. The average square of n independent normal draws varies by about √(2 / n) of its
value. That is 9% for 256 chains and 2% for 4,096, both above the published limit of 1%. Successive steps are alike, so
the variation over 100 steps can be smaller, and the rule did switch in 7 of 57 runs. The limit in the code is 10%, and
it switched in 50 of 57. If the rule never triggers, the adjusted phase begins after 500 steps. Reaching that
limit gives no assurance that the chains have converged.

A switch does not show that the chains have reached the target. With 4,096 chains the centered funnel switched on all
three seeds under the BlackJAX rules. The average squared error at the end was still about 186 times that of exact
draws.

## Checks

[The tests](../../../test/Axiotypic.Statistics.Bayesian.Tests/Sampling/LapsSamplerTests.cs) compare the change of
direction with a separate numerical solution of equation 2, and the gradients with finite differences. They check that
exact draws stay exact after a proposal with a large step, that chains from wide starts reach known second moments, and
that one and four workers give the same draws. Each of four deliberate faults failed at least one test: accepting every
proposal, halving the energy change, leaving out part of it, and changing the formula for the direction.

## Limits

- This is a new implementation from the paper and from the constants in BlackJAX. We did not compare its draws with
  BlackJAX output.
- The model evaluates one position at a time. Evaluating many chains together with vector instructions, or on a graphics
  processor, could cut the LAPS times. It would not change the call counts.
- BlackJAX uses a more accurate integrator above 200 coordinates. This code does not, and the largest model has 50.
- We tried one chain count and one length for the adjusted phase in the cost comparison. Other settings could cost less.
- The break-even counts are estimates from call counts. We did not run on more than four cores.

## Decision

Keep the sampler deferred. Look again if the library can evaluate many positions at once, or if users fit models whose
NUTS warm-up is too slow on machines with many cores. A public version would also need three things. It needs a choice
between the two switching rules, with evidence. It needs a check of convergence that works with one draw per chain,
because R-hat, effective sample size and the energy diagnostic all need several. It needs a warning when the first phase
reaches its limit or the step size never settles.

[paper]: https://arxiv.org/abs/2601.16696v1
[blackjax]: https://pypi.org/project/blackjax/1.7.1/
