# Choose the factorization of a mixed model

[SparseAndDense.cs](SparseAndDense.cs) and [SparseAndDense.fsx](SparseAndDense.fsx) fit one model with the sparse and
the dense factorization. The [guide](../../../site/guides/regression/limits-of-mixed-models.qmd) includes both programs
and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SparseAndDense/SparseAndDense.cs -c Release --
dotnet fsi numerics/samples/SparseAndDense/SparseAndDense.fsx
```

Both print the text in [SparseAndDense.txt](SparseAndDense.txt), which a test compares and the guide includes.
