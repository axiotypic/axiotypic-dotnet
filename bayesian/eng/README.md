# Validate the Bayesian packages

Bayesian uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when it
runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages bayesian
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | References | Checks |
| --- | --- | --- |
| Figures.Tests | Axiotypic.Statistics.Bayesian.Plot | The values, labels and descriptions of [the figures](#the-figures) in C# |
| Figures.FSharp.Tests | Axiotypic.Statistics.Bayesian.Plot | The same figures from F#, which must have the same bytes as those from C# |
| Gaussian.Tests | Axiotypic.Statistics.Bayesian | The Bayesian half of the [shared Gaussian test][gaussian] in C# |
| Gaussian.FSharp.Tests | Axiotypic.Statistics.Bayesian.FSharp | The same test with a model from `bayes` |
| ProbabilityPriors.Tests | Axiotypic.Statistics.Bayesian | A [prior set through probabilities][probability-priors] in C#, with every expected value worked out by hand |
| ProbabilityPriors.FSharp.Tests | Axiotypic.Statistics.Bayesian.FSharp | The same checks from F# |
| Migration.Tests | Axiotypic.Statistics.Bayesian | The conditions for [the move from NetMC](#the-move-from-netmc) in C# |
| Schools.FSharp.Tests | Axiotypic.Statistics.Bayesian.FSharp | The school model of the [F# guide][guide], models and components that F# and C# exchange, a fit that is saved and loaded, and a [saved file](#the-saved-files) of each version |

The graphs of Gaussian.Tests, Migration.Tests and ProbabilityPriors.Tests show that a C# program restores neither the
companion nor FSharp.Core. They also show that inference restores neither Axiotypic.Plot nor any drawing or font package.
Gaussian.FSharp.Tests, ProbabilityPriors.FSharp.Tests and Schools.FSharp.Tests reference only the companion, so they show
that the core and FSharp.Core come through it. The two figure consumers show that the core, Axiotypic.Plot and the bundled
fonts come through the figures.

## The shared Gaussian test

Both Gaussian consumers check the exact posterior first. The log density of a normal posterior is quadratic, so its
gradient at three points gives the posterior means, variances and covariance without any sampling. These values, the log
density at one point and the prediction there may differ from the expected value by at most 1e-12.

Then they check the draws, the predicted means and the simulated observations at x = 2. The C# model declares the new
row with `Outcome`. The F# model declares `future.y` with `scope` and `outcomeValues` inside `bayes`. Both use
`PredictExpectedResponse` and `Simulate` on the original model. These rules were fixed before the first run and follow the
[check against published posteriors][published].

- **Chains.** Four chains of 20,000 draws after a warm-up of 1,000, with fixed seeds that each program prints.
- **Mixing.** No divergences and no trajectory at the depth limit. Each quantity needs an R-hat of at most 1.01 and at
  least 8,000 effective draws, which is one in ten.
- **Bounds.** Each average may differ from its exact value by four standard errors. The standard error is the exact
  standard deviation of the quantity divided by √8000, so no bound depends on the draws. A variance is the average of
  the squared deviations from the exact mean. For a normal quantity with variance v, one such square has the standard
  deviation √2 v.
- **False alarms.** A normal value is more than four standard errors away with probability 0.00006. There are ten
  comparisons, so a correct sampler fails with a nominal chance below 0.001.

| Quantity | Mean | Bound | Variance | Bound |
| --- | --- | --- | --- | --- |
| Intercept | 9/4 | 0.022 | 1/4 | 0.016 |
| Slope | 1 | 0.026 | 1/3 | 0.021 |
| Mean at x = 2 | 17/4 | 0.056 | 19/12 | 0.100 |
| New observation at x = 2 | 17/4 | 0.072 | 31/12 | 0.163 |

The ninth comparison is the covariance of the intercept and the slope, which must be within 0.013 of 0. The bounds are
narrow enough to tell the two coefficient variances apart, and the variance of the mean from that of a new observation.

The tenth checks that each new observation belongs to the draw with the same indices. Its squared distance from the mean
at x = 2 of that draw must average 1, the observation variance, to within 0.063. The table cannot show this fault,
because observations from other draws have the same mean and variance.

If a check fails, look for the cause. Another seed would hide it.

## The move from NetMC

[Migration.Tests](../test/PackageConsumers/Migration.Tests/Program.cs) checks what the [plan][move] asks for before
NetMC can stop being the main implementation. The [guide](../Move-from-NetMC.md) gives the results.

- **Two updates.** A Beta(2, 2) prior is sampled, then updated with 3 successes in 10 trials and with 7 in 10. The exact
  answers are Beta(5, 9), then Beta(12, 12). A model with both batches is fitted on its own, and must agree.
- **Weights.** For every draw, the log weight must follow the log likelihood of the counts to 1e-10.
- **A restart.** The second update after saving and loading the first gives the same draws and weights, bit for bit.
- **Prediction.** For 20 future trials, the variance of the expected count is 400 × 0.01 = 4. A simulated count adds
  20 (0.25 − 0.01) = 4.8 on average, which makes 8.8. The added part is also checked draw by draw.
- **Files.** The five baseline files of NetMC have the right draws, weights and counts of updates and moves. R-hat warns
  about the file with too few moves. The next update is the same after conversion, bit for bit.
- **Curves.** A curve that was saved and loaded gives its values at new inputs to 1e-12. So does a curve in a file from
  NetMC, with the functions in the guide.

The bounds follow the [rules above](#the-shared-gaussian-test) and were fixed before the first run. The standard error
is the exact standard deviation divided by √8000, from 80,000 weighted draws. For the square of a beta value or a count,
the program calculates that deviation from exact moments. The refit is independent of the updates, so the bound for their
difference is √2 times as wide.

| Quantity | Expected | Bound |
| --- | --- | --- |
| Mean and variance after 3 of 10 | 5/14 and 3/196 | 0.0055 and 0.00091 |
| Mean and variance after 7 of 10, and in the refit | 1/2 and 1/100 | 0.0045 and 0.00060 |
| Difference of the two means | 0 | 0.0063 |
| Mean of the simulated count | 10 | 0.13 |
| Variance of the expected count | 4 | 0.24 |
| Variance of the simulated count | 8.8 | 0.52 |
| Variance of a count around the mean of its draw | 4.8 | 0.30 |

There are eleven comparisons with sampled values, so a correct sampler fails with a nominal chance below 0.001.

The files stay in [ReferenceValues/netmc](../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/netmc/README.md),
beside the unit tests that read them, and not in `test/Fixtures`. They never change, so a run with the fixtures of a
release would repeat the same check.

## The school model

[SchoolModel.fs](../test/PackageConsumers/Schools.FSharp.Tests/SchoolModel.fs) holds the examples of the
[F# guide][guide], and [Effects.cs](../test/PackageConsumers/Schools.FSharp.Tests/Effects.cs) holds the
component of the [C# guide](../../docs/bayesian-csharp-api.md#declare-a-component-with-a-method). Change them when the
guides change. The consumer checks:

- **Groups.** The keys and row codes of the guide, a comparer that ignores case, a declared key without rows, a single
  school, and schools in another order.
- **Density.** The names and order of the parameters, and the log odds and log density of the guide. The density must
  match a calculation that uses no library code to 1e-11, and the gradient must match its central differences to 1e-7.
- **Repeated builds.** A second build has the same density, gradient and draws, bit for bit.
- **Labels.** The recorded effects have the school keys, and the mean of each row uses the effects of its own school.
- **Errors.** Unknown keys, missing keys and effects of other groups with the same length are refused.
- **Both languages.** C# methods fit a model from F#, build one with an F# component and evaluate an F# component. An F#
  model uses a C# component. F# then inspects each result.
- **Saved fits.** A fit that is saved and loaded has the same draws, bit for bit, and its effects keep the school keys in
  their order. A model that is declared again from new data gives the same predictions and simulations, bit for bit. A
  model with the schools in another order, or with one more school, is refused. New rows find the effects of their school
  by its key, also when the keys ignore case.

The package checks reject project references, so the consumer runs the C# compiler on `Effects.cs`, `Methods.cs` and
`VaryingEffect.cs`. The compiler gets neither the companion nor FSharp.Core, so the C# code can use only the core.

## The figures

[Figures.Tests](../test/PackageConsumers/Figures.Tests/Program.cs) draws the five figures of the
[gallery](../samples/Gallery/README.md) and the trace of the [ChainPredictions sample][chains]. It compiles
`GalleryFigures.cs` from the sample itself, so a change there reaches the check. The consumer checks:

- **Values.** The consumer declares the models of the gallery again and draws each figure from its own fit. It
  calculates the expected marks with `RankBand`, `Summary`, `ModelRanking`, `KernelDensity`, `EmpiricalDistribution` and
  the PIT methods. Each layer that shows results must hold exactly those values. The colors and widths can change
  without a failure.
- **Text.** The title, the description, the axis titles, the legend and every row label must be in the text for screen
  readers. The drawing must have outlines in place of text, so the font comes from the packages.
- **Repeated files.** Each SVG must have the same bytes as the one from the program of the gallery, which fits the models
  again.
- **Culture.** The consumer runs in a German culture, which writes a decimal comma. A forest with 97.5% intervals must
  still say 97.5% in its description.
- **The trace.** The file `shifted.json` has two chains of eight draws and one divergence. It has neither energies nor
  termination reasons. The consumer calculates every response from the recorded levels. The depth limit and E-BFMI must
  be unavailable, and the description must say so. Limits that allow every finding must still not pass the check.

[Figures.FSharp.Tests](../test/PackageConsumers/Figures.FSharp.Tests/Program.fs) writes the same six figures from F#.
The package checks reject project references, so it runs the C# compiler on the gallery and on a short wrapper. Each file
from F# must have the same bytes as the one from C#. A fault in the library changes both files, so only Figures.Tests
finds it.

The checks hold no stored SVG and no value that depends on the gallery's draws. Another processor can
[round one calculation in another way](../Analysis-plans.md), which can change every later draw. The two files that a
check compares therefore come from the same run.

## The saved files

A newer library [must read every version](../../docs/saved-files.md#versions) of a saved file that a stable release has
written. [posterior-v1.axiotypic](../test/Fixtures/posterior-v1.axiotypic) is a fit with varying intercepts and slopes in
version 1 of the format. Schools.FSharp.Tests loads it through C# and checks the school keys and their order, the labels,
the columns of the effects, and the exact value of every variable in one draw. Release 0.23.0 has this file, so never
write it again.

Two files have version 2. [posterior-v2.axiotypic](../test/Fixtures/posterior-v2.axiotypic) is a regression with bounds
and with a block whose columns have different transforms. The same consumer checks its columns and the values of one
draw. [posterior-v2-curve.axiotypic](../test/Fixtures/posterior-v2-curve.axiotypic) has an approximate curve. The
consumer checks its interval and the values of one draw, and calculates the curve from its coefficients for every draw.
Release 0.24.0 has these two files, so never write them again either.

[posterior-v3.axiotypic](../test/Fixtures/posterior-v3.axiotypic) has version 3. It records the likelihood of three
responses: a Poisson regression with a log exposure, a binomial response, and one with only log likelihoods. The unit
tests load it. Release 0.26.0 has this file, so never write it again.

[posterior-v4.axiotypic](../test/Fixtures/posterior-v4.axiotypic) has version 4. It records three proportions and the two
log odds the sampler used to draw them.

[posterior-v5.axiotypic](../test/Fixtures/posterior-v5.axiotypic) has version 5. It records a censored response, its
log likelihoods, a prior with a different limit at each site and what warm-up learned. Keep a separate file for each new
version.

The files are copies of `hierarchical.axiotypic`, `bounded.axiotypic`, `curve.axiotypic`, `counts.axiotypic`,
`shares.axiotypic` and `limited.axiotypic` from the [ArviZ export](../arviz-export/README.md). That script can
overwrite those files.

The checks run the consumers with the files of this checkout, and again with those of the baseline. Both runs need the
three files of versions 1 and 2. The unit tests load all six and check that saving them again changes only the version.

## What the checks leave out

- Files that an earlier release wrote with draws of the kinds `prior`, `updated`, `resampled` and `imported`. The
  [saved files](#the-saved-files) hold a `posterior`. Migration.Tests saves and loads `updated` and `imported` draws in
  one run.
- `ScoreDifferences`, `ScoreDifferencesByCategory` and the leave-one-out form of `Pit`. The unit tests check them.
- The look of a figure. No check compares pixels.
- Trimmed, Native AOT and browser programs. The contract has no `trimmedConsumers` or `browserConsumers`. One build does
  confirm that the [rule in Numerics](../../eng/packages/README.md#programs-for-the-browser) that rejects Mono also
  reaches a program that gets Numerics through Axiotypic.Statistics.Bayesian.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[chains]: ../samples/ChainPredictions/README.md
[gaussian]: ../../docs/statistical-modelling-plan.md#shared-gaussian-acceptance-test
[guide]: ../../docs/bayesian-fsharp-api.md
[move]: ../../docs/statistical-modelling-plan.md#when-to-switch-development
[probability-priors]: ../Priors.md#set-the-prior-through-probabilities
[published]: ../../docs/numerical-validation.md#what-the-posterior-check-does
