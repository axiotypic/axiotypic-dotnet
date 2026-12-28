# Predict a score with a known offset

Each score includes a known shift. Subtracting the shifts from the three scores gives 1, 4 and 4 at `x = -1, 0, 1`.
The fitted line has intercept 3 and slope 1.5. At `x = 2` with no shift, the model predicts a mean score of 6.
The 50% prediction interval describes the range for a single new score.

The sample tests whether the slope is zero. With one slope, squaring the t statistic gives the same value as the
Wald and nested F tests. The sample also shuffles the residuals of the model without the slope.

The last section uses a separate experiment with a binary outcome. Of the 720 possible orders of the six observations,
72 give a result at least as extreme as the one observed. The exact p-value is 0.1.

## Run the sample

From the repository root, run [GaussianRegression.cs](GaussianRegression.cs) or [GaussianRegression.fsx](GaussianRegression.fsx)
with the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/GaussianRegression/GaussianRegression.cs -c Release --
dotnet fsi numerics/samples/GaussianRegression/GaussianRegression.fsx
```

On macOS and Linux, you can also run `./numerics/samples/GaussianRegression/GaussianRegression.cs`
or `./numerics/samples/GaussianRegression/GaussianRegression.fsx` directly.
