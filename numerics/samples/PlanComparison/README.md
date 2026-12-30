# Fit and compare two studies from one plan

[PlanComparison.cs](PlanComparison.cs) and [PlanComparison.fsx](PlanComparison.fsx) fit a study and its replication with
the settings in a plan, and compare the estimates. The [guide](../../../site/guides/regression/run-an-analysis-plan.qmd)
includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/PlanComparison/PlanComparison.cs -c Release --
dotnet fsi numerics/samples/PlanComparison/PlanComparison.fsx
```

Both print the text in [PlanComparison.txt](PlanComparison.txt), which a test compares and the guide includes.
