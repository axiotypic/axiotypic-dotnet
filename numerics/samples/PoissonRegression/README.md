# Compare event rates with unequal observation times

A count of four events over two hours gives the same observed rate as two events in one hour. The model accounts
for the time observed by adding its logarithm to the predicted log rate. The builder and the two formulas give
the same fitted counts.

The first example has only eight rows. When the sample draws rows with replacement, some draws can leave too
little information to fit the model. The sample reports the number of failed fits. A lower limit of `NaN` means
that the bootstrap could not give an interval.

The second example has 12 observations per group and equal observation times. The groups record 30 and 52 events.
The log rate ratio is `log(52 / 30)`, about 0.55. The sample uses 1,999 draws to estimate a 95% interval.

## Run the sample

From the repository root, run [PoissonRegression.cs](PoissonRegression.cs) or [PoissonRegression.fsx](PoissonRegression.fsx)
with the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/PoissonRegression/PoissonRegression.cs -c Release --
dotnet fsi numerics/samples/PoissonRegression/PoissonRegression.fsx
```

On macOS and Linux, you can also run `./numerics/samples/PoissonRegression/PoissonRegression.cs`
or `./numerics/samples/PoissonRegression/PoissonRegression.fsx` directly.
