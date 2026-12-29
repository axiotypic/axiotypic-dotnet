# Write a model as a formula

[Formulas.cs](Formulas.cs) and [Formulas.fsx](Formulas.fsx) fit a line with and without an intercept, then let a slope
differ by group with formulas over series and over names. The [guide](../../../site/guides/modeling/write-a-formula.qmd)
includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/Formulas/Formulas.cs -c Release --
dotnet fsi numerics/samples/Formulas/Formulas.fsx
```

Both print the text in [Formulas.txt](Formulas.txt), which a test compares and the guide includes.
