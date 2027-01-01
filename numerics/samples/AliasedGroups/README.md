# Compare groups in an aliased design

[AliasedGroups.cs](AliasedGroups.cs) and [AliasedGroups.fsx](AliasedGroups.fsx) fit a design in which a column repeats
others, and estimate the difference between two groups. The
[guide](../../../site/guides/regression/estimate-aliased-contrasts.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/AliasedGroups/AliasedGroups.cs -c Release --
dotnet fsi numerics/samples/AliasedGroups/AliasedGroups.fsx
```

Both print the text in [AliasedGroups.txt](AliasedGroups.txt), which a test compares and the guide includes.
