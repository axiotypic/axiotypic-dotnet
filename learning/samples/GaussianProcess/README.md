# How uncertain is a prediction?

At input 2, the model predicts 4.25. How much uncertainty is there about the height of the line?
How much is there about a new measurement at that input?

## Run the sample

Run [GaussianProcess.cs](GaussianProcess.cs) or [GaussianProcess.fsx](GaussianProcess.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/GaussianProcess/GaussianProcess.cs -c Release --
dotnet fsi learning/samples/GaussianProcess/GaussianProcess.fsx
```

Both print the same text.

```text
The mean at input 2 is 4.25.
The latent variance is 1.58333333333333.
The observation variance is 2.58333333333333.
```

## Check the mean

The [C#](../RegressionStudy.cs) and [F#](../RegressionStudy.fs) helpers supply the same three observations
as [RidgeRegression](../RidgeRegression/README.md). The inputs are -1, 0 and 1. The targets are 1, 4 and 4.

A constant kernel plus a linear kernel gives a Gaussian process whose curves are straight lines. Here the
intercept and slope start with independent normal distributions, each with mean 0 and variance 1.
Measurement noise also has variance 1.

The inputs sum to zero, so we can calculate the intercept and slope separately. The prior adds 1 to each
denominator. This pulls both estimates toward zero. The ridge sample leaves the intercept unpenalized.

| Quantity | Mean after fitting | Variance after fitting |
| --- | ---: | ---: |
| Intercept | Sum of targets / (3 rows + 1) = 9/4 | 1/4 |
| Slope | Sum of input × target / (sum of squared inputs + 1) = 3/3 | 1/3 |

At input 2, the mean is 9/4 + 2 × 1 = 4.25.

## Check the variances

The intercept and slope remain independent for these centered inputs. Multiplying the slope by 2 multiplies
its variance by 4. The variance of the height of the line, called the latent variance, is 1/4 + 4 × 1/3 = 19/12.

A new measurement adds independent noise with variance 1. Its variance is 19/12 + 1 = 31/12. The mean stays the same.
