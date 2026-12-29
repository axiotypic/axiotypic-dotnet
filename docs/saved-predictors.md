# Saved predictors for regression models

A program that serves predictions has a simple job. It loads a fitted model, passes in named columns, and gets back a
mean and an interval for each row. A saved frequentist fit can nearly do this today. A saved Bayesian fit cannot,
because its file holds the draws but not the formula that turns them into a prediction.

This page proposes one small file for that job, and one class that reads it. Bayesian regressions, linear and
generalized linear models, and mixed models would all export to it. The full files stay as they are, for diagnostics,
updates and model comparison. The names of new types and members are provisional.

Some words used below:

- A **draw** is one plausible set of values for all the parameters of a model. A Bayesian fit gives thousands of them,
  and the spread of the draws shows the uncertainty.
- The **linear predictor** is the sum of each column times its coefficient, plus any offset and group effects. The
  **inverse link** turns it into a mean, for example log odds into a probability.
- A **group effect** is how far one group, such as one school, lies from the average.
- A **predictor** is a fitted model reduced to what a prediction needs.

## What works today

| Saved file | Says how to predict | Input | Uncertainty for new rows |
| --- | --- | --- | --- |
| Gaussian fit | Yes | An encoded design | Intervals for the mean and for a new observation |
| Logistic or Poisson fit | Yes | An encoded design | No direct method. A caller can make a contrast from each row and apply the inverse link to its limits. |
| Mixed fit | Yes | An encoded design, and mapped groups for each block | None that includes the group effects |
| Bayesian posterior | No | The caller writes the formula, or declares the model again | Every draw |
| `FittedFrameRidge` | Yes | A data frame | None |

After a reload, there are [two ways to predict](../bayesian/Saved-draws.md) from a posterior. Both leave work, and risk,
with the caller.

- **By hand.** The caller multiplies the saved coefficients and group effects by the encoded rows. The file does not
  name the family, the link or the offset, so nothing checks the formula.
- **With the model declared again.** The library checks names, sizes, transforms, schemas and group keys. It does not
  check the likelihood.

A trial on simulated data showed what this costs. [How we measured](#how-we-measured) describes the setup.

1. **A wrong model can pass.** We saved the draws of a logistic model. We then declared a Poisson model with the same
   parameters and used the saved draws. There was no error. The first mean was 1.109, and the right one was 0.508.
2. **A declared model also predicts its training rows.** One new row took 25 ms with 200 training rows and 224 ms with
   2,000. By hand it took about 0.4 ms with either.
3. **A trimmed file fits only the first way.** `Keep` can drop everything that a prediction by hand does not use. The
   declared model then fails, because it needs every parameter.
4. **A new group needs invented data.** Without the training rows, the caller must make up responses and priors to
   declare a model that can draw effects for an unseen group.
5. **No call returns only the mean and limits of every row.** For 100 rows the draws took 12 ms. `Summaries` took
   another 37 ms, because it also calculates convergence diagnostics. Two calls to `Quantile` for each row took 8 ms.

## Why a new file

The obvious way to a smaller file is to remove the diagnostics. That saves little. In the trial, the sampler statistics
were 2.4% of the file. The draws took almost all the rest.

| Form | Bytes |
| --- | ---: |
| Full posterior | 6,856,824 |
| Only the 103 values that a prediction for a known group needs, with `Keep` | 3,463,768 |
| Proposed file, 8 bytes for each number | 3,394,192 |
| Proposed file, 4 bytes for each number | 1,698,192 |
| Mixed model fitted to the same data by maximum likelihood | 3,208 |

A prototype wrote the two proposed files. They also hold what new groups need, which adds only three values to each
draw. So the reason for a new file is mostly safety and ease of use, and the smaller size comes second.

| Option | For | Against |
| --- | --- | --- |
| Drop parts of `axiotypic.posterior` | No new format | The reader promises updates and diagnostics, and would have to refuse them. The file still does not say how to predict. |
| A file for Bayesian models alone | Smallest change | A program that serves both kinds of model needs two loaders and two sets of calls. |
| **One file for all regressions** (proposed) | One loader. A program can change from one kind of fit to another. It references only Modeling, and none of the packages that fit models. | Modeling gains prediction code. The file must say which kind of uncertainty it holds. |
| ONNX | Runs outside .NET | It suits one number for each row. Our [subset](machine-learning-execution.md) leaves out posterior draws. |

One file works because these models share almost everything. Each has a schema, a family, a link, an offset rule and
coefficients. They differ in how many sets of coefficients they have. A frequentist fit has one set, and perhaps a
covariance. A Bayesian fit has one set for each draw.

Machine learning models keep their own files. A tree or a pipeline has nothing in common with this layout beyond the
container, and those files are made for prediction already.

## Create a predictor

The model creates the predictor, because it knows which draws are the coefficients. The caller does not repeat any of
it.

```csharp
var compiled = model.Compile();
var fit = compiled.Sample(new NutsOptions(123));
var predictor = compiled.ToPredictor(fit, "attended");
predictor.Save(stream);

var frequentist = GeneralizedLinearModel.Fit(spec).GetFitOrThrow().ToPredictor();
```

```fsharp
let compiled = model.Compile()
let fit = compiled.Sample(NutsOptions(123UL))
let predictor = compiled.ToPredictor(fit, "attended")
predictor.Save stream

let frequentist = GeneralizedLinearModel.Fit(spec).GetFitOrThrow().ToPredictor()
```

Today `Observe` combines the parts of a regression into one expression and forgets them. It must keep them with the
response: the specification without its rows, the coefficients, the group effects, the standard deviation and any
additional predictor. `ToPredictor` then evaluates each part once for each draw. It does not matter whether a
coefficient is a parameter or the result of a calculation.

**What can become a predictor.** Version 1 takes a response that `Observe` declared from a `RegressionSpec`, so it is
Gaussian, binomial or Poisson.

- A Gaussian standard deviation must be common to all rows.
- An additional predictor is refused, because the library cannot calculate it for new rows.
- Draws from the prior and imported draws are refused.
- The rest of the model can hold anything. A second response or an unrelated parameter is left out.

A refusal is a `NotSupportedException` that names the part.

**Check the result before returning it.** `ToPredictor` predicts up to 1,000 of the training rows, evenly spaced, with
the model and with the new predictor. It compares the linear predictor in every draw. A difference above one thousandth
of the posterior standard deviation in that row is an error. This finds a mistake in our own code, and it finds a number
that does not fit in 4 bytes. It also calculates the saved group effects again from the numbers that it keeps for new
groups. The training rows do not enter the file.

**Fits from a file.** A reloaded posterior also works, after the caller declares the model again. The usual checks
apply, and the predictor records that nothing proved the model to be the fitted one. A reloaded frequentist fit works
without the model. Its file has the kind of offset but not the name of the column, so the caller gives that name.

**Leave out the covariance.** A frequentist fit needs its covariance only for intervals, and the size grows with the
square of the number of columns. In the trial, a logistic fit with 100 predictors had a file of 173,520 bytes, and its
coefficients took 808 of them. An option of `ToPredictor` leaves the covariance out.

## Predict

```csharp
var predictor = RegressionPredictor.Load(stream);
double[] means = predictor.Predict(frame);
var known = predictor.PredictIntervals(frame, level: 0.9);
var mixed = predictor.PredictIntervals(frame, level: 0.9, new PredictionOptions { UnseenGroups = UnseenGroups.Draw(seed: 7) });
```

```fsharp
let predictor = RegressionPredictor.Load stream
let means = predictor.Predict frame
let known = predictor.PredictIntervals(frame, level = 0.9)
let mixed = predictor.PredictIntervals(frame, level = 0.9, options = PredictionOptions(UnseenGroups = UnseenGroups.Draw(seed = 7UL)))
```

| Member | Result |
| --- | --- |
| `Inputs` | The name, type and role of each column that the frame needs. A role is a predictor, a group, an offset, an exposure or a number of trials. |
| `Predict` and `PredictInto` | One mean for each row |
| `PredictIntervals` | Means and limits, with the level, the scale and the kind of interval |
| `PredictDraws` | The mean in every draw, for a caller with its own summary or cost. Only for a posterior. |

- **The level has no default.** Regression uses 0.95 today and Bayesian uses 0.9. A program that changes from one kind
  of fit to the other should not get another level without notice.
- **A predictor never changes,** and any number of threads can use it at once. Each call rents its own working memory.
- **Types match exactly,** as in `DesignSchema.Transform`. A service that reads JSON uses `Inputs` to build columns of
  the right type.
- **A missing number or category gives NaN for its row,** as in `PredictMean`. An unknown category is an error, and so
  is a missing group key.

### The scale

If the caller names no scale, the predictor uses the scale of `PredictMean`, and the result names it.

| Family | Scale of `PredictMean` | Other scales |
| --- | --- | --- |
| Gaussian | `Mean` | `LinearPredictor` |
| Binomial | `Probability`, for one trial | `LinearPredictor`, and `ExpectedSuccesses`, which needs the trials |
| Poisson | `ExpectedCount`, with the exposure of the row | `LinearPredictor`, and `Rate`, for an exposure of one |

The explicit names matter. For ten trials with a probability of 0.5, `PredictMean` gives 0.5 and the Bayesian
`PredictExpectedResponse` gives 5. Both are documented, but a caller who changes from one to the other can miss it.

The names come from [`FormulaShapOutput`](../learning/src/Axiotypic.MachineLearning.Modeling/FormulaShapOutput.cs). Move
that enum to Modeling as `PredictionScale`, and let the explanations use it too. The package that holds it is [not
published yet](https://github.com/axiotypic/axiotypic-dotnet/issues/1208), so the move breaks no released code if it
comes first.

### Groups that the fit did not have

| Choice | Meaning | Available for |
| --- | --- | --- |
| `Reject` (default) | An unknown key is an error that names the column and row. | Posteriors and mixed fits |
| `ZeroDeviation` | The new group is exactly average on the scale of the linear predictor. | Posteriors and mixed fits |
| `Draw(seed)` | Each draw gives the new group its own effect, from the spread in that draw. | Posteriors |

The last two are `zeroRate` and `newRate` in the [table of rates for a
group](../bayesian/Groups.md#which-group-does-the-rate-describe). `ZeroDeviation` gives an interval that is too narrow
for one new group, because it leaves out the variation between groups. The table has a fourth rate, the average over all
groups. Version 1 does not offer it. The result marks each row that used an unseen key, so that a service can report it.

Within one call, all rows with the same new key share an effect. Nothing links a key to the same key in another call.
The same seed and rows give the same result.

### Intervals mean different things

| Source | Mean | Interval |
| --- | --- | --- |
| Posterior | The average of the means in all draws | Credible. Quantiles of the means in the draws, with the rule of `VariableDraws.Quantile` |
| Gaussian fit | At the estimate | Confidence, from the t distribution, as in `GetConfidenceIntervals` |
| Logistic or Poisson fit | At the estimate | Confidence, from the normal distribution on the linear predictor, then the inverse link |
| Mixed fit | At the estimates, with the group effects of the fit | None |

The result names the kind of interval. We do not hide the difference, because the two kinds answer different questions.

The means differ too, if the link is curved. Suppose a posterior has two draws, with log odds of 0 and 2. The
probabilities are 0.5 and 0.881, and their average is 0.690. The average log odds is 1, which gives 0.731. In the trial,
the two calculations differed by up to 0.022. So a change from one kind of fit to the other can move a prediction even
if the coefficients agree.

Intervals for a new observation come later in the [order of work](#order-of-work). They add the noise of a single
outcome.

## The file

Modeling owns `axiotypic.regression-predictor`. It follows the [rules for saved files](saved-files.md).

| Field | Content |
| --- | --- |
| `source` | `estimate` or `posterior` |
| `family` and `link` | As in a [regression fit](saved-files.md#the-fields-of-a-regression-fit) |
| `response` | The name of the response |
| `offset` | Absent if the fit had none. Otherwise its `kind`, `fixed` or `logExposure`, and the `name` of its column |
| `trials` | Binomial only, and optional. The name of the column with the number of trials |
| `elementType` | `float64` or `float32`, for every array except `weights`. An estimate always uses `float64`. |
| `draws` | Posterior only. The number of draws |
| `coefficients` | Shape `[column]` for an estimate, and `[draw, column]` for a posterior |
| `covarianceFactor` | Estimate only, and optional. A matrix F with F Fᵀ equal to the covariance |
| `degreesOfFreedom` | Gaussian estimate only, with the covariance factor |
| `residualScale` | Gaussian only. One standard deviation, or an array with one for each draw |
| `varying` | One item for each varying block. `effects` has the shape `[group, column]` or `[draw, group, column]`. For a posterior, `factor` holds the spread for new groups. |
| `weights` | Posterior only, and only if the draws have unequal weights. Always `float64`, with a sum of 1 |
| `checks` | A short record of the fit |
| `label` | Optional facts from the caller |
| `schema` | The design schema, with its groups and varying blocks |

**Spread for new groups.** A new group in one draw has the effects T z, where z holds standard normal numbers. T is the
diagonal matrix of the scales times the Cholesky factor of the correlation. `factor` holds its lower triangle by rows,
so a block of two columns needs three numbers for each draw. In the trial, T times the saved z gave the saved effects to
within 4.4e-16.

**One axis for draws.** A predictor never compares chains, so it does not keep them apart. This is an exception to the
shape `[chain, draw, element]` in the rules. `ToPredictor` leaves out any draw with a weight of zero.

**Checks.** A posterior records the number of divergences, the largest R-hat and the smallest bulk and tail effective
sample sizes over the exported values, and whether the model was proved to be the fitted one. A mixed fit records
whether it was singular. These few numbers are the only diagnostics in the file. Without them, an operator cannot tell a
sound fit from a failed one.

**Label.** The caller can give a name, a creation time and the SHA-256 of the full file that the predictor came from.
The library adds its own version. It never reads the clock, so one version of the library writes the same file for the
same fit.

**Training data.** The file says `none`. As with a posterior, this does not mean anonymous. It holds the group keys, and
each effect describes one group. If a group had one row, its effect describes that row.

**Versions.** The fields for estimates and posteriors should reach the same release. Otherwise the second needs version
2.

### The type of the numbers

We compared several forms with the full draws, on 200 new rows. The posterior standard deviation of a probability was
0.082 on average. The table gives the largest error in any row.

| Form | Bytes for each number | Error in the mean | Error in the 5% or 95% limit |
| --- | ---: | ---: | ---: |
| `float32` | 4 | 3.3e-10 | 2.6e-8 |
| 16-bit integers with a range for each column | 2 | 2.4e-7 | 1.1e-5 |
| `float16` | 2 | 2.1e-6 | 1.8e-4 |
| Every 4th draw in `float64` | 2 on average | 0.010 | 0.018 |
| For scale: two chains against the other two | | 0.010 | 0.022 |

- **`float32` is the default for a posterior.** Its error is far below the error of the sampling.
- **`float16` is not safe.** With a year as an uncentered predictor, it made the spread of the linear predictor 1.84
  times too large. With the same predictor, `float32` changed no draw by more than 0.0005 posterior standard deviations.
- **Fewer draws lose the most** for a given size. They do save time, which a smaller type may not.

## What to share with machine learning

`FittedFrameRidge` already takes a frame and returns one number for each row. Give it and `RegressionPredictor` one
interface in Modeling, which both projects reference:

```csharp
public interface IFramePredictor
{
    IReadOnlyList<PredictorInput> Inputs { get; }
    double[] Predict(IReadOnlyDataFrame data);
    void PredictInto(IReadOnlyDataFrame data, Span<double> destination);
}
```

`FittedFrameRidge` has the two methods already, and needs only `Inputs`.

| Share | Keep apart |
| --- | --- |
| The container, limits and errors, as today | The file formats of trees, pipelines and classifiers |
| The names and types of the input columns | `IRegressionModel` and the other interfaces for arrays, which identify a feature by its position |
| The names of the scales | Intervals. Add no interface for them until a second type has them. |
| One way to ask what a file holds | Each format's own loader. A closed list in each library is what makes loading safe. |

## Changes that help without the new file

**Ask what a file holds.** Twelve public methods load a predictive model, and each accepts only its own formats. Add
`SavedFileInfo.Read(stream)` next to `SavedFileLimits`. It returns the format, the version, the `trainingData` value and
the length. It reads only the header and the manifest, so it does not check the checksum, and its documentation must say
so.

**Save the likelihood with a posterior.** Version 3 of `axiotypic.posterior` adds the name and distribution of each
response, with the link and the kind of offset for a regression. The reload check compares them with the declared model.
This catches the first problem in the trial. It cannot catch a changed formula. Different priors stay unchecked, but
they do not change a prediction from draws that already exist.

Two uses work today and must keep working. A caller can declare the model without the response, only to predict new
rows. A caller can also write the likelihood of a regression by hand. So the check compares a response only if the file
and the model both have it, and the link and offset only if both record them. The
[script for ArviZ](../bayesian/arviz-export/README.md) refuses a version that it does not know, so it needs the same
change.

**Intervals for logistic and Poisson fits.** Add `GetConfidenceIntervals` to both fits, with the same shape as for a
Gaussian fit. Everything it needs is already in their files, and `Contrast.Linear` gives the same limits one row at a
time.

## Order of work

Each step can be one or two pull requests. Steps 1 and 2 are useful even if we stop there.

| Step | Work | Done when |
| --- | --- | --- |
| 1 | Keep the parts of a regression in the Bayesian graph. Save the likelihood in version 3 of the posterior. | The Poisson model in the trial is refused after a reload. Files of versions 1 and 2 still load. The script for ArviZ reads version 3. |
| 2 | Add `SavedFileInfo`. | It names every format from its test file, and refuses a damaged header. |
| 3 | Move the scale names, and add `IFramePredictor`, `RegressionPredictor` and its format, for estimates. | Predictions have the same bits as `PredictMean`, before and after a save, for each family and for mixed fits. |
| 4 | Add `ToPredictor` for posteriors, with `float64` and `float32`. | On fixed draws, results match values calculated by hand. A deliberate error in one role fails the check at export. |
| 5 | Add intervals for posteriors and fixed-effect fits. | Posterior limits match `VariableDraws.Quantile`, with and without weights. Gaussian limits match `GetConfidenceIntervals`. Logistic and Poisson limits match standard errors from [`predict.glm`](https://stat.ethz.ch/R-manual/R-devel/library/stats/html/predict.glm.html) in R. |
| 6 | Add new groups and new observations. | With fixed draws, the mean and variance over many seeds match integrals for one and two columns, within an allowance set in advance. |

- Steps 3 and 4 should reach one release, so that version 1 of the format covers both.
- Step 3 should come before the first release of [the package with
  `FittedFrameRidge`](https://github.com/axiotypic/axiotypic-dotnet/issues/1208).
- Step 6 needs a new number in `RandomStreamOperation`, which [several streams
  share](workplan.md#files-that-several-streams-change).
- Every step tests C# and F#. Steps 3 and 4 also test a program that references only Modeling, with Native AOT.

## Leave for later

| Idea | What would justify it |
| --- | --- |
| Fewer draws | A service that needs shorter calls. The time grows with the number of draws. |
| 16-bit integers | A user with many large models. The gain is a factor of two. |
| The mean and covariance of the draws in place of the draws | A user who needs a very small file. In the trial, 103 values took 43,672 bytes. The largest errors were 0.003 in the mean and 0.029 in a limit. It assumes that the draws follow a normal distribution, so it can fail with few data or with skewed parameters. |
| A file without the effects of known groups | A user who predicts only for new groups, or who must not share the keys. In the trial this would leave 6 of the 106 values in each draw. |
| [Approximate curves](../bayesian/Curves.md) | A served model with a curve. The posterior file already holds what `PredictCurve` needs. |
| Negative binomial, beta-binomial and Student t outcomes | A request for intervals for new observations. Their means already have the same form. |
| Exact Gaussian processes | A decision to put training inputs in the file. It would then say `rows`. |
| Training ranges, to warn about extrapolation | A user who accepts that the file holds two training values for each column. It would then say `derived`. |
| Intervals for mixed fits | A method for the uncertainty in the group effects, checked against another program |

## Questions to settle

1. **Does this belong in Modeling or in a package of its own?** We propose Modeling, because Regression, Bayesian and
   `Axiotypic.MachineLearning.Modeling` already reference it. A new package would add a name without removing a
   dependency.
2. **Is one thousandth of a posterior standard deviation the right limit at export?** The worst case that we tried with
   `float32` was about half of it, for a year as an uncentered predictor. A lower limit would refuse such a model, and
   the caller could then center the predictor or choose `float64`.
3. **Does anyone need this now?** No issue asked for it when we wrote this page. If nobody plans to serve a
   Bayesian model, do steps 1 and 2 and wait with the rest.

## How we measured

The data were simulated. They have 2,000 rows, with one yes or no outcome in each, and 50 sites with 40 rows each. The
model has an intercept, a number `x`, a treatment with two values, and an intercept and slope in `x` that vary by site.
The coefficients have normal priors with a standard deviation of 1.5. The scales have half-normal priors of 1 and 0.5,
and the correlation has an LKJ prior with eta 2. Four chains gave 1,000 draws each after a warm-up of 1,000, with no
divergences. The smallest bulk effective sample size was 899.

Three checks used other data. The cost of a declared model against the number of training rows comes from a logistic
model with an intercept and one number, and no groups. The check with a year used 4,000 made-up pairs of an intercept
and a slope, and no fit. The logistic fit with 100 predictors had 1,000 simulated rows.

The times come from one x64 machine with 4 virtual cores at 2.1 GHz, on .NET 11 with the JIT. They are medians of
repeated calls in one process after a warm-up. Treat them as a guide. Another model or machine gives other times.

| Rows | Today, draws by hand | Today, 5% and 95% quantiles in addition | Prototype, mean and both limits |
| ---: | ---: | ---: | ---: |
| 1 | 0.5 to 1.2 ms | 0.03 to 0.06 ms | 0.04 to 0.11 ms |
| 100 | 11 to 13 ms | 8 ms | 5 to 7 ms |

For 100 rows, today's draws allocate 3.1 MiB, and the prototype allocated 38 KiB with its results. On 200 rows, the
prototype matched the library to 4.2e-15 with `float64`. The prototype has none of the checks that the real reader
needs.

The trial has one shape of model. We did not try a model with thousands of groups, where the group effects would take
nearly all of the file.
