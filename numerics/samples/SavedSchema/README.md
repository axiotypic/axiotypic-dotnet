# Save and load a schema

[SavedSchema.cs](SavedSchema.cs) and [SavedSchema.fsx](SavedSchema.fsx) save the rules for the columns of a design to a
file, load them and encode a new row. The [guide](../../../site/guides/modeling/save-a-schema.qmd) includes both
programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SavedSchema/SavedSchema.cs -c Release --
dotnet fsi numerics/samples/SavedSchema/SavedSchema.fsx
```

Both print the text in [SavedSchema.txt](SavedSchema.txt), which a test compares and the guide includes.
