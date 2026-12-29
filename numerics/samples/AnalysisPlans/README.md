# State a question in an analysis plan

[AnalysisPlans.cs](AnalysisPlans.cs) and [AnalysisPlans.fsx](AnalysisPlans.fsx) save a plan, load it, bind the rows of a
study and find three rows that are absent. The [guide](../../../site/guides/modeling/plan-an-analysis.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/AnalysisPlans/AnalysisPlans.cs -c Release --
dotnet fsi numerics/samples/AnalysisPlans/AnalysisPlans.fsx
```

Both print the text in [AnalysisPlans.txt](AnalysisPlans.txt), which a test compares and the guide includes.
