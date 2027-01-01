# Record a fit and cancel one

[FitControls.cs](FitControls.cs) and [FitControls.fsx](FitControls.fsx) set the limits of a fit, save its record and
cancel another fit. The [guide](../../../site/guides/regression/control-a-fit.qmd) includes both programs and explains
them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/FitControls/FitControls.cs -c Release --
dotnet fsi numerics/samples/FitControls/FitControls.fsx
```

Both print the text in [FitControls.txt](FitControls.txt), which a test compares and the guide includes.
