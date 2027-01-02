# Best-fit estimates from Bayesian models

**Decision for [#1434](https://github.com/axiotypic/axiotypic-dotnet/issues/1434): add a method.** It is
`Model.FitMaximumLikelihood`, built for [task N66](https://github.com/axiotypic/axiotypic-dotnet/issues/1536).
It searches from several starting points, checks the best result and returns the estimates with their standard errors,
or the reason why there are none.

The best-fit estimates are the parameter values that make the observed data most probable. People use them to repeat a
published analysis, to compare two models with a likelihood ratio test and to get a quick first fit.

| Choice | Benefit | Cost or risk | Decision |
| --- | --- | --- | --- |
| Add a method to the library | It names each estimate, gives standard errors and checks the fit. | It can report the wrong estimates without a warning. A public method is hard to remove. | Yes |
| Document a recipe | It needs no new API. Users see every search. | Users write the ranges, the starting points and the checks. | No, now that the method exists |
| Do neither | There is one way to fit a model. | Users do not learn that the parts already work together, or that `Converged` is not enough. | No |

## Why add a method

- **The checks are easy to leave out.** In both failures below, each search reports `Converged`. A user of a recipe must
  know to vary the starting points and the tolerance. A method does this every time.
- **The checks pass.** The issue allows a method only if it reports both failures. This one does, and it matches
  independent estimates and standard errors. See [the evidence](#the-evidence).

There are also reasons against it. The design answers them as follows:

| Reason against | Answer |
| --- | --- |
| Every search can miss the highest peak. | Search from 32 points and report how many agree. This [does not rule it out](#a-peak-that-no-search-found), so the documentation must say so. |
| Standard errors near an edge can mislead. | [Mark each estimate near an edge](#standard-errors-near-an-edge). |
| Nobody has asked for it. The regression library covers linear, logistic, Poisson and mixed models. | None. The method serves models that the regression library cannot fit, such as the recall model in the guide. |
| A public method is hard to remove. | Start with few members. Leave out AIC, BIC, tests and intervals. |

[The decision against a Laplace approximation](bayesian-laplace.md) does not settle this question. It rejected
approximate draws from the posterior. This method gives no draws.

## What would change the decision

A report of wrong estimates without a warning in a common kind of model would be a reason to restrict the method to
models where the checks work.

## The evidence

The method uses each prior only for the range of its parameter and for the starting points. By default it searches from
32 draws from the priors, then checks the curvature at the best result.
[`FindBestFitTests`](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/FindBestFitTests.cs) holds the tests.

**Accuracy.** The tolerances were set before the first comparison: 1e-5 of a standard error for an estimate, a relative
1e-4 for a standard error and 1e-8 for a log likelihood. All three models meet them.

| Model | Independent answer |
| --- | --- |
| Binomial: recall that falls over time | [mpmath](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#best-fit-estimates) at 40 digits |
| Gaussian: a line, with data in units from 1e-8 to 1e8 | The formulas for least squares |
| Custom: a zero-inflated Poisson | mpmath at 40 digits |

**Both failures in the issue.** With 20 successes in 20 tries, the method reports a probability of 1, marks it as an edge
and gives no standard error. For a model with a mean, a spread and group effects, it gives no estimates.

**Simulated data.** For each dataset, a formula, a separate search or the structure of the model says whether an estimate
is at an edge or no best fit exists. The method is right for every dataset in the tests.

| Study | Unknowns | Datasets | With an estimate at an edge, or no best fit |
| --- | ---: | ---: | ---: |
| Spread between results with a known error | 2 | 1,000 | 425 |
| Logistic regression with one predictor | 2 | 1,000 | 172 |
| The same, with outcomes that a small gap separates | 2 | 1,000 | 1,000 |
| The same, with outcomes that overlap by a small amount | 2 | 1,000 | 0 |
| Recall that falls over time | 2 | 1,000 | 200 |
| Recall by ten people | 20 | 200 | 183 |
| Negative binomial counts | 2 | 1,000 | 173 |
| Zero-inflated counts | 2 | 1,000 | 152 |
| Counts in 24 groups with a shared slope | 25 | 200 | 93 |
| Group effects | 4 to 9 | 1,000 | 1,000 |
| The same predictor twice | 3 | 1,000 | 1,000 |
| A [curved ridge](#a-false-best-fit-on-a-curved-ridge), with or without a peak | 2 | 1,000 | 498 |

Each study also ran once on 6,000 more datasets with new seeds. The study of small overlaps then went down to a millionth
instead of 0.0001. There the method called 162 datasets flat, all with an overlap below 0.00001 standard deviations of the
predictor. Every other answer was right.

Three other seeds, which were in use while the method was written, give 1,000 datasets each. Outside the study of small
overlaps, one answer differed. It was in the study of ten people, where the method called an estimate
[almost at an edge](#estimates-almost-at-an-edge) an edge.

No error in 6,000 datasets does not mean that there are never errors. For data like those in one study, it is consistent
with an error rate of up to 0.05%, at 95% confidence. The studies say nothing about models with more than 25 unknowns.

To repeat the tests, run:

```shell
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests --filter-class "*BestFit*" --output Detailed
```

### What the trial missed

A trial in the test project came before the method. It passed its own tests. Wider tests of the same algorithm then found
these faults, which the method fixes.

| Fault in the trial | Fix |
| --- | --- |
| With data in units of 1e8, 162 of 200 fits failed. Of these, 87 gave wrong estimates without a warning, because every search stopped near its start. | Repeat a search that stopped too soon, in units that suit the curvature. |
| If the predictor separated the outcomes, the trial reported an infinite intercept as well as an infinite slope. Many intercepts fit equally well. | Check that each edge is an edge on its own. |
| If a very small gap separated the outcomes, 10 of 3,000 datasets gave finite estimates with very large standard errors. | Shorten the step that measures the curvature until two measurements agree. |
| For recall by ten people, 3 of 3,000 datasets with a best fit were called flat. | Step back from an edge until its curvature can be measured. |

### A false best fit on a curved ridge

The method itself had a fault that the other studies did not show. It reported estimates and standard errors for some
models without a best fit. The last study in the table covers it.

In one model of that study, each response has the mean `log(x) + free`. The free offset can make up for any `x` above
zero, so the responses fit equally well all along a curve. This curve is a ridge in the log likelihood. One more reading,
with a known error of 1, measures `x`. If the reading is below zero, the log likelihood rises along the ridge toward
`x = 0` and has no highest value. With a reading of -0.03 and the default settings, the method still reported that `x` was
0.00001, inside its range. The standard error was between 0.0004 and 0.002, depending on the seed.

A Newton step is straight, so on a curved ridge it lands beside the ridge. The slope back to the ridge then adds to the
curvature along it. This false curvature makes the standard errors small and the next step short. The method stopped
because that step was shorter than 0.0001 standard errors.

A short step is therefore not enough. Two more checks separate a peak from a ridge:

- **The standard errors stay the same.** The last step may change each of them by at most 5%.
- **No parameter keeps repeating its step.** On a ridge, the length of a step is the slope along the ridge times the
  standard error. If the standard errors stay the same, so do the steps. At a peak, each step is far shorter than the one
  before, until only rounding is left.

Rounding can also repeat a step, so the second check allows for it in two ways. With many parameters, a few repeat a step
by chance, but not for long. A parameter therefore counts only if it has repeated every step since the standard errors
settled. And if a step is too short to change a sum such as `1 + x`, the next step is exactly the same. A parameter
therefore does not count if its slope has not changed at all.

This table compares the method before and after the fix, on the same datasets. A separate program drew the random models,
of eight kinds. Each of their searches used one starting point.

| Datasets | Number | Wrong before | Wrong now |
| --- | ---: | ---: | ---: |
| The study, with six new seeds | 6,000 | 1,067 | 0 |
| The other eleven studies, with the same six seeds | 56,400 | 0 | 0 |
| Random models with a ridge and no peak | 155,000 | 28,169 | 7 |

In the seven datasets that are still wrong, the distance of the reading from zero is less than 0.0005 of its known
error. In six of them, the estimate is very close to the value that the log likelihood rises toward, but its standard
error is far too small. In the seventh, whose mean has `sqrt(x)`, the method puts `x` at the edge of its range, at
minus infinity. It ignores that the model needs an `x` above zero.

The fix lost none of the 29,404 correct fits to random models of the same kinds with a peak. It can lose a fit if a
response is more than a billion standard deviations from zero. Rounding then makes the steps uneven. Of 368 correct
fits to such data, 19 were lost, and 12 others were gained.

Simpler checks would not do instead:

- **A shorter limit on the last step.** With a limit of 0.0000001 standard errors, some sharp ridges still passed, and more
  than 100 of the 368 fits to very large responses were lost.
- **Only the longest step.** A parameter that has nothing to do with the ridge can settle so slowly that its step is the
  longest. It then hides the ridge. In one such model, 31 of 1,000 searches still gave a best fit.

## Known limits

### A peak that no search found

Seven readings lie in two clusters, three near 0 and four near 20. The model gives them a Student t distribution with one
degree of freedom and an unknown center. The likelihood then has one peak near 0 and a higher one near 20. If every
search ends at the lower peak, the results agree and each check passes. This table counts how often that happened, with
1,000 sets of starting points from a `Normal(0, 20)` prior.

| Starting points | Sets where every search ended at the lower peak |
| ---: | ---: |
| 4 | 322 |
| 8 | 104 |
| 16 | 10 |
| 32 | 0 |

The trial first used eight starting points. This table is the reason for the default of 32. They are enough here because
about one start in four leads to the higher peak. In a model with a narrower peak or more parameters the share can be much
smaller, and nobody knows it in advance.

### Standard errors near an edge

A standard error from the curvature assumes that the log likelihood is close to a parabola. Take five results with a
known error of 1 each, and an unknown extra spread between them. If the best spread is 0.1, the curvature gives a
standard error of 3.19. But the log likelihood itself rules out a spread above 1.95 at the usual 95% level.

The method marks an estimate as near an edge if the usual 95% interval, the estimate plus or minus 1.96 standard errors,
leaves the range of the parameter. In the example the interval goes far below zero, so the estimate is marked.

One study tests this rule on the spread between results. It calls a standard error misleading if the usual interval is
more than twice as long, or less than half as long, on either side as the interval from the log likelihood. Of 575
estimates inside the range, 183 had a misleading standard error. The rule marked all but four of these. It also marked
216 others. The mark therefore means "check this one", not "this one is wrong".

### Estimates almost at an edge

The method can report an edge if the log likelihood there is as high as at the best point, to within 0.00001. In one of
9,000 simulated datasets for ten people, the best start was 0.99998 and the method gave 1. The difference is about 0.0001
standard errors.

### A peak near the end of a curved ridge

If a curved ridge has a peak, but close to the value where the ridge ends, the method can miss it. Take the model with the
mean `log(x) + free` again. Five seeds gave the same results, both before and after the fix.

| Reading of `x` | Known error of each response | Correct answer | Answer of the method |
| ---: | ---: | --- | --- |
| 0.1 | 0.1 | 0.1, with a standard error of 1 | The same |
| 0.1 | 0.01 | 0.1, with a standard error of 1 | `FlatLikelihood` |
| 0.003 | 1 | 0.003, with a standard error of 1 | 0.003, with a standard error of 0.93 |

In the second row, the log likelihood curves more than ten million times as strongly across the ridge as along it, with
each parameter in units that suit its own curvature. The method calls that flat.

## Design choices

- **Maximize the log likelihood of the observations alone.** Refuse a model that uses `AddLogDensity`, because the
  library cannot tell whether such a term describes the data.
- **Check the curvature, not the priors.** The issue suggests refusing a model in which one parameter's prior depends on
  another parameter. That rule misses the non-centered form that `GroupEffects` uses, where each group's prior is
  `Normal(0, 1)`. The curvature catches it, because the log likelihood is flat in one direction.
- **Do not trust `Converged`.** The tolerance of `Lbfgs` is absolute, so its status depends on the units of the data. Take
  Newton steps from the best result instead. At a true peak the steps shrink to zero. At an edge they keep a length of
  about one on the unconstrained scale. On a [curved ridge](#a-false-best-fit-on-a-curved-ridge) they are short but do not
  shrink to zero.
- **Treat both forms of group effects alike.** If the observations do not use a parameter, such as the spread in the
  centered form, the result is `FlatLikelihood`, as for the non-centered form.
- **Return a separate type.** No summary of a posterior should accept it.

## Questions from the issue

- **Who needs this?** A search of the issues found no request from a user. The known use is an example in a textbook.
- **Should the result give AIC and BIC?** Not at first. The result gives the log likelihood and the number of parameters,
  so AIC is one line of code. The argument behind AIC also assumes that no parameter is at an edge. BIC needs the number
  of observations. The recall example has five rows but 300 answers. The penalty for each parameter is ln(5) = 1.61 or
  ln(300) = 5.70. A method should not choose for the user.
- **Should a likelihood ratio test accept these fits?** No. The library cannot check that one model is a special case of
  the other. The usual reference distribution also fails if the simpler model puts a parameter at the edge of its range.
  The guide explains both conditions.
