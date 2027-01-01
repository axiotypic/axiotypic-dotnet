# Axiotypic.Statistics.Regression

Regression describes how the average of an outcome (the *response*) changes with other variables (the *predictors*).
Choose the model according to what you observe in each row.

| Response | Method on `GeneralizedLinearModel` | What `PredictMean` returns |
| --- | --- | --- |
| A measurement such as a score | [`FitGaussian`][fit-a-gaussian-model] | The mean score |
| Successes in a known number of trials | [`FitBinomial`][fit-logistic-regression] | The probability of success on one trial |
| A count such as calls in an hour | [`FitPoisson`][fit-poisson-regression] | The expected count for the given exposure |

Start with a [model
specification](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Modeling/README.md).
It pairs the response with a design matrix, one row per observation and one column per coefficient. The formula sets the
columns. Multiplying each column by its coefficient and adding the results gives the *linear predictor*. An *offset*
adds a known contribution to it. The *link* tells you which quantity the linear predictor describes. The three models
above use the mean itself, the log odds of success and the logarithm of the expected count.

`GeneralizedLinearModel.Fit(spec)` chooses the method from the response. Its `FitResult<RegressionFit>` holds a fit or
the [reason the fit failed][handle-a-failed-fit]. Use `FitGaussian` to get Gaussian prediction intervals and nested F
tests. Use `FitBinomial` or `FitPoisson` to control iteration. You can [print the
result][fit-a-gaussian-model-print-a-fit] in each case. If a row stands for several observations or is more precise than
another, [give the rows weights][weight-the-rows]. For positive measurements, or a probit model, [choose another link or
variance law][choose-a-link]. If counts vary more than the model says, [allow for extra
variation][allow-for-extra-variation]. You can also [find the dose for a response][find-a-dose]. For intercepts or slopes
that vary by group, see [mixed-effects models][fit-a-mixed-model].

You can [save a fit][save-a-fit] or [a mixed-effects fit][save-a-mixed-model] and load it later. Encode new rows with
`fit.Schema.Transform(frame)`. A separately [saved
schema](https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/save-a-schema.html) can encode the same values, but
a fit accepts only rows from its own schema. For a program that only predicts, [make a small
file][save-a-fit-make-a-small-file-for-predictions].

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The [installation
guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app) shows how.

## Guides

The documentation site has guides with examples in C# and F#. The examples are programs in
[numerics/samples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples).

- [Fit a Gaussian model][fit-a-gaussian-model] fits a line to measurements and prints the result.
- [Predict and test][predict-and-test] gives intervals for means and new observations, and tests coefficients.
- [When rounding could change a test][rounding-in-tests] says what a fit does about lost digits.
- [Plan a test of a term][plan-a-test] chooses the number of rows before you collect data.
- [Choose standard errors][choose-standard-errors] allows for unequal variances, groups of rows and neighboring periods.
- [Fit logistic regression][fit-logistic-regression] models the probability of success.
- [Check a logistic regression][check-a-logistic-regression] compares the model with its rows and ranks smaller models.
- [Run logistic regression from an analysis plan][run-an-analysis-plan] fits a study and compares it with a replication.
- [Fit Poisson regression][fit-poisson-regression] compares rates of events.
- [Give the rows weights][weight-the-rows] covers frequencies and precisions.
- [Choose another link or variance law][choose-a-link] fits positive measurements and probit models.
- [Allow for extra variation][allow-for-extra-variation] corrects the standard errors of counts that vary too much.
- [Find the dose for a response][find-a-dose] gives a dose and its uncertainty.
- [Fit correlated observations][fit-correlated-observations] uses a known covariance matrix of the errors.
- [Bootstrap a fit][bootstrap-a-fit] covers nested tests, and intervals from rows or blocks.
- [Permutation tests of nested models][permutation-tests] shuffles the outcomes of a randomized study.
- [Estimate contrasts of an aliased design][estimate-aliased-contrasts] answers what the data can when a column repeats
  others.
- [Handle a failed fit][handle-a-failed-fit] explains each reason for a failure.
- [Control and cancel a fit][control-a-fit] records the settings of a fit and stops a long one.
- [Save and load a fit][save-a-fit] also makes a small file for predictions.
- [Fit a mixed-effects model][fit-a-mixed-model] lets intercepts and slopes vary by group.
- [Mixed models of counts][mixed-models-of-counts] covers adaptive quadrature, overestimated variation, standard
  errors, several starting points and groups that separate the answers.
- [Test a mixed-effects model][test-a-mixed-model] covers the Satterthwaite and Kenward-Roger tests, and the bootstrap.
- [Save and load a mixed-effects fit][save-a-mixed-model] says what the file keeps and reveals.
- [Estimation and limits of mixed models][limits-of-mixed-models] covers very large offsets, the solver and sparse
  models.

[fit-a-gaussian-model]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-a-gaussian-model.html
[fit-logistic-regression]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-logistic-regression.html
[fit-poisson-regression]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-poisson-regression.html
[handle-a-failed-fit]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/handle-a-failed-fit.html
[fit-a-gaussian-model-print-a-fit]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-a-gaussian-model.html#print-a-fit
[weight-the-rows]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/weight-the-rows.html
[fit-a-mixed-model]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-a-mixed-model.html
[save-a-fit]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/save-a-fit.html
[save-a-mixed-model]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/save-a-mixed-model.html
[save-a-fit-make-a-small-file-for-predictions]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/save-a-fit.html#make-a-small-file-for-predictions
[predict-and-test]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/predict-and-test.html
[rounding-in-tests]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/rounding-in-tests.html
[plan-a-test]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/plan-a-test.html
[choose-standard-errors]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/choose-standard-errors.html
[choose-a-link]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/choose-a-link.html
[allow-for-extra-variation]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/allow-for-extra-variation.html
[find-a-dose]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/find-a-dose.html
[fit-correlated-observations]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/fit-correlated-observations.html
[check-a-logistic-regression]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/check-a-logistic-regression.html
[run-an-analysis-plan]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/run-an-analysis-plan.html
[bootstrap-a-fit]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/bootstrap-a-fit.html
[permutation-tests]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/permutation-tests.html
[estimate-aliased-contrasts]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/estimate-aliased-contrasts.html
[control-a-fit]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/control-a-fit.html
[mixed-models-of-counts]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/mixed-models-of-counts.html
[test-a-mixed-model]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/test-a-mixed-model.html
[limits-of-mixed-models]: https://axiotypic.github.io/axiotypic-dotnet/guides/regression/limits-of-mixed-models.html
