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
| Pipelines.Tests | Train, save, load and predict with ridge, sparse ridge, least squares, the mean and logistic regression in C# |
| Pipelines.FSharp.Tests | The same models and expected values in F# |
| Explainability.Tests | Check exact, linear and sampled Shapley values and sampling errors in C# |
| Explainability.FSharp.Tests | The same explanations and expected values in F# |
| FramePredictors.Tests | Fit a feature plan, exchange the saved predictor with F#, validate, reject bad inputs and explain a formula in C# |
| FramePredictors.FSharp.Tests | The same checks and expected values in F# |
| GaussianProcesses.Tests | Fit an exact Gaussian process, predict and read the variances in C# |
| GaussianProcesses.FSharp.Tests | The same models and expected values in F# |

Both Pipelines consumers count words with accents, and predict from documents before and after a save. This checks that
no form of the program changes the words. They also predict from other number types, cross-validate with two workers and
reject a damaged file. One ridge query makes the model solve again from exact sums. A loaded pipeline must predict the
same bits as the one that was saved. Other values may differ from the expected value by at most 1e-12.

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
case. One variance needs the higher-precision arithmetic. They also predict through a pipeline, and check that `Save`
refuses the model and writes nothing.

The second command publishes every consumer as ordinary, trimmed and Native AOT programs. Each form must print the same
values to six decimals. They print no more digits, because the last bits of a sum can depend on the vector instructions
that a form uses.

The third command publishes the same consumers for the browser and runs them in Node.js. They must print the same
values there too.

The contract leaves out MachineLearning.Bayesian, MachineLearning.Explainability.Plot, MachineLearning.MLNet,
MachineLearning.Onnx and MachineLearning.Trees. These projects are unpublished, so the checks print a warning and skip
them.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[reference]: ../test/Axiotypic.MachineLearning.GaussianProcesses.Tests/ReferenceValues/README.md
