# Save a mixed-effects fit

[SavedMixedFit.cs](SavedMixedFit.cs) and [SavedMixedFit.fsx](SavedMixedFit.fsx) save a model of four schools, load it,
and predict and test with the copy. The [guide](../../../site/guides/regression/save-a-mixed-model.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SavedMixedFit/SavedMixedFit.cs -c Release --
dotnet fsi numerics/samples/SavedMixedFit/SavedMixedFit.fsx
```

Both print the text in [SavedMixedFit.txt](SavedMixedFit.txt), which a test compares and the guide includes.
