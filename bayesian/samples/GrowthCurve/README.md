# Predict a test score by age

The sample fits a smooth curve to simulated scores from 300 children. Each test has 60 questions. At each of seven ages,
the program compares the average score with the score of one more child.

Look at the 5% and 95% columns at 60 months. The `expected` row shows uncertainty in the average. The `simulated` row
also includes differences among children of the same age. Its interval is wider.

Check the first line for divergences. These are steps where the sampler had trouble following the model. If you see
any, check the [sampling diagnostics](../../src/Axiotypic.Bayesian/README.md#check-convergence-and-sampling-precision)
before you rely on the estimates.

## Run the sample

From the repository root, run [GrowthCurve.cs](GrowthCurve.cs) or [GrowthCurve.fsx](GrowthCurve.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/GrowthCurve/GrowthCurve.cs -c Release --
dotnet fsi bayesian/samples/GrowthCurve/GrowthCurve.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/GrowthCurve/GrowthCurve.cs` or
`./bayesian/samples/GrowthCurve/GrowthCurve.fsx` directly.
