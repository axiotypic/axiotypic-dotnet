# Validate the Learning packages

Learning uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when it
runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages learning
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming learning
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser learning
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| Pipelines.Tests | Train, save, load and predict with ridge, sparse ridge, least squares, the mean and logistic regression in C# |
| Pipelines.FSharp.Tests | The same models and expected values in F# |
| GaussianProcesses.Tests | Fit an exact Gaussian process, predict and read the variances in C# |
| GaussianProcesses.FSharp.Tests | The same models and expected values in F# |

Both Pipelines consumers count words with accents, and predict from documents before and after a save. This checks that
no form of the program changes the words. They also predict from other number types, cross-validate with two workers and
reject a damaged file. One ridge query makes the model solve again from exact sums. A loaded pipeline must predict the
same bits as the one that was saved. Other values may differ from the expected value by at most 1e-12.

Both GaussianProcesses consumers reproduce one of the [scikit-learn cases][reference], within the tolerances of that
case. One variance needs the higher-precision arithmetic. They also predict through a pipeline, and check that `Save`
refuses the model and writes nothing.

The second command publishes every consumer as ordinary, trimmed and Native AOT programs. Each form must print the same
values to six decimals. They print no more digits, because the last bits of a sum can depend on the vector instructions
that a form uses.

The third command publishes the same consumers for the browser and runs them in Node.js. They must print the same
values there too.

The contract leaves out Learning.MLNet and Learning.Onnx. They are not published, so the checks print a warning and skip
them.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[reference]: ../test/Axiotypic.Learning.GaussianProcesses.Tests/ReferenceValues/README.md
