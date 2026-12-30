# Summarize survey answers and scores

[Summaries.cs](Summaries.cs) and [Summaries.fsx](Summaries.fsx) count survey answers, average scores with one missing
and compare two rules for a median. The [guide](../../../site/guides/measurements/summarize-columns.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file measurements/samples/Summaries/Summaries.cs -c Release --
dotnet fsi measurements/samples/Summaries/Summaries.fsx
```

Both print the text in [Summaries.txt](Summaries.txt), which a test compares and the guide includes.
