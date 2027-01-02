# Validate the MachineLearning packages

MachineLearning uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and
when it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages learning
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming learning
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser learning
```

To run all three checks on the same package build, use the combined command that CI runs.

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-family learning
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| Pipelines.Tests | Train, save, load and predict with ridge, sparse ridge, least squares, the mean and logistic regression for two and for three classes, choose a threshold for documents, score and validate the shares of three classes, and find, save and load k-means clusters, in C#. Train and predict with the lasso and the elastic net |
| Pipelines.FSharp.Tests | The same models and expected values in F# |
| Explainability.Tests | Check exact, linear and sampled Shapley values and sampling errors in C# |
| Explainability.FSharp.Tests | The same explanations and expected values in F# |
| FramePredictors.Tests | Fit a feature plan, exchange the saved predictor with F#, validate, reject bad inputs, fit and save classifiers for two and for three classes, choose a threshold and explain a formula in C# |
| FramePredictors.FSharp.Tests | The same checks and expected values in F# |
| GaussianProcesses.Tests | Fit an exact Gaussian process, predict and read the variances in C# |
| GaussianProcesses.FSharp.Tests | The same models and expected values in F# |
| PosteriorShap.Tests | Explain weighted posterior draws one at a time, summarize them and sample a posterior in C# |
| PosteriorShap.FSharp.Tests | The same draws and expected values in F# |
| ShapPlots.Tests | Draw waterfall and distribution plots and compare their data with the explanation in C# |
| ShapPlots.FSharp.Tests | The same figures and expected values in F# |

Both Pipelines consumers count words with accents, and predict from documents before and after a save. This checks that
no form of the program changes the words. They also predict from other number types, cross-validate with two workers and
reject a damaged file. They find k-means clusters from a seed with two workers, from given centers and after a
projection to one component. One ridge query makes the model solve again from exact sums. A loaded pipeline must predict
the same bits as the one that was saved. Other values may differ from the expected value by at most 1e-12.

Both also classify messages from three customers. The messages mirror each other, so the held-out probabilities after
training on one customer are 1/4, 1/2 and 3/4. A search over two penalties chooses a threshold without the test customer.
The programs then save the selection and load it. The loaded classifier must make the decisions of the chosen threshold,
which differ from those of the plan's own threshold.

In one example with three classes, each class has its own column. That makes the best slopes easy to work out by hand. With
the penalty in the program, the class of a row gets the probability 1/2 and each of the others 1/4. The programs also
choose between two penalties, fit and validate the same rows as a sparse matrix, and check that a loaded classifier keeps
the order of its classes.

Both Explainability consumers check the [standardized ridge example](../src/Axiotypic.MachineLearning.Explainability/README.md).
Enumeration and the linear method start at 6.5 and add 2.8 and 2.4 to reach 11.7. For a product of three ones against
three zeros, three pairs of orders with seed 4 give each input 1/3 with a standard error of 1/6. Each check allows
an absolute difference of 1e-12. The contract adds only Explainability to the corresponding Pipelines graph.
Neither program needs Python, Trees, Plot, Modeling, Regression or Bayesian.

Both FramePredictors consumers fit the [attendance plan](../../docs/data-frames.md#fit-a-recipe-on-training-rows) on five
visits held in memory. They compare the encoded values and the predictions with a calculation by hand, within 1e-12. The
formula explanation must match the probabilities that [R fitted](../../numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/linear_models.json).
A held-out extreme must leave the fill, the mean, the scale and every coefficient unchanged. Durations of 1, 3, 5, 7 and
9 hours check the rules that use a median, a range or quartiles, before and after a save. The contract shows that neither
program needs the import, CSV, Plot or Bayesian packages.

They also fit a logistic classifier to two visits and compare three probabilities with a calculation by hand. One visit
has no hours and an unknown site. The programs then choose a penalty and a threshold for twelve visits by three people,
with the same checks as for messages. A saved classifier must load, predict the same bits without the outcome column, and
reject visits without a site.

Three visits on time, late and missed mirror each other. The penalty in the programs makes the powers of the scores at one
hour `3 + 2√2`, 2 and `3 − 2√2`. They add up to 8, so the three probabilities are exact fractions of these numbers. The
programs also choose between two penalties for three people. A loaded classifier must keep the order of the three classes.

The two programs exchange a predictor through [attendance-v2.frame](../test/Fixtures/attendance-v2.frame). Each one fits
the plan, and its saved bytes must equal that file. It then loads the file, which holds no target or training row, and
must predict the same bits as its own fit. So C# reads what F# writes, and F# reads what C# writes. If a new version of
the format gives other bytes, save `fitted` from either program to a second file with that version in its name.

Keep each earlier file and check that it still loads, because a stable release may have written that version. Both
programs load [attendance-v1.frame](../test/Fixtures/attendance-v1.frame), which version 0.26.0 wrote. The checks run
them once with the version 1 file in this checkout and once with the one in the baseline release. The baseline has no
version 2 file, so the projects always read that one from this checkout. When you set `baseline` to a release that has
it, read it from `FixtureDirectory` too.

Both GaussianProcesses consumers reproduce one of the [scikit-learn cases][reference], within the tolerances of that
case. One variance needs the higher-precision arithmetic. They estimate a length scale and compare it with
scikit-learn's. They also predict through a pipeline, and check that `Save` refuses the model and writes nothing.

Both PosteriorShap consumers explain the [age and group example](../../docs/shap-plan.md#formulas-and-posterior-draws) at
six joint draws with unequal weights. They do so for probabilities, log odds and expected successes. The expected values
come from the logistic function and from sorted lists, within 1e-12. In each draw, the starting value and the two
contributions must sum to the prediction. Other checks cover:

- **Small contributions.** A contribution of 1 must survive between predictions near 2^53. A mean near 1e-40 must survive
  between much larger draws, in every order of the draws, with equal and unequal weights.
- **Weighted intervals.** Each endpoint must be a draw. A last draw with a weight of 2^-53 must still be reached.
- **A sampled posterior.** The chains have fixed seeds. Each mean must lie within four Monte Carlo standard errors of the
  value from the [numerical integration](../samples/PosteriorShap/README.md#check-the-means-without-sampling).

Both ShapPlots consumers draw the same example after a maximum likelihood fit. The starting value, changes and
prediction must match means of the probabilities that R fitted, within 2e-12. So must the level where the two bars meet.
The numbers that each chart returns must equal the explanation exactly, with their signs. The ends of the drawn bars
must be 100 times those numbers. The drawn labels must match, and a web page must embed the same picture. A second
example holds changes of +3 and -3, which must not cancel, and a remainder that must keep its sign. These programs do
not read the positions of the dots in a distribution plot, because Plot keeps no table for them. The
[unit tests](../test/Axiotypic.MachineLearning.Explainability.Plot.Tests/ShapPlotTests.cs) check those positions.

The contract shows that either adapter installs without the other. PosteriorShap restores no Plot, Drawing or Typography
package, and ShapPlots restores no Bayesian one. The Explainability consumers restore neither adapter.

The second command publishes every consumer as ordinary, trimmed and Native AOT programs. Each form must print the same
values to six decimals. They print no more digits, because the last bits of a sum can depend on the vector instructions
that a form uses.

The third command publishes the same consumers for the browser and runs them in Node.js. They must print the same
values there too. The PosteriorShap programs sample there as well. In one run that took about 35 seconds, against one
second as an ordinary program. The checks stop a program after five minutes.

The contract leaves out MachineLearning.MLNet, MachineLearning.Onnx and MachineLearning.Trees. These projects are
unpublished, so the checks print a warning and skip them.

The checks also leave out:

- **An API comparison for both adapters.** The baseline release, 0.27.0, did not publish MachineLearning.Bayesian or
  MachineLearning.Explainability.Plot, so the checks print a warning and skip the comparison. Advance the baseline after
  the first release that has them.
- **Most of Statistics.Bayesian.** The PosteriorShap programs sample one logistic model, so they say nothing about other
  models in the trimmed, Native AOT or browser forms.
- **The look of the figures.** The ShapPlots programs check numbers and labels.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[reference]: ../test/Axiotypic.MachineLearning.GaussianProcesses.Tests/ReferenceValues/README.md
