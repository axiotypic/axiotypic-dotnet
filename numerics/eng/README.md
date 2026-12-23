# Validate the Numerics packages

Numerics uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when it
runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages numerics
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| Modeling.Tests | The builder and the formulas give the same columns, matrix, counts and predictions in C# |
| Modeling.FSharp.Tests | The same models and expected values in F# |
| Regression.Tests | The Regression half of the [shared Gaussian test][gaussian] in C# |
| Regression.FSharp.Tests | The same test in F#, and the mean response from Numerics.FSharp |

The Modeling consumers reference only Modeling, and Regression.Tests references only Regression. Their graphs show that
Modeling brings in Numerics, and that Regression brings in both.

The columns, matrix and counts must match exactly. Predictions and fitted values may differ from the expected value by
at most 1e-12.

The contract leaves out Numerics.AutomaticDifferentiation and Numerics.GaussianProcesses. They are not published, so the
checks print a warning and skip them.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[gaussian]: ../../docs/statistical-modelling-plan.md#shared-gaussian-acceptance-test
