# Fit people who give the same answer every time

[SameAnswers.cs](SameAnswers.cs) and [SameAnswers.fsx](SameAnswers.fsx) fit yes/no answers from people who each give
only one kind of answer. The [guide](../../../site/guides/regression/mixed-models-of-counts.qmd) includes both programs
and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SameAnswers/SameAnswers.cs -c Release --
dotnet fsi numerics/samples/SameAnswers/SameAnswers.fsx
```

Both print the text in [SameAnswers.txt](SameAnswers.txt), which a test compares and the guide includes.
