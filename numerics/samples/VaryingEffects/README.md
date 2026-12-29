# Vary an intercept and a slope by school

[VaryingEffects.cs](VaryingEffects.cs) and [VaryingEffects.fsx](VaryingEffects.fsx) declare a line for a population and
the deviations of three schools from it, then look up the schools of new rows. The
[guide](../../../site/guides/modeling/vary-by-group.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/VaryingEffects/VaryingEffects.cs -c Release --
dotnet fsi numerics/samples/VaryingEffects/VaryingEffects.fsx
```

Both print the text in [VaryingEffects.txt](VaryingEffects.txt), which a test compares and the guide includes.
