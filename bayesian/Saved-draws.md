# Save and reload draws

Save draws to a stream and load them later in C# or F#. The type argument says which kind of draws to expect. Here `fit`
comes from the [school model](src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models).

```csharp
using (var file = File.Create("schools.axiotypic"))
{
    fit.Save(file);
}

using var saved = File.OpenRead("schools.axiotypic");
var loaded = ParameterDraws.Load<Posterior>(saved);
```

To replace a file, save to a new one and then move it over the old one. `File.Create` empties an old file before `Save`
can [report an error][saved-errors].

Use `UpdatedPosterior`, `ResampledPosterior`, `PriorDraws` or `ImportedPosterior` for the other kinds, or
`ParameterDraws` for any of them. With the same seed, a reloaded posterior gives the same summaries, updates and
simulated outcomes as the original, bit for bit. This holds for the same version of the library on the same platform.
The library writes version 5 of the posterior format and reads versions 1 to 5. Version 4 keeps all K proportions
and the K − 1 log odds that produced them. This preserves the logarithms even when a share rounds to zero.
For grouped proportions, the file keeps a separate set of shares and log odds for each group, in group order.

Version 5 records one-sided bounds for a [truncated prior](Likelihoods.md#fit-censored-and-truncated-values).
Each element of a parameter can have its own bounds. Keep the reporting ranges and the limits that determined
which observations entered the sample with your data. The file omits both, so you need them to rebuild the fit.

Package version 0.23.0 reads only version 1. Versions 0.24.0 and 0.25.0 read versions 1 and 2. Versions 0.26.0 and
0.27.0 read versions 1 to 3. Newer releases can read files from every earlier stable release.

**Predict without the model.** Start from the fitted values. The file holds the design schema and the group keys, so new
rows get the same columns and each school keeps its own effect:

```csharp
var design = loaded["beta"].Schema!.Transform(newRows);
var slope = loaded["school.slope.effect"];
var varying = slope.EffectSchema!.Transform(newRows);
var schools = ((GroupIndex<string>)slope.Dimension!.Groups!).Map(["B", "C", "B"]);

var next = loaded.BeginUpdate();
var eta = Functions.Dot(design, next.FittedCoefficients("beta"))
    + next.Fitted("school.intercept.effect")[schools]
    + next.Fitted("school.slope.effect")[schools] * Functions.DesignColumn(varying, slope.EffectColumn!);
next.Deterministic("eta", eta);
var predictions = next.PredictExpectedResponse(loaded);
```

`EffectSchema` is the design of the varying block, and `EffectColumn` is the column that the effect multiplies. They
give new rows the training center and scale even if a predictor is only in the varying block.
`Map` accepts the keys in any order. It throws for a missing key and for a key that the fit did not have.

**Predict with the model.** Declare the model again in the same way, and use it with the reloaded draws. This is the
only way to use `PredictGaussianProcess`, because that needs the training data:

```csharp
var model = new Model();
model.ObserveGaussianProcess("y", x, y, model.Parameter("length", new HalfNormal(1)),
    model.Parameter("variance", new HalfNormal(1)), model.Parameter("noise", new HalfNormal(0.5)));
var curve = model.PredictGaussianProcess("y", loaded, [0.25, 3], seed: 5);
```

If you call `Keep` before you save, keep every parameter, every group effect such as `school.slope.effect`, every
latent curve and the coefficients of every approximate curve, such as `trend.coefficients`. Draws in memory need only
the parameters. After a reload the model also needs the others, to check that it matches the file.

`PredictExpectedResponse`, `Simulate`, `PredictExpectedResponseWithNewGroups` and `PredictGaussianProcess` compare
the model with the file. A mismatch in any of the following causes an `ArgumentException`.

- the order, names, lengths, transforms, bounds or dimensions of the parameters
- the columns, centers or scales of a design, including the design of a varying block
- the keys of a group, or their order
- the element names of a parameter, or their order, if both the model and the file have names
- the [distribution of a response](#the-likelihood-of-a-response), or the link or kind of offset of a regression
- the interval or the number of functions of an approximate curve
- the values of a latent curve or the coefficients of an approximate one, which the model calculates again for every
  draw except those permanently excluded by a log weight of minus infinity

These methods do not compare the element names of a calculation, because the model calculates its values again. If a
calculation has the same elements as a parameter, use one named dimension for both. Another order then gives an error.

If the file holds updated draws, a model that lacks the last parameters gives no error. The file does not say which
parameters the update added.

`PredictGaussianProcess` also calculates the log density again for every draw of the original run. Another value
means that the priors, the likelihood or the training data are not the same. This check needs draws from `Sample` or
`Update`. It is not possible for prior or resampled draws. The log density is one total for the whole model. If two
processes share all their parameters, the check cannot show that their names were swapped.

Both calculations allow for rounding on another processor. The allowance is one part in a million, and more if the
covariance of a process is nearly singular. A small change to such a model can pass the check. So can a small change to
a process in a model with thousands of other rows, because the allowance follows the total log density.
These methods throw `ArithmeticException` if rounding makes the covariance impossible to factor, or if it can explain a
difference that is too large to accept. The second error does not show whether the model is the same. Fit such a model
again with a larger `jitter`.

**Check the training data yourself.** The log density can be the same for other data. It does not change if you add 100
to every training input, because the kernel uses only the distances between inputs. With a mean of zero it also does not
change if you reverse the sign of every response. Both changes pass the check and give wrong predictions.

The other methods do not compare priors, data or formulas, except those of the curves above. Any other changed formula
gives other predictions without an error. Keep the code that declares the model with the file.

**What a file does not hold:**

- **The model and its data.** `Model.LogLikelihood` throws an exception that starts with `TrainingDataRequired`. To use
  LOO or WAIC after a reload, [save the log likelihoods](#save-log-likelihoods-for-loo-and-waic).
- **The original draws of an update.** `OriginalFit` is null after a reload. For a fit, `Sampler` still gives the
  settings and retained transitions of the original run.
- **The worker limit and private sampling record.** After a reload, `MaxDegreeOfParallelism` is −1 and
  `Posterior.Record` is null. To replay the starts and warm-up,
  [save the sampling record separately](Sampling.md#record-starts-and-tuning).
- **The identities of applied batches.** After loading or importing draws,
  [begin a new batch](Updates.md#predict-before-and-after-an-update) to predict from them. Add only new evidence. The same
  checks apply to updates made after loading.
- **An open update.** `ResampleAndMove` needs the direct result of the `UpdateModel` that made the draws. Finish that
  step before you save, or repeat the update from its original input draws.

**Privacy.** `TrainingData` says whether a file holds values computed from the training rows. `None` does not mean
anonymous, because group keys and element names can be names of people. The `Values` of a curve count, under any name.
The coefficients of an approximate curve do not, but an interval that you chose from the data shows roughly its range.
The library cannot check your own calculations or a curve from `At`. If one has a value for each training row, leave it
out with `Keep` before you save. `PriorDraws` has no `Keep`, so leave the calculation out of the model that you use for
`SamplePrior`.

`Keep` does not remove the group keys or the element names of a parameter. The file lists every parameter of the model
with its dimension, even one that you did not keep. It also holds the name of each response of the original fit, and the
name that you gave to its `CustomDistribution` or `CustomCountDistribution`. `Keep` does not remove these either. If the
names must stay private, use codes in the model.

## The likelihood of a response

A logistic and a Poisson regression can have the same parameters. The draws of one give wrong predictions in the other.
The file therefore records the distribution of each response that the original fit observed. For a regression that you
declare with a `RegressionSpec`, it also records the link and the kind of offset: a fixed offset, a log exposure or none.

```csharp
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2, 3]).Build();
var logistic = new Model();
logistic.Observe("y", new RegressionSpec(design, Response.Binomial([1, 2, 4, 7], 8), Link.Logit),
    logistic.Coefficients("beta", design.Schema, new Normal(0, 1)));
using var stream = new MemoryStream();
logistic.Sample(new NutsOptions(1)).Save(stream);
stream.Position = 0;
var draws = ParameterDraws.Load<Posterior>(stream);

var poisson = new Model();
poisson.Observe("y", new RegressionSpec(design, Response.Poisson([1, 2, 4, 7]), Link.Log),
    poisson.Coefficients("beta", design.Schema, new Normal(0, 1)));
poisson.PredictExpectedResponse(draws); // Throws ArgumentException.
```

The error says: "The response 'y' has the distribution 'Poisson' in the model and the distribution 'Binomial' in the
file."

The library compares a response only if the model observes one with the same name. It compares the link and the offset
only if both sides have a link. These two uses therefore still work:

- The model leaves out the response and declares only an `Outcome` for new rows.
- You write the likelihood of a regression by hand, for example `new Binomial(Functions.Logistic(eta))`.

The check has limits:

- It does not see a changed formula, prior or data, or other values of an offset.
- It does not compare a response with another name, or an `Outcome` with the same name.
- It knows a `CustomDistribution` or `CustomCountDistribution` only by its name. It cannot tell two with the same name
  apart. If you rename one, the model no longer matches the files that you saved before.
- The record describes only the original fit. It leaves out the responses that an update added. If you reweighted the
  draws to another likelihood, declare the response as an `Outcome` or give it another name.
- Files of versions 1 and 2, draws from the prior and imported draws have no record, so the library does not compare
  their responses.

## Open saved draws in ArviZ

A Python script opens a saved file in [ArviZ](https://python.arviz.org/), to plot and check the draws. It needs
[uv](https://docs.astral.sh/uv/) and a copy of this repository. Run it from `bayesian/arviz-export`:

```shell
uv run --locked saved_draws.py schools.axiotypic --netcdf schools.nc
```

The tree has the group keys, column names and element names as labels. If you
[save log likelihoods](#save-log-likelihoods-for-loo-and-waic), the script includes them for `az.loo` and `az.compare`.
They can reveal the responses. Use `--no-log-likelihood` to leave them out. The
[guide](arviz-export/README.md) shows how to supply
predictions and observed values in Python for a posterior predictive check and explains differences from .NET.

The script refuses weighted draws, because ArviZ would ignore the weights. Call `Resample()` first and save the result.
The script does not read draws that began with an import from NetMC, even after `Resample()`.

## Save log likelihoods for LOO and WAIC

[LOO and WAIC](Model-comparison.md#compare-predictive-accuracy) need the log likelihood of each observation, which needs
the training data. Add the values to the draws before you save them:

```csharp
var scored = fit.WithLogLikelihoods(model.LogLikelihood(fit, "y"));
using (var file = File.Create("scored.axiotypic"))
{
    scored.Save(file);
}

using var saved = File.OpenRead("scored.axiotypic");
var score = ParameterDraws.Load<Posterior>(saved).LogLikelihood("y").Loo();
```

The scores are the same as before the save. Add one log likelihood for each response that you need. `ByGroup` also works
after a reload. The draws need no other change, so you can leave variables out with `Keep` first. `Keep` leaves the log
likelihoods out too, so call it before `WithLogLikelihoods`. Updates also leave them out.

For a [censored response](Likelihoods.md#fit-censored-and-truncated-values), the saved score keeps
`LikelihoodKind.Censored`. Each exact measurement contributes a log density. Each wider range contributes a log
probability. Compare fits only when they used the same reports and entry limits in the same row order.

**The file does not hold the responses, but it can reveal them.** A reader who knows the model can often work out each
response from its log likelihoods and the parameters. `TrainingData` is therefore `Derived`. If you call `ByGroup` first,
the file holds one total for each group, and the group keys.

**A reloaded score cannot be compared.** `ModelComparison.Compare` and `ModelRanking.Create` check that the models have
the same responses. The file does not hold them, so both throw an exception that starts with `TrainingDataRequired`.
Compare the models before you save. If you know that both files have the same rows in the same order, `Pointwise` gives
the values to compare yourself.

`Save` and `Load` take optional `SavedFileLimits`. Saving copies the draws, so it needs about twice their memory. A
damaged or unknown file throws `FormatException` with a word for the reason. The [file layout][saved-fields] describes
every field.

[saved-fields]: ../docs/saved-files.md#the-fields-of-a-posterior
[saved-errors]: ../docs/saved-files.md#errors
