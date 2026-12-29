# Compare two ways an input can affect an outcome

In this example, changing the input `A` can affect the outcome `D` directly and through a third variable, `M`. The
program fits a model to 12 simulated observations. It then compares the mean outcome at `A = 0` and `A = 1`.

Read the `Change` column. In the first row, `M` responds to the input. In the second, the program holds `M` at 1 for
both inputs. The changes have opposite signs. See [Scenario.cs](Scenario.cs) for how the C# version sets up the two
comparisons.

## Run the sample

From the repository root, run [Mediation.cs](Mediation.cs) or [Mediation.fsx](Mediation.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/Mediation/Mediation.cs -c Release --
dotnet fsi bayesian/samples/Mediation/Mediation.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/Mediation/Mediation.cs` or
`./bayesian/samples/Mediation/Mediation.fsx` directly.
