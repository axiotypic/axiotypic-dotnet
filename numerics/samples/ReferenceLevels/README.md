# Compare four codings of a category

[ReferenceLevels.cs](ReferenceLevels.cs) and [ReferenceLevels.fsx](ReferenceLevels.fsx) describe the points of three
teams with four codings, and show that all four give the same fitted values. The
[guide](../../../site/guides/modeling/choose-a-reference-level.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/ReferenceLevels/ReferenceLevels.cs -c Release --
dotnet fsi numerics/samples/ReferenceLevels/ReferenceLevels.fsx
```

Both print the text in [ReferenceLevels.txt](ReferenceLevels.txt), which a test compares and the guide includes.
