# Best-fit estimates from Bayesian models

**Decision for [#1434](https://github.com/axiotypic/axiotypic-dotnet/issues/1434): add a method, and document a recipe
until then.** [Task N66](https://github.com/axiotypic/axiotypic-dotnet/issues/1536) proposes the API.
[The guide](../bayesian/Custom-models.md#find-the-best-fit-estimates) shows how to find the estimates today, in C# and
F#.

The best-fit estimates are the parameter values that make the observed data most probable. People use them to repeat a
published analysis, to compare two models with a likelihood ratio test and to get a quick first fit.

| Choice | Benefit | Cost or risk | Decision |
| --- | --- | --- | --- |
| Add a method to the library | It names each estimate, gives standard errors and checks the fit. | It can report the wrong estimates without a warning. A public method is hard to remove. | Yes |
| Document a recipe | It needs no new API. Users see every search. | Users write the ranges, the starting points and the checks. | Yes, until the method exists |
| Do neither | There is one way to fit a model. | Users do not learn that the parts already work together, or that `Converged` is not enough. | No |

## Why add a method

- **The checks are easy to leave out.** In both failures below, each search reports `Converged`. A user of the recipe
  must know to vary the starting points and the tolerance. A method does this every time.
- **The trial passed.** The issue allows a method only if it reports both failures. A [trial](#the-trial) in the test
  project reports them, and matches independent estimates and standard errors.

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

Stop the task if the method cannot pass the checks in N66. After a release, a report of wrong estimates without a warning
in a common kind of model would be a reason to restrict the method to models where the checks work.

## The trial

[`BestFitTrial`](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/BestFitTrial.cs) takes a model with ordinary
priors. It uses each prior only for the range of its parameter and for the starting points. It searches from 32 draws
from the priors, then checks the curvature at the best result.

**Accuracy.** The tolerances were set before the first comparison: 1e-5 of a standard error for an estimate, a relative
1e-4 for a standard error and 1e-8 for a log likelihood. All three models met them.

| Model | Independent answer |
| --- | --- |
| Binomial: recall that falls over time | [mpmath](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#best-fit-estimates) at 40 digits |
| Gaussian: a line, in three units | The formulas for least squares |
| Custom: a zero-inflated Poisson | mpmath at 40 digits |

**Both failures in the issue.** With 20 successes in 20 tries, the trial reports a probability of 1, marks it as an edge
and gives no standard error. For a model with a mean, a spread and group effects, it gives no estimates.

**Simulated data.** Each study has 1,000 datasets. For each dataset, a formula, a separate search or the structure of the
model says whether an estimate is at an edge or no best fit exists. The trial was right every time.

| Study | Datasets with an estimate at an edge, or no best fit |
| --- | ---: |
| Spread between results with a known error | 425 |
| Logistic regression with one predictor | 172 |
| Recall that falls over time | 200 |
| Negative binomial counts | 173 |
| Zero-inflated counts | 152 |
| Group effects | 1,000 |
| The same predictor twice | 1,000 |

No error in 1,000 datasets does not mean that there are never errors. For data like those in one study, it is consistent
with an error rate of up to about 0.3%, at 95% confidence. The models are small, with two to nine unknowns. The studies
say nothing about larger models.

To repeat the trial, run:

```shell
dotnet test --project bayesian/test/Axiotypic.Statistics.Bayesian.Tests --filter-class "*BestFit*" --output Detailed
```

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

The trial first used eight starting points. This table is the reason for 32. They are enough here because about one start
in four leads to the higher peak. In a model with a narrower peak or more parameters the share can be much smaller, and
nobody knows it in advance.

### Standard errors near an edge

A standard error from the curvature assumes that the log likelihood is close to a parabola. Take five results with a
known error of 1 each, and an unknown extra spread between them. If the best spread is 0.1, the curvature gives a
standard error of 3.19. But the log likelihood itself rules out a spread above 1.95 at the usual 95% level.

The trial marks an estimate as near an edge if the usual 95% interval, the estimate plus or minus 1.96 standard errors,
leaves the range of the parameter. In the example the interval goes far below zero, so the estimate is marked.

One study tests this rule on the spread between results. It calls a standard error misleading if the usual interval is
more than twice as long, or less than half as long, on either side as the interval from the log likelihood. Of 575
estimates inside the range, 183 had a misleading standard error. The rule marked all but four of these. It also marked
216 others. The mark therefore means "check this one", not "this one is wrong".

## What the design keeps from the trial

- **Maximize the log likelihood of the observations alone.** Refuse a model that uses `AddLogDensity`, because the
  library cannot tell whether such a term describes the data.
- **Check the curvature, not the priors.** The issue suggests refusing a model in which one parameter's prior depends on
  another parameter. That rule misses the non-centered form that `GroupEffects` uses, where each group's prior is
  `Normal(0, 1)`. The curvature catches it, because the log likelihood is flat in one direction.
- **Do not trust `Converged`.** The tolerance of `Lbfgs` is absolute, so its status depends on the units of the data. Take
  Newton steps from the best result instead. At a true peak the steps shrink to zero. At an edge they keep a length of
  about one on the unconstrained scale.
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
