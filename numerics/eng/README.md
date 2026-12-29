# Validate the Numerics packages

The numerics family uses the [shared package checks](../../eng/packages/README.md), which explain what each check does
and when it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages numerics
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming numerics
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser numerics
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| DataFrames.Tests | Read and write plain dates and missing dates with source-generated JSON in C# |
| GroupSummaries.Tests | Check sums, minima, maxima, distinct counts and a custom sum in C# with DataFrames alone. |
| GroupSummaries.FSharp.Tests | Add Statistics to the F# pipeline and check sample variance, standard deviation, median, quantile and a custom sum. |
| Import.Tests | Read the [attendance example][attendance] from records and a `DataTableReader` in C#. Compare the frames and the grouped counts and means, with and without hours at site B. Keep the position of each accepted row, and keep batches after the reader closes. |
| Import.FSharp.Tests | The same example and expected values in F#, with DataFrames.FSharp and text that needs a conversion |
| Csv.Tests | The same example from CSV, records and a `DataTableReader` in C#. Compare the written file with the expected text and read it back. Skip rows with the wrong width, and stop at broken quotes. |
| Csv.FSharp.Tests | The CSV example and expected values in F# |
| GaussianProcesses.Tests | Each kernel matches known values in C# |
| GaussianProcesses.FSharp.Tests | The same kernels and expected values in F# |
| Modeling.Tests | Bind named columns, then compare the builder and formulas for the same columns, matrix, counts and predictions in C#. Print the frame. |
| Modeling.FSharp.Tests | The same models and expected values in F#, with columns bound by DataFrames.FSharp |
| Regression.Tests | The Regression half of the [shared Gaussian test][gaussian] in C# |
| Regression.FSharp.Tests | The same test in F#, and the mean response from Statistics.FSharp |

Each consumer references only the package it is named after, apart from FSharp.Core, DataFrames.FSharp and
Statistics.FSharp in F#. Their graphs show that:

- Import brings in DataFrames, but no CSV parser, database driver or learning library
- Csv brings in Import and nothing else that Import does not
- the kernels bring in Numerics alone
- Modeling brings in DataFrames and Statistics but not the kernels
- Regression brings in Modeling

The columns, matrix, counts, imported values and grouped results must match exactly. Covariances, predictions and fitted
values may differ from the expected value by at most 1e-12.

The second command publishes DataFrames.Tests and the four import consumers as ordinary, trimmed and Native AOT programs.
The third publishes every consumer as an ordinary program and for the browser, and runs the second one in Node.js.
All must print the same lines. They print calculated values to at most six decimals, because the last bits can
differ in the browser.

The contract leaves out Numerics.AutomaticDifferentiation, Statistics.Categorical and Statistics.Forecasting. They are in
development.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

[attendance]: ../../docs/data-frames-plan.md#stage-2-import-without-losing-information
[gaussian]: ../../docs/statistical-modelling-plan.md#shared-gaussian-acceptance-test
