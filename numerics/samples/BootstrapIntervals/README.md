# Bootstrap a comparison of two groups

[BootstrapIntervals.cs](BootstrapIntervals.cs) and [BootstrapIntervals.fsx](BootstrapIntervals.fsx) test the difference
between two rates by simulation, and find its interval from resampled rows. The
[guide](../../../site/guides/regression/bootstrap-a-fit.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/BootstrapIntervals/BootstrapIntervals.cs -c Release --
dotnet fsi numerics/samples/BootstrapIntervals/BootstrapIntervals.fsx
```

Both print the text in [BootstrapIntervals.txt](BootstrapIntervals.txt), which a test compares and the guide includes.
