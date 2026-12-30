# Build a design matrix and encode new rows

[DesignMatrix.cs](DesignMatrix.cs) and [DesignMatrix.fsx](DesignMatrix.fsx) turn the age and group of nine students into
the columns of a model, then encode two new students in the same way. The
[guide](../../../site/guides/modeling/build-a-design.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/DesignMatrix/DesignMatrix.cs -c Release --
dotnet fsi numerics/samples/DesignMatrix/DesignMatrix.fsx
```

Both print the text in [DesignMatrix.txt](DesignMatrix.txt), which a test compares and the guide includes.
