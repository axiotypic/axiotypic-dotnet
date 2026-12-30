# Predict from a saved regression

[SavedPredictor.cs](SavedPredictor.cs) and [SavedPredictor.fsx](SavedPredictor.fsx) fit a Poisson model of visits, save
a small file for predictions, and predict from it. The
[guide](../../../site/guides/modeling/predict-from-a-saved-regression.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SavedPredictor/SavedPredictor.cs -c Release --
dotnet fsi numerics/samples/SavedPredictor/SavedPredictor.fsx
```

Both print the text in [SavedPredictor.txt](SavedPredictor.txt), which a test compares and the guide includes.
