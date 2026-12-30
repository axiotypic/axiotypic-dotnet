# Count successes and trials

[SuccessCounts.cs](SuccessCounts.cs) and [SuccessCounts.fsx](SuccessCounts.fsx) specify one binomial model in three
ways, and turn log odds into a probability and an expected count. The
[guide](../../../site/guides/modeling/model-counts.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SuccessCounts/SuccessCounts.cs -c Release --
dotnet fsi numerics/samples/SuccessCounts/SuccessCounts.fsx
```

Both print the text in [SuccessCounts.txt](SuccessCounts.txt), which a test compares and the guide includes.
