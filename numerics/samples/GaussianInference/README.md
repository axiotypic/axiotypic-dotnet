# Predict and test with one line

[GaussianInference.cs](GaussianInference.cs) and [GaussianInference.fsx](GaussianInference.fsx) predict a mean and a new
score, and test the slope of a line. The [guide](../../../site/guides/regression/predict-and-test.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/GaussianInference/GaussianInference.cs -c Release --
dotnet fsi numerics/samples/GaussianInference/GaussianInference.fsx
```

Both print the text in [GaussianInference.txt](GaussianInference.txt), which a test compares and the guide includes.
