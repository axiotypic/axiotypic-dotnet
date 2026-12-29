# Validate the Numerics packages

The numerics family uses the [shared package checks](../../eng/packages/README.md), which explain what each check does
and when it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages numerics
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser numerics
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| GroupSummaries.Tests | Check sums, minima, maxima, distinct counts and a custom sum in C# with DataFrames alone. |
| GroupSummaries.FSharp.Tests | Add Statistics to the F# pipeline and check sample variance, standard deviation, median, quantile and a custom sum. |
| GaussianProcesses.Tests | Each kernel matches known values in C# |
| GaussianProcesses.FSharp.Tests | The same kernels and expected values in F# |
| Modeling.Tests | Bind named columns, then compare the builder and formulas for the same columns, matrix, counts and predictions in C#. Print the frame. |
| Modeling.FSharp.Tests | The same models and expected values in F#, with columns bound by DataFrames.FSharp |
| Regression.Tests | The Regression half of the [shared Gaussian test][gaussian] in C# |
| Regression.FSharp.Tests | The same test in F#, and the mean response from Statistics.FSharp |

The GaussianProcesses and Modeling consumers reference only those packages, apart from FSharp.Core and DataFrames.FSharp
in F#. Regression.Tests references only Regression. Their graphs show that the kernels bring in Numerics alone, that
Modeling also brings in DataFrames and Statistics but not the kernels, and that Regression brings in Modeling.

The columns, matrix and counts must match exactly. Covariances, predictions and fitted values may differ from
the expected value by at most 1e-12.

The second command publishes every consumer as an ordinary program and for the browser, and runs the second one in
Node.js. Both must print the same values to six decimals. They print no more digits, because the last bits can differ in
the browser.

The contract leaves out Numerics.AutomaticDifferentiation, DataFrames.Import, DataFrames.Csv, Statistics.Categorical and
Statistics.Forecasting. They are in development.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[gaussian]: ../../docs/statistical-modelling-plan.md#shared-gaussian-acceptance-test
