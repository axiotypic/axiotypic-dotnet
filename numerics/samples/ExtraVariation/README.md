# Allow for extra variation in counts

[ExtraVariation.cs](ExtraVariation.cs) and [ExtraVariation.fsx](ExtraVariation.fsx) compare two groups of counts that
vary more than a Poisson model says. The [guide](../../../site/guides/regression/allow-for-extra-variation.qmd) includes
both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/ExtraVariation/ExtraVariation.cs -c Release --
dotnet fsi numerics/samples/ExtraVariation/ExtraVariation.fsx
```

Both print the text in [ExtraVariation.txt](ExtraVariation.txt), which a test compares and the guide includes.
