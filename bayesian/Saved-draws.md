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

Use `UpdatedPosterior`, `ResampledPosterior`, `PriorDraws` or `ImportedPosterior` for the other kinds. A file
that holds another kind gives a `FormatException`.

Leave out the type argument to accept any kind. The result is a `ParameterDraws`, which has everything that the kinds
share, such as `Summary`. Test its type if you need more:

```csharp
using var file = File.OpenRead("schools.axiotypic");
var draws = ParameterDraws.Load(file);
Console.WriteLine(draws.Summary());
if (draws is Posterior posterior)
{
    Console.WriteLine($"Divergences: {posterior.Divergences}");
}
```

```fsharp
let report (path: string) =
    use file = File.OpenRead path
    let draws = ParameterDraws.Load file
    printfn "%O" (draws.Summary())

    match draws with
    | :? Posterior as posterior -> printfn "Divergences: %d" posterior.Divergences
    | _ -> ()
```

`Posterior.Load(file)` is the same call. It also accepts any kind and returns a `ParameterDraws`. To get a `Posterior`,
write `ParameterDraws.Load<Posterior>(file)`. F# needs the type argument too, even where the code around the call
expects a `Posterior`. Versions up to 0.28.0 inferred it there.

With the same seed, a reloaded posterior gives the same summaries, updates and simulated outcomes as the original, bit
for bit. This holds for the same version of the library on the same platform. The library writes version 5 of the
posterior format and reads versions 1 to 5. Version 4 keeps all K proportions and the K − 1 log odds that produced them.
This preserves the logarithms even when a share rounds to zero.
For grouped proportions, the file keeps a separate set of shares and log odds for each group, in group order.

Version 5 records one-sided bounds for a [truncated prior](Likelihoods.md#fit-censored-and-truncated-values).
Each element of a parameter can have its own bounds. Keep the reporting ranges and the limits that determined
which observations entered the sample with your data. The file omits both, so you need them to rebuild the fit.

Version 5 also keeps [what warm-up learned](Sampling.md#see-what-warm-up-learned): the step size, scales and divergences
of each chain. For an older file `Warmup(chain)` returns null, even after you save its draws again.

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

If you call `Keep` before you save, keep every parameter and these calculations:

- every group effect, such as `school.slope.effect` or the effects from `ZeroSumEffects` and `ZeroSumTable`
- the coefficients that you declared with [`ParameterCoordinates.Standardized`](Priors.md#estimate-the-scale-of-several-slopes),
  such as `beta`, because the file has their design there and not with the sampled values `beta.z`
- every latent curve, and the coefficients of every approximate curve, such as `trend.coefficients`

Draws in memory need only the parameters. After a reload the model also needs the calculations, to check that it matches
the file.

`PredictExpectedResponse`, `Simulate`, `PredictExpectedResponseWithNewGroups` and `PredictGaussianProcess` compare
the model with the file. A mismatch in any of the following causes an `ArgumentException`.

- the order, names, lengths, transforms, bounds or dimensions of the parameters
- the columns, centers or scales of a design, including the design of a varying block
- the keys of a group, or their order, including the groups of the rows and columns of a `ZeroSumTable` and
  those of the categories in `ProportionsBy`
- the element names of a parameter or of the effects from `ZeroSumEffects` or `ZeroSumTable`, or their order, if both the
  model and the file have names
- the [distribution of a response](#the-likelihood-of-a-response), or the link or kind of offset of a regression
- the interval or the number of functions of an approximate curve
- the values of a latent curve or the coefficients of an approximate one, which the model calculates again for every
  draw except those permanently excluded by a log weight of minus infinity
- the values of a calculation that uses [a function of yours](Custom-models.md#call-a-function-that-supplies-its-own-derivative),
  which the model also calculates again, if the file and the model have a calculation with that name and length

These methods do not compare the element names of your own calculations, because the model calculates their values
again. If a calculation has the same elements as a parameter, use one named dimension for both. Another order then gives
an error.

An update can add parameters after those of the original fit. A model that lacks one of these gives no error. If the file
does not have [what warm-up learned](Sampling.md#see-what-warm-up-learned), the library does not know which parameters
are new. A model that lacks the last parameters of the original fit then gives no error either. This applies to updated
draws in files from package versions up to 0.27.0, and to updates of draws from the prior.

`PredictGaussianProcess` also calculates the log density again for every draw of the original run. Another value
means that the priors, the likelihood or the training data are not the same. This check needs draws from `Sample` or
`Update`. It is not possible for prior or resampled draws. The log density is one total for the whole model. If two
processes share all their parameters, the check cannot show that their names were swapped.

The calculations allow for rounding on another processor. The allowance is one part in a million, and more if the
covariance of a process is nearly singular. A small change to such a model can pass the check. So can a small change to
a process in a model with thousands of other rows, because the allowance follows the total log density.
These methods throw `ArithmeticException` if rounding makes the covariance impossible to factor, or if it can explain a
difference that is too large to accept. The second error does not show whether the model is the same. Fit such a model
again with a larger `jitter`.

**Check the training data yourself.** The log density can be the same for other data. It does not change if you add 100
to every training input, because the kernel uses only the distances between inputs. With a mean of zero it also does not
change if you reverse the sign of every response. Both changes pass the check and give wrong predictions.

The other methods do not compare priors, data or formulas, except those of the curves and functions above. Any other
changed formula gives other predictions without an error. A file cannot show that the model had a function of yours, so
record its result with `Deterministic` and keep it in the file. Keep the code that declares the model with the file.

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
with its dimension, even one that you did not keep. It also has the scales of every parameter, which show roughly how
uncertain each one was on the sampler's scale. The file also holds the name of each response of the original fit, and
the name that you gave to its `CustomDistribution` or `CustomCountDistribution`. `Keep` does not remove any of these. If
the names must stay private, use codes in the model.

## Make a small file for predictions

A program that only predicts does not need the sampler, the code of the model or the training rows. `ToPredictor` on a
compiled model takes what a regression needs from the draws and makes a `RegressionPredictor`. A program that references
only the package `Axiotypic.Statistics.Modeling` can load its file.

Here three schools each had three groups of ten students. The groups differ in their hours of study, measured from the
usual number. This program fits the model and saves the predictor:

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var hours = Series.Create([-2d, 0, 2, -2, 0, 2, -2, 0, 2], name: "hours");
var school = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "school",
    categories: new CategorySet<string>(["A", "B", "C"]));
var passed = Series.Create([4, 5, 8, 6, 9, 9, 2, 5, 6], name: "passed");
var spec = Binomial(passed, 10).On(Intercept + hours + (Intercept | school));

var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
var schools = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
model.Observe("passed", spec, beta, varying: [schools]);
var fit = model.Sample(new NutsOptions(42));

using (var file = File.Create("schools.predictor"))
{
    model.Compile().ToPredictor(fit, "passed").Save(file);
}
```

```fsharp
open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let hours = Series.Create([| -2.; 0.; 2.; -2.; 0.; 2.; -2.; 0.; 2. |], name = "hours")

let school =
    Series.Create(
        [| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |],
        name = "school",
        categories = CategorySet<string>([ "A"; "B"; "C" ])
    )

let passed = Series.Create([| 4; 5; 8; 6; 9; 9; 2; 5; 6 |], name = "passed")
let spec = Binomial(passed, 10).On(Intercept + Effect hours + Varying(Intercept, school))

let model = Model()
let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
let schools = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(HalfNormal 1.))
model.Observe("passed", spec, beta, varying = [| schools |])
let fit = model.Sample(NutsOptions 42UL)

let savePredictor () =
    use file = File.Create "schools.predictor"
    model.Compile().ToPredictor(fit, "passed").Save file

savePredictor ()
```

Another program predicts for a student in school B and one in school C, who both studied an hour more than usual:

```csharp
using var saved = File.OpenRead("schools.predictor");
var predictor = RegressionPredictor.Load(saved);
ReadOnlyDataFrame students =
[
    ReadOnlySeries.Create([1d, 1], name: "hours"),
    ReadOnlySeries.Create(["B", "C"], name: "school"),
];
double[] chances = predictor.Predict(students);  // About 0.83 and 0.58
var draws = predictor.PredictDraws(students);
double inFirstDraw = draws.Row(0)[0];            // The chance in school B in the first draw
```

```fsharp
let predict () =
    use saved = File.OpenRead "schools.predictor"
    let predictor = RegressionPredictor.Load saved

    let students =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 1.; 1. |], name = "hours"),
            ReadOnlySeries.Create([| "B"; "C" |], name = "school")
        )

    let draws = predictor.PredictDraws students
    predictor.Predict students, draws.Row(0).ToArray()

let chances, inDraws = predict () // About 0.83 and 0.58, then the chance in school B in every draw
```

`Predict` gives the average of the mean over the draws. `PredictDraws` gives the mean in every draw, so you can see how
uncertain it is. If the draws have weights, `Predict` uses them and `draws.Weights()` lists them. The mean is not a new
observation: the spread of its draws leaves out the chance in each student's result.

`PredictIntervals` gives the mean and two limits for each row, without keeping the draws of every row. You choose the
level:

```csharp
var intervals = predictor.PredictIntervals(students, level: 0.9);
for (var i = 0; i < intervals.RowCount; i++)
{
    Console.WriteLine($"{intervals.Means[i]:F2}, from {intervals.Lower[i]:F2} to {intervals.Upper[i]:F2}");
}
```

```fsharp
let printIntervals (predictor: RegressionPredictor) (students: IReadOnlyDataFrame) =
    let intervals = predictor.PredictIntervals(students, level = 0.9)

    for i in 0 .. intervals.RowCount - 1 do
        printfn $"{intervals.Means[i]:F2}, from {intervals.Lower[i]:F2} to {intervals.Upper[i]:F2}"
```

These are credible intervals. Given the data, the model and its priors, the chance in each school lies between the limits
with a probability of 90%. The limits are quantiles of the draws, with the rule of `Quantile` on the draws of a parameter.
Without weights, a limit can lie between two draws. With weights, it is one of the draws, even if all weights are equal.
A predictor from a fit by maximum likelihood gives confidence intervals instead. [The two kinds
differ](../site/guides/modeling/predict-from-a-saved-regression.qmd#show-how-uncertain-a-mean-is), and
`intervals.Kind` says which one you have.

The weights have a sum of 1. This function uses them to find the probability that the mean of a row is above a limit:

```csharp
static double ChanceAbove(RegressionPredictor predictor, IReadOnlyDataFrame oneRow, double limit)
{
    var draws = predictor.PredictDraws(oneRow);
    var weights = draws.Weights();
    var chance = 0.0;
    for (var draw = 0; draw < draws.DrawCount; draw++)
    {
        chance += draws.Row(0)[draw] > limit ? weights[draw] : 0;
    }

    return chance;
}
```

```fsharp
let chanceAbove (predictor: RegressionPredictor) (oneRow: IReadOnlyDataFrame) limit =
    let draws = predictor.PredictDraws oneRow

    Array.map2 (fun mean weight -> if mean > limit then weight else 0.) (draws.Row(0).ToArray()) (draws.Weights())
    |> Array.sum
```

**What a predictor can hold.** The response must come from `Observe` with a `RegressionSpec`. The rest of the model can
hold anything, and the predictor leaves it out. The draws must come from a fit, or from an update or a resample of one.
`ToPredictor` throws `NotSupportedException`, with the part in the message, for:

- a Gaussian standard deviation that can differ between rows
- a response with an `additionalPredictor`
- draws from the prior, and updates of them
- draws imported from another program

A group must be one of the groups in the fit. The file already holds the numbers that new groups need, but the library
does not predict for them yet.

**Size and precision.** A number takes 4 bytes. Each draw has the coefficients, the group effects and, for each varying
block, the spread of its groups. The file above has 4,000 draws of 2 + 3 + 1 numbers, or 97 kB. Before it returns,
`ToPredictor` predicts up to 1,000 training rows with the model and with the predictor. For each row it takes the
posterior standard deviation of the linear predictor, and throws `InvalidOperationException` if any draw differs by more
than a thousandth of that. If a row has the same linear predictor in every draw, the limit is a millionth of the largest
linear predictor. A difference can be too large if a column of numbers has a large average and a small spread, such as a
year. Center the column, or use 8 bytes for each number:

```csharp
var precise = model.Compile().ToPredictor(fit, "passed", new PredictorOptions { UseDoublePrecision = true });
```

```fsharp
let precise = model.Compile().ToPredictor(fit, "passed", PredictorOptions(UseDoublePrecision = true))
```

**After a reload.** Declare the same model again, compile it and pass it the reloaded draws. The library checks what it
[can check about them](#save-and-reload-draws), which leaves out the priors and the data. The file therefore records
that nothing proved the model to be the fitted one, and `predictor.PosteriorChecks.IsModelProved` is false.
`PosteriorChecks` also has the divergences of the fit, and R-hat and the effective sample sizes of the numbers in the
file.

**Privacy.** The file has no training rows, but it is not anonymous. The keys of the groups stay in it, and they can be
names. The effect of a group with one row describes that row. If the names must stay private, use codes in the model.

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

The file also marks each unit [without trials](Model-comparison.md#compare-predictive-accuracy), so the standard error
still leaves it out. A file from an earlier preview of version 5, or from an older version, has no marks. Its scores
count every unit.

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
