# Save a fit and make a small file

[SavedFit.cs](SavedFit.cs) and [SavedFit.fsx](SavedFit.fsx) save and load a line, and reduce another saved fit to a
small file for predictions. The [guide](../../../site/guides/regression/save-a-fit.qmd) includes both programs and
explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SavedFit/SavedFit.cs -c Release --
dotnet fsi numerics/samples/SavedFit/SavedFit.fsx
```

Both print the text in [SavedFit.txt](SavedFit.txt), which a test compares and the guide includes.
