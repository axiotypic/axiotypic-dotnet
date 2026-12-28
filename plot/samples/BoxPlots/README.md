# Compare waiting times by route

The North route has waits of 2, 3, 4, 5 and 14 minutes. Its box runs from 3 to 5 with a median of 4.
The upper fence is 5 + 1.5 × (5 − 3) = 8. The longest wait inside it is 5, so the upper whisker coincides
with the edge of the box. The point at 14 is an outlier.

The South route has waits of 3, 5, 7 and 9 minutes. Linear interpolation gives quartiles of 4.5, 6 and 7.5.
Both extreme observations fall inside the fences, so the whiskers reach 3 and 9.

## Run the sample

Run [BoxPlots.cs](BoxPlots.cs) or [BoxPlots.fsx](BoxPlots.fsx) from the repository root.

```shell
dotnet run --file plot/samples/BoxPlots/BoxPlots.cs -c Release --
dotnet fsi plot/samples/BoxPlots/BoxPlots.fsx
```

Both commands write `artifacts/plots/BoxPlots.svg` and print its description and path. To choose another directory, pass
its path after `--` in C# or after the script name in F#.
