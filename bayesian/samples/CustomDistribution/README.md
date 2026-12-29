# Separate sensor bias from measurement noise

A sensor reads a reference temperature twelve times. The readings average one degree above the reference. How
precisely can we estimate that bias, and how far off might the next reading be?

The [C# app](CustomDistribution.cs) and [F# script](CustomDistribution.fsx) use the same synthetic errors and seeds.
They show how to define two distributions with `CustomDistribution`. For these familiar examples you can also use
the built-in `Normal` and `Exponential`.

## Run the sample

From the repository root, run either command with the .NET SDK. Each builds the local libraries as needed.

```shell
dotnet run --file bayesian/samples/CustomDistribution/CustomDistribution.cs -c Release --
dotnet fsi bayesian/samples/CustomDistribution/CustomDistribution.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/CustomDistribution/CustomDistribution.cs` or
`./bayesian/samples/CustomDistribution/CustomDistribution.fsx` directly.

## Read the model

- The bias has a normal prior with mean 0 and standard deviation 2 degrees. The same normal formula describes each
  error, with the bias as its mean and the measurement noise as its standard deviation.
- The noise standard deviation has an exponential prior with rate 1. Its log density at a positive value `x` is
  `-x`. The sampler uses a log coordinate and the model adds the change of variables.
- Each formula describes one value. The draw function takes the inputs in the same order and uses the supplied
  random stream. The mean expression gives the expected response at each joint draw.

## Read the output

Check the divergence count and rank-normalized R-hat first. Then compare the two predictions for the next error.

| Prediction | Mean in degrees | SD in degrees | What varies across draws |
| --- | ---: | ---: | --- |
| Expected | 0.98 | 0.27 | The estimated bias |
| Simulated | 0.98 | 0.99 | The estimated bias and noise in one new reading |

The table gives [reference values](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#customdistribution).
The program estimates them by sampling, so the last digits can differ. Subtracting the estimated bias would correct
the average error. A single corrected reading would still vary by about a degree.

The table of readings estimates the log predictive density for each reading when that reading is left out. Lower
scores indicate less predictable readings. The first and last errors are the furthest from the estimated bias.
Check the warning count in the summary that follows. Its unit numbers start at zero, so unit 0 is reading 1.
