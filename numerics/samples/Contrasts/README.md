# Predict means and compare profiles

[Contrasts.cs](Contrasts.cs) and [Contrasts.fsx](Contrasts.fsx) predict scores with known offsets, compare two students
of the same age and remove an interaction. The [guide](../../../site/guides/modeling/compare-profiles.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/Contrasts/Contrasts.cs -c Release --
dotnet fsi numerics/samples/Contrasts/Contrasts.fsx
```

Both print the text in [Contrasts.txt](Contrasts.txt), which a test compares and the guide includes.
