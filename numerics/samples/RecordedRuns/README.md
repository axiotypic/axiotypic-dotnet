# Record a run and repeat it

[RecordedRuns.cs](RecordedRuns.cs) and [RecordedRuns.fsx](RecordedRuns.fsx) fit one of the two methods in a plan, save a
record of the run, repeat the calculation analyze the same rows with a simpler model and list both answers. The
[guide](../../../site/guides/modeling/record-a-run.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/RecordedRuns/RecordedRuns.cs -c Release --
dotnet fsi numerics/samples/RecordedRuns/RecordedRuns.fsx
```

Both print the text in [RecordedRuns.txt](RecordedRuns.txt), which a test compares and the guide includes.
