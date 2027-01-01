# Plan: should the sampling check read the log density?

`CheckSampling()` compares R-hat and two effective sample sizes with a limit, for each parameter and each
`Deterministic` output. It does not do this for the log density of the draws. This plan sets out how
[issue 2136](https://github.com/axiotypic/axiotypic-dotnet/issues/2136) decides whether it should. It fixes the models,
the counts and the rule before the fits that count.

**Status: proposed.** The maintainer has not agreed to the rule yet, and no fit that counts has run.

## The question

A warning about the log density is worth having if it finds bad fits that pass today. It costs something if it stops
good fits that pass today. So only fits that **pass every present check** matter here. If a fit fails already, one more
warning changes nothing.

**"Today" is version 0.27.** In that version a fit with one chain could pass. Later versions
[never pass one](../../bayesian/Convergence.md#explore-with-one-chain), so a new warning cannot stop it from passing. One
of the 43 sound cases below has one chain. It still counts. The warning would show in its findings, and we chose the
numbers in this plan with it. The report says that it uses the rule of version 0.27. Later versions also
[never pass a fit with fewer than 20 warm-up steps](../../bayesian/Convergence.md#give-warm-up-enough-steps). One of the
built cases has 5, and it still counts for the same reason.

## The fits

[Study.cs](Study.cs) fits each of the 71 cases in [Cases.cs](Cases.cs) to 100 datasets of its own. The first case gets
datasets 4001 to 4100, the next one 4101 to 4200, and so on up to 11100. The number of a dataset sets its data and the
random numbers of the sampler, so no two fits share either. The diagnosis trial did not use these numbers. Unless a case
says otherwise, a fit has four chains, 500 warm-up steps, 1,000 draws for each chain and the default settings. The log
density gets the default limits for a quantity. It warns if rank R-hat is above 1.01, or if the bulk or tail effective
sample size (ESS) is below 100 for each chain.

| Group | Cases | What they are |
| --- | ---: | --- |
| Hard | 19 | Models from the [diagnosis trial](../bayesian-diagnosis/README.md) that are known to cause sampling trouble |
| Sound | 43 | Their fixes, models that suit the sampler but not their data, and larger models without a fault |
| Built | 8 | Models written for this study, in which the log density should show trouble best |
| Named | 1 | A built model that also names the sum of squares as an output |

- **A model can be wrong for its data and still be sound here.** For example, a Poisson model for counts that vary too
  much is easy to sample. A warning about the sampler would be a false alarm.
- **Two fixes count as hard.** The trial found that they do not make the model easy to sample.
- **Two cases are left out.** The planet's orbit needs special starting points. The published golf data are not in this
  repository.
- **The built models have exact answers.** Each has 50 values that share one unnamed scale, or start after only 5
  warm-up steps. A value is wrong if its mean is off by more than 0.05 standard deviations, its 95th percentile by more
  than 0.15, or its chance of exceeding the 97.5th percentile by more than 1 percentage point. These are the tolerances
  of [the R-hat decision](https://github.com/axiotypic/axiotypic-dotnet/issues/949). A fit is wrong if more than 1 in 20
  of its values are.

## The rule

Check the log density by default only if **both** statements hold. Otherwise keep the present check.

1. **It finds trouble.** Either of these is enough:
   - Among the hard fits that pass today, the log density warns on enough of them that the lower 95% limit of the share
     is at least 5%.
   - At least 10 fits of built models pass today with wrong values. The log density warns on more than half of those, and
     it warns on them more often than on the accurate fits of the same variants. If each variant spread its warnings
     over its passing fits at random, the chance of at least as many on wrong fits must be at most 5%.
2. **It raises few false alarms.** Among the sound fits that pass today, the upper 95% limit of the share with a warning
   is at most 2%.

Both limits are one-sided exact binomial limits. The chance is the exact one-sided test of Mantel and Haenszel. It
compares fits only within a variant, because a harder variant can have more wrong fits and more warnings at once. If the
result is unclear, the present check stays.

[Report.cs](Report.cs) applies the rule only to the complete run, with each planned fit once. For any other file it
prints the tables and says that they are exploratory.

The development fits suggest that about 130 hard fits and 4,000 sound fits will pass today. The first statement would
then need a warning on 12 of the hard fits, or 9%. The second would allow a warning on up to 65 of the sound fits.

A warning on a built fit whose values are right does not count as a find. We made those models to favor the log
density, so a warning alone would only show that we succeeded.

## What we saw before writing the rule

We ran seven development datasets, 3001 to 3004 and 3101 to 3103, to test the program. We also ran 24 fits for each of
five versions of the model with two widths. These fits shared random numbers across cases, which the plan no longer
does. None of them count, but they shaped the plan.

- The log density alone warned on none of the 9 hard fits that passed, and on none of the 282 sound fits that passed.
- With widths of 1 and 1.5, it alone warned on 20 of the 21 passing fits. Their values were about as accurate as those
  of the model with one width. The ESS of the log density was typically 359, just under the limit of 400.
- With widths of 1 and 1.75 or 2, more values were wrong. The present check failed all 48 fits.

So we expect the rule to keep the present check. The first statement has a part about wrong values because the second
result made us ask whether such a warning means that values are wrong.

## Limits of this plan

- **The groups are labels.** A hard model can give an accurate fit, and we have exact answers only for the built models.
- **The models are small.** Most have fewer than 60 parameters.
- **We chose the cases.** The shares and their limits describe these models, and not the models that people fit.

## Run it

```shell
dotnet run --file docs/bayesian-log-density/Study.cs -c Release -- fits 4001 100 > docs/bayesian-log-density/fits.csv
dotnet run --file docs/bayesian-log-density/Study.cs -c Release -- report docs/bayesian-log-density/fits.csv
```

The fits take about 35 minutes on four cores.
