# Which instrument gave each reading?

Two instruments measure a known zero. The precise one has a standard deviation of 1 and the coarse one has a
standard deviation of 5. The labels have been lost. Given readings of 0.1, −0.2 and 4.0, how likely is each
instrument to have made each measurement?

## Run the sample

From the repository root, use the .NET SDK to run [NormalMixture.cs](NormalMixture.cs) or
[NormalMixture.fsx](NormalMixture.fsx). Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/NormalMixture/NormalMixture.cs -c Release --
dotnet fsi bayesian/samples/NormalMixture/NormalMixture.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/NormalMixture/NormalMixture.cs` or
`./bayesian/samples/NormalMixture/NormalMixture.fsx` directly.

## Read the results

Look for zero divergences and a rank-normalized R-hat close to one. The mean precise fraction estimates the chance
that a new reading will come from the precise instrument, before you see its value. Here that chance is about 52%.

The table conditions on each reading. For 0.1 and −0.2, the precise instrument has about a 79% chance. A reading
of 4.0 is four standard deviations from zero for that instrument, so the coarse instrument has about a 99.5% chance.
The two probabilities in each row sum to one.

## Combine the instruments within each row

[NormalMixtureModel.cs](NormalMixtureModel.cs) and the F# script give the precise fraction p a uniform prior.
NUTS samples p. Conditional on p, the readings choose their instruments independently.

1. Call `Normal.LogDensities` for each instrument. Add `Log(p)` to the precise terms and `Log(1 - p)` to the coarse ones.
2. Use `LogAddExp` to combine the alternatives within each row. Pass the sum of those row terms to `AddLogDensity`.
3. At each draw, `Exp(precise - rows)` gives the conditional probability of the precise instrument for each reading.
   The means from `fit["precise"].Summary(i)` average those probabilities with the draw weights.

The [sample tests](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/MarginalizationTests.cs) check the output against
all eight possible assignments. Compare [ChangeYear](../ChangeYear/), where one unknown applies to every observation.
