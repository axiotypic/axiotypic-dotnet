# Give a range for a yearly surplus

[YearlySurplus.cs](YearlySurplus.cs) and [YearlySurplus.fsx](YearlySurplus.fsx) forecast a year of income, subtract two
uncertain costs and give a range for what is left. They then change one input at a time. All the figures are invented.
The [guide](../../../site/guides/numerics/plan-a-yearly-surplus.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/YearlySurplus/YearlySurplus.cs -c Release --
dotnet fsi numerics/samples/YearlySurplus/YearlySurplus.fsx
```

Both print the text in [YearlySurplus.txt](YearlySurplus.txt), which a test compares and the guide includes.
