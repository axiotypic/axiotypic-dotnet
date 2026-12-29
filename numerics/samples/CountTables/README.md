# Label a table of counts

[CountTables.cs](CountTables.cs) and [CountTables.fsx](CountTables.fsx) label the cells of a table, add up the trials at
each site and find a site with none. The [guide](../../../site/guides/modeling/tabulate-counts.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/CountTables/CountTables.cs -c Release --
dotnet fsi numerics/samples/CountTables/CountTables.fsx
```

Both print the text in [CountTables.txt](CountTables.txt), which a test compares and the guide includes.
