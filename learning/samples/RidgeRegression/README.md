# How does ridge regression change a prediction?

At input 2, ordinary least squares predicts 6 and ridge regression predicts 4.5. Both fit a straight line
to the same three observations. Ridge adds a penalty for a steep slope.

## Run the sample

Run [RidgeRegression.cs](RidgeRegression.cs) or [RidgeRegression.fsx](RidgeRegression.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/RidgeRegression/RidgeRegression.cs -c Release --
dotnet fsi learning/samples/RidgeRegression/RidgeRegression.fsx
```

Both print the same text.

```text
The input scale is 0.816496580927726.
The least squares prediction at input 2 is 6.
The ridge prediction at input 2 is 4.5.
```

## Check the predictions

The [C#](../RegressionStudy.cs) and [F#](../RegressionStudy.fs) helpers define the training rows, the new input
and the ridge pipeline. The pipeline learns the scale of the input and then fits the line.

| Input | Target |
| ---: | ---: |
| -1 | 1 |
| 0 | 4 |
| 1 | 4 |

The mean input is 0 and the mean target is 3. Both lines pass through that point because neither fit penalizes
the intercept. The least squares slope is the sum of the input times the target, 3, divided by the sum of the
squared inputs, 2. At input 2 the prediction is 3 + 1.5 × 2 = 6.

The pipeline divides each input by the training standard deviation, √(2/3). The squared inputs now sum to 3.
The ridge penalty adds 3 to this denominator, so the slope halves. In the original units the slope is 0.75
and the prediction is 3 + 0.75 × 2 = 4.5. Pass the original input to the pipeline. It applies the scale for you.

[SavedPipeline](../SavedPipeline/README.md) transfers this fit between C# and F#.
[GaussianProcess](../GaussianProcess/README.md) estimates a line and its uncertainty from the same three rows.
