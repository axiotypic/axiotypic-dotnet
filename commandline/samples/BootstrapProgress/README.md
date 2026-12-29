# Show progress during a bootstrap calculation

Estimate the mean of the numbers 1 to 1000 and a 95% percentile interval. Both programs draw the same bootstrap
replicates with seed 811. The default is 99 replicates. Pass a number from 2 to 1,000,000 to change it.

From the repository root, run [BootstrapProgress.cs](BootstrapProgress.cs) or
[BootstrapProgress.fsx](BootstrapProgress.fsx) with the .NET SDK.

```shell
dotnet run --file commandline/samples/BootstrapProgress/BootstrapProgress.cs -c Release
dotnet fsi commandline/samples/BootstrapProgress/BootstrapProgress.fsx
```

Both write the same result to standard output.

```text
Mean 500.5. 95% interval [482.45715, 513.85615].
```

Quick runs can finish before the first update. Try more replicates and save the result to a file. The counts
still go to the terminal through standard error.

```shell
dotnet run --file commandline/samples/BootstrapProgress/BootstrapProgress.cs -c Release -- 1000000 > interval.txt
```

`ResamplingProgress` counts completed replicates. `ProgressDisplay` reads the counts on its own thread, and
`ResultWriter` clears the display before printing the interval. Ctrl+C cancels the calculation. See
[Show progress](../../src/Axiotypic.CommandLine/README.md#show-progress) for log output and how to write a message
while the display is running.
