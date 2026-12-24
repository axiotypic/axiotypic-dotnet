# Validate the Learning package

Learning uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when it
runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages learning
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming learning
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser learning
```

The [package contract](PackageContract.jsonc) lists the package, its dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| Pipelines.Tests | Train, save, load and predict with ridge, least squares and the mean in C# |
| Pipelines.FSharp.Tests | The same models and expected values in F# |

Both consumers also predict from other number types, cross-validate with two workers and reject a damaged file. One
ridge query makes the model solve again from exact sums. A loaded pipeline must predict the same bits as the one that was
saved. Other values may differ from the expected value by at most 1e-12.

The second command publishes both consumers as ordinary, trimmed and Native AOT programs. Each form must print the same
values to six decimals. They print no more digits, because the last bits of a sum can depend on the vector instructions
that a form uses.

The third command publishes the same two consumers for the browser and runs them in Node.js. They must print the same
values there too.

The contract leaves out Learning.GaussianProcesses. It is not published, so the checks print a warning and skip it.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).
