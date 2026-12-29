# Best-fit estimates from Bayesian models

**Recommendation for [#1434](https://github.com/axiotypic/axiotypic-dotnet/issues/1434): document a recipe, and add no
method yet.** [The guide](../bayesian/Custom-models.md#find-the-best-fit-estimates) shows how to find the estimates with
the existing API, in C# and F#.

The best-fit estimates are the parameter values that make the observed data most probable. People use them to repeat a
published analysis, to compare two models with a likelihood ratio test and to get a quick first fit.

| Choice | Benefit | Cost or risk | Decision |
| --- | --- | --- | --- |
| Document a recipe | It needs no new API. Users see every search. | Users write the ranges, the starting points and the checks. | Yes |
| Add a method to the library | It names each estimate, gives standard errors and checks the fit. | It can report the wrong estimates without a warning. A public method is hard to remove. | Not yet |
| Do neither | There is one way to fit a model. | Users do not learn that the parts already work together, or that `Converged` is not enough. | No |

## Why there is no method yet

A trial method in the test project passed the checks that the issue set. The issue allows a method on that condition, so
the maintainer could also decide to add one. These are the reasons to wait:

1. **Nobody has asked for it.** The only known use is an example in a textbook. The regression library already covers
   linear, logistic, Poisson and mixed models, with standard errors and tests. The
   [CatchRates sample](../bayesian/samples/CatchRates/README.md#a-fit-without-priors) needs a best fit with an effect for
   each person, and that library gives it.
2. **It can be wrong without a warning.** [No check rules out a higher peak](#a-peak-that-no-search-found) that every
   search missed. The recipe has the same limit. But a method that returns named estimates with standard errors looks more
   certain than it is.
3. **Its standard errors can mislead.** They are poor [near an edge](#standard-errors-near-an-edge), where a method would
   still report them.
4. **Waiting costs little.** A method can come later without breaking anyone's code.

[The decision against a Laplace approximation](bayesian-laplace.md) does not settle this question. It rejected
approximate draws from the posterior. The trial here gives no draws.

## What would change the decision

Add a method if a user needs best-fit estimates for a model that the regression library cannot fit, and the recipe is not
enough. Start from the [design below](#a-design-for-a-method), and propose the API in a separate task.

## The trial

[`BestFitTrial`](../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/BestFitTrial.cs) takes a model with ordinary
priors. It uses each prior only for the range of its parameter and for the starting points. It searches from eight draws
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

## What the trial cannot do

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

More starts help here because about one start in four leads to the higher peak. In a model with a narrower peak or more
parameters the share can be much smaller, and nobody knows it in advance.

### Standard errors near an edge

A standard error from the curvature assumes that the log likelihood is close to a parabola. Take five results with a
known error of 1 each, and an unknown extra spread between them. If the best spread is 0.1, the curvature gives a
standard error of 3.19. But the log likelihood itself rules out a spread above 1.95 at the usual 95% level. The estimate
is not at the edge, so the trial reports this standard error without a warning.

## A design for a method

If a method is worth adding, keep these parts of the trial:

- **Maximize the log likelihood of the observations alone.** Refuse a model that uses `AddLogDensity`, because the
  library cannot tell whether such a term describes the data.
- **Check the curvature, not the priors.** The issue suggests refusing a model in which one parameter's prior depends on
  another parameter. That rule misses the non-centered form that `GroupEffects` uses, where each group's prior is
  `Normal(0, 1)`. The curvature catches it, because the log likelihood is flat in one direction.
- **Do not trust `Converged`.** The tolerance of `Lbfgs` is absolute, so its status depends on the units of the data. Take
  Newton steps from the best result instead. At a true peak the steps shrink to zero. At an edge they keep a length of
  about one on the unconstrained scale.
- **Start from draws from the priors, and from more than eight.** Report how many searches reached the best result.
- **Return a separate type.** No summary of a posterior should accept it.

It should also warn if a standard error is large compared with the distance to an edge. The trial does not.

## Questions from the issue

- **Who needs this?** A search of the issues found no request from a user.
- **Should the result give AIC and BIC?** AIC needs only the log likelihood and the number of parameters, so a method
  could give it. BIC also needs the number of observations. The recall example has five rows but 300 answers. The penalty
  for each parameter is ln(5) = 1.61 or ln(300) = 5.70. A method should not choose for the user.
- **Should a likelihood ratio test accept these fits?** No. The library cannot check that one model is a special case of
  the other. The usual reference distribution also fails if the simpler model puts a parameter at the edge of its range.
  The guide explains both conditions.
