# Check a logistic regression

[LogitChecks.cs](LogitChecks.cs) and [LogitChecks.fsx](LogitChecks.fsx) check how well a model of success rates
describes its rows, and what changes without the first one. The
[guide](../../../site/guides/regression/check-a-logistic-regression.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/LogitChecks/LogitChecks.cs -c Release --
dotnet fsi numerics/samples/LogitChecks/LogitChecks.fsx
```

Both print the text in [LogitChecks.txt](LogitChecks.txt), which a test compares and the guide includes.
