# Find out why a fit failed

[FailedFits.cs](FailedFits.cs) and [FailedFits.fsx](FailedFits.fsx) fit models that succeed and that fail, and give the
reason for each. The [guide](../../../site/guides/regression/handle-a-failed-fit.qmd) includes both programs and
explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/FailedFits/FailedFits.cs -c Release --
dotnet fsi numerics/samples/FailedFits/FailedFits.fsx
```

Both print the text in [FailedFits.txt](FailedFits.txt), which a test compares and the guide includes.
