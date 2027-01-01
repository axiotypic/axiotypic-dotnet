# Should the sampling check read the log density?

**The agreed rule says to keep the present check.** `CheckSampling()` compares R-hat and two effective sample sizes
(ESS) with a limit for each parameter and each `Deterministic` output, but not for the log density of the draws. We
ran 7,100 fits to see what it misses. Among the fits that pass today, a check of the log density would warn on 1 of 72
from models that are hard to sample. The rule needed at least 8.

[The plan](Protocol.md) fixed the models, the counts and the rule before the run.
[Issue 2136](https://github.com/axiotypic/axiotypic-dotnet/issues/2136) holds the decision.

## What the rule needed, and what we found

Only fits that pass every present check count here. If a fit fails already, one more warning changes nothing.

| Question | The rule needs | We found | Met |
| --- | --- | --- | --- |
| Does it find hard fits that pass today? | A lower 95% limit of at least 5%, so a warning on 8 of 72 | 1 of 72, lower limit 0.07% | No |
| Does it find built fits that pass today with wrong values? | At least 10 such fits, a warning on more than half, and [more often than on accurate fits of the same variant](Protocol.md#the-rule) | No such fit | No |
| Does it rarely warn on sound fits? | An upper 95% limit of at most 2%, so up to 70 of 4,264 | 3 of 4,264, upper limit 0.18% | Yes |

The rule needed a yes to the third question and to one of the first two. The extra check would raise few false alarms,
but it would also find almost nothing new.

## Hard models

The present check already fails 1,828 of the 1,900 fits of hard models. The log density warns on 1,049 of those, so it
is the weaker of the two checks here. These are the cases with a fit that passes today:

| Case | Variant | Fits | Pass today | Of those, the log density warns |
| --- | --- | ---: | ---: | ---: |
| two-answers | original | 100 | 18 | 0 |
| two-modes | original | 100 | 13 | 0 |
| exponentials-close | original | 100 | 13 | 0 |
| heavy-tail | original | 100 | 9 | 1 |
| sign-flip | fix | 100 | 9 | 0 |
| sign-flip | original | 100 | 6 | 0 |
| exponentials-close | fix | 100 | 3 | 0 |
| weak-rates | original | 100 | 1 | 0 |

The first two models have two peaks. We repeated their 31 passing fits, and in each one all four chains had settled at
the same peak. The chains then agree with each other about the parameters and about the log density, so neither check can
show the other peak.

## Models built to favor the log density

In the first two cases, 50 values share one scale that no parameter or output names. Each value hides a slow change of
the scale behind its own noise. The log density does not. The third case starts after only 5 warm-up steps.

| Case | Variant | Fits | Pass today | Of those, the log density warns | Have wrong values | Of those, fail today |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| two-widths | 1.25 | 100 | 100 | 2 | 0 | |
| two-widths | 1.5 | 100 | 88 | 75 | 0 | |
| two-widths | 1.75 | 100 | 0 | | 28 | 28 |
| two-widths | 2 | 100 | 0 | | 67 | 67 |
| shared-scale | 3 | 100 | 0 | | 53 | 53 |
| shared-scale | 5 | 100 | 0 | | 21 | 21 |
| shared-scale | 10 | 100 | 0 | | 4 | 4 |
| brief-warm-up | 5-steps | 100 | 100 | 0 | 0 | |

- **The present check fails all 173 fits with wrong values.** The energy check (E-BFMI) warns on 172 of them, and R-hat
  on 156. The log density also warns on all 173, so it adds nothing there.
- **With a width of 1.5, the log density warns on 75 of the 88 passing fits, and none of them counts as wrong.** About
  0.4% of their values were outside a tolerance. That share was 0.3% in the 13 passing fits without a warning, and 0.1%
  in the model with one width.
- **Naming the shared quantity gives the same warning.** We added the sum of squares of the 50 values to this model as a
  `Deterministic` output. The present check then failed 86 of 100 fits, where it had failed 12. On the 14 that passed,
  the log density did not warn either.

So a warning about the log density can be right about the log density and still say little about the values that a
reader uses. If you need a quantity that depends on all the values together, name it. The present check then covers it.

## Sound models

Of 4,300 fits of sound models, 4,264 pass today. The log density warns on three of those, one each from `omitted-group`,
`many-groups` and `healthy` with one chain. In all three its R-hat is just above the limit of 1.01, between 1.012 and
1.018, and both its sample sizes are large enough.

## What this does not show

- **We could not test a warning on wrong fits that pass.** The built models gave no such fit. A model could exist in
  which the values are wrong, every present check passes, and only the log density warns. We did not find one.
- **Another computer can give other counts.** We ran the fits on Ubuntu 24.04 on x64, with .NET SDK 11.0.101 and runtime
  11.0.1. Fits repeated there were identical. A reviewer ran `heavy-tail` on macOS on Arm64, and the log density warned
  on 6 of 14 passing fits, where our run has 1 of 9. The rule applies to the run in [fits.csv](fits.csv).
- **Few hard fits passed.** The plan expected about 130, and we got 72. The upper 95% limit of the share with a warning
  is 6.4%, so the true share for these models could be above 5%. The plan says that an unclear result keeps the present
  check.
- **Hard does not mean wrong.** We have no exact answers for the hard cases, so some of the 72 passing fits may be
  accurate.
- **We chose the cases, and they are small.** Most have fewer than 60 parameters. The shares describe these models, and
  not the models that people fit.

## Repeat it

[fits.csv](fits.csv) has a line for each fit of the run that counts. This command prints its counts for all 71 cases and
applies the rule:

```shell
dotnet run --file docs/bayesian-log-density/Study.cs -c Release -- report docs/bayesian-log-density/fits.csv
```

`NaN` in the last column of the file means that we have no exact answer for that model.

To run the fits again, write them to another file. They took 37 minutes on four cores. On another computer, expect
different counts:

```shell
mkdir artifacts
dotnet run --file docs/bayesian-log-density/Study.cs -c Release -- fits 4001 100 > artifacts/log-density-fits.csv
dotnet run --file docs/bayesian-log-density/Study.cs -c Release -- report artifacts/log-density-fits.csv
```
