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
| Arrow.Tests | Exchange a nullable integer, a date and an ordered category through an Arrow file. Check the unused level and a value label. |
| GroupSummaries.Tests | Check sums, minima, maxima, distinct counts, a custom sum, running totals, filled gaps and rolling counts, sums and means in C# with DataFrames alone. |
| GroupSummaries.FSharp.Tests | Add Statistics to the F# pipeline and check sample variance, standard deviation, median, quantile, a custom sum, running totals, filled gaps and rolling counts, sums and means. |
| Import.Tests | Read the [attendance example][attendance] from records and a `DataTableReader` in C#. Compare the frames and the grouped counts and means, with and without hours at site B. Keep the position of each accepted row, and keep batches after the reader closes. Present the frame as a reader and read it back. Read the visits from a file with fixed positions. |
| Import.FSharp.Tests | The same example, round trip and expected values in F#, with DataFrames.FSharp and text that needs a conversion |
| Csv.Tests | The same example from CSV, records and a `DataTableReader` in C#. Compare the written file with the expected text and read it back. Skip rows with the wrong width, and stop at broken quotes. |
| Csv.FSharp.Tests | The CSV example and expected values in F# |
| Spss.Tests | Read the [survey of the sample][survey] in C#, with and without compression. Compare the values, reasons, labels and means with those of pyreadstat. Then check the codes of text answers, dates, a file in a Windows encoding, and files cut at every length. Write three files and read them again. |
| Spss.FSharp.Tests | The same survey and expected values in F#, and a written file |
| GaussianProcesses.Tests | Each kernel matches known values in C# |
| GaussianProcesses.FSharp.Tests | The same kernels and expected values in F# |
| Modeling.Tests | Bind named columns, then compare the builder and formulas for the same columns, matrix, counts and predictions in C#. Print the frame. |
| Modeling.FSharp.Tests | The same models and expected values in F#, with columns bound by DataFrames.FSharp |
| Regression.Tests | The Regression half of the [shared Gaussian test][gaussian] in C# |
| Regression.FSharp.Tests | The same test in F#, and the mean response from Statistics.FSharp |

Each consumer references only the package it is named after, apart from FSharp.Core, DataFrames.FSharp and
Statistics.FSharp in F#. Their graphs show that:

- Import brings in DataFrames, but no CSV parser, database driver or learning library
- Csv and Spss each bring in Import and nothing else that Import does not
- Arrow brings in Apache.Arrow and Apache.Arrow.Scalars. DataFrames alone needs neither.
- the kernels bring in Numerics alone
- Modeling brings in DataFrames and Statistics but not the kernels
- Regression brings in Modeling

The columns, matrix, counts, imported values and grouped results must match exactly. Covariances, predictions and fitted
values may differ from the expected value by at most 1e-12.

The second command publishes the consumers listed under `trimmedConsumers` as ordinary, trimmed and Native AOT programs.
The third publishes the consumers listed under `browserConsumers` as ordinary programs and for the browser.
It runs the browser builds in Node.js. All forms must print the same lines. They print calculated values to at most six
decimals because the last bits can differ in the browser.

The contract leaves out Numerics.AutomaticDifferentiation, Statistics.Categorical, Statistics.Forecasting and
Statistics.ItemResponse. They are in development.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).

## Check Arrow files

With Apache.Arrow 23.0.0 and .NET SDK 11.0.101 on macOS Arm64, the ordinary, fully trimmed and Native AOT builds of
Arrow.Tests each printed `3 rows, 3 levels, Below target`. The trimmer and Native AOT compiler reported no warnings.
The check covers the IPC file reader and writer with dictionary and label metadata.

The [Arrow tests](../test/Axiotypic.DataFrames.Arrow.Tests) read the committed files without Python. To check the
opposite direction, run the package example against the checkout. Then use the locked Python environment to read
its file and check types, values, missing entries, dictionary order, unused levels and label metadata.

```shell
mkdir -p artifacts
dotnet run --file numerics/eng/WriteArrow.cs -c Release -- artifacts/dotnet.arrow
cd numerics/test/Axiotypic.DataFrames.Arrow.Tests/Fixtures
uv run --locked exchange.py ../../../../artifacts/dotnet.arrow
```

From that same directory, run `uv run --locked exchange.py` without arguments to regenerate the committed files.
`python.arrow` holds three rows in two batches. Its timestamps include one tick before the Unix epoch. `pandas.arrow` holds
text and a category as pandas writes them by default, with a batch that has no rows. `pandas-string.arrow` holds the same
data with 32-bit offsets.

### Files that axiotypic-python also tests

`survey.arrow`, `typed.arrow`, `empty.arrow` and `precise.arrow` are for two repositories. The tests here check that they
still match what .NET writes. [axiotypic-python](https://github.com/axiotypic/axiotypic-python) copies them, and tests
that its reader keeps every label. If you change the format, write them again and tell that repository:

```shell
dotnet run --file numerics/eng/WriteSharedFiles.cs -- numerics/test/Axiotypic.DataFrames.Arrow.Tests/Fixtures
```

The rows are in [SharedFiles.cs](../test/Axiotypic.DataFrames.Arrow.Tests/SharedFiles.cs), and the survey is the
[sample for SPSS files][survey]. All of the data is invented.

## Check SPSS files

The [SPSS tests](../test/Axiotypic.DataFrames.Spss.Tests) compare what they read with a record of what pyreadstat
reads. One of the files, `written.sav`, comes from this library, so the tests also check the writer without Python.
After a change to the writer or to `WrittenFile.cs`, write that file again and let pyreadstat read it.

```shell
dotnet run --file numerics/eng/WriteSpss.cs -c Release -- numerics/test/Axiotypic.DataFrames.Spss.Tests/Fixtures/written.sav
cd numerics/test/Axiotypic.DataFrames.Spss.Tests/Fixtures
uv run --locked fixtures.py
```

Then read the difference in `expected.json`. It should show only what you meant to change.

[attendance]: ../../docs/data-frames-plan.md#stage-2-import-without-losing-information
[gaussian]: ../../docs/statistical-modelling-plan.md#shared-gaussian-acceptance-test
[survey]: ../samples/SpssSurvey/README.md
