# Predict a new child's score from earlier tests

The sample fits a model to scores from 60 children. It saves what it learned about the group, then uses that information
to predict a new child's average score at 60 months.

Row `0` uses only the group data. Rows `1` through `3` add the child's tests at 30, 42 and 54 months in turn. Watch
how the interval between the 5% and 95% columns changes. Compare row `3` with `refit`, where the program fits the model
again with all 61 children.

The effective sample size (ESS) estimates how many independent draws would give a mean with the same precision.
A large Pareto k warns that a few draws carry much of the weight. Rows `0` and `refit` show `NaN` because neither
uses an importance update.

## Run the sample

From the repository root, run [Updating.cs](Updating.cs) or [Updating.fsx](Updating.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/Updating/Updating.cs -c Release --
dotnet fsi bayesian/samples/Updating/Updating.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/Updating/Updating.cs` or
`./bayesian/samples/Updating/Updating.fsx` directly.
