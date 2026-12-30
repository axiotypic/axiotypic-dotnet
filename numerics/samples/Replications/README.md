# Replicate a study

[Replications.cs](Replications.cs) and [Replications.fsx](Replications.fsx) ask the question of a first study again with
new data, then change the plan and list what changed. The [guide](../../../site/guides/modeling/replicate-a-study.qmd)
includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/Replications/Replications.cs -c Release --
dotnet fsi numerics/samples/Replications/Replications.fsx
```

Both print the text in [Replications.txt](Replications.txt), which a test compares and the guide includes.
