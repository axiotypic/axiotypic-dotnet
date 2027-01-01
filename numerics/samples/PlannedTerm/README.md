# Plan a test of a lesson

[PlannedTerm.cs](PlannedTerm.cs) and [PlannedTerm.fsx](PlannedTerm.fsx) calculate the power of a test and the number of
pupils that it needs. The [guide](../../../site/guides/regression/plan-a-test.qmd) includes both programs and explains
them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/PlannedTerm/PlannedTerm.cs -c Release --
dotnet fsi numerics/samples/PlannedTerm/PlannedTerm.fsx
```

Both print the text in [PlannedTerm.txt](PlannedTerm.txt), which a test compares and the guide includes.
