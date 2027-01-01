# Share a report of a run

[SharedReports.cs](SharedReports.cs) and [SharedReports.fsx](SharedReports.fsx) make a public report from a private
record, save it and read it again. They then analyze the same rows again, and make a report that lists both analyses.
The [guide](../../../site/guides/modeling/share-a-report.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SharedReports/SharedReports.cs -c Release --
dotnet fsi numerics/samples/SharedReports/SharedReports.fsx
```

Both print the text in [SharedReports.txt](SharedReports.txt), which a test compares and the guide includes.
