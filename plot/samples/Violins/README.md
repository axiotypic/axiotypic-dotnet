# Compare the shape of waiting times

Each route has its waits in minutes. A violin is wide where many waits lie. Most waits on the North route are close to 4
minutes, and one of 14 makes a small bulge far above them. The waits on the South route are longer and spread out more.

The option `Lower = 0` tells the density that no wait is negative, so no shape goes below zero. Both shapes have the
same area, which is the default. South is therefore less wide at its widest place. The bar in each shape runs from the
lower to the upper quartile, and its light dot is the median.

The West route has only three waits. That is too few for a shape, so the plot shows each wait as a point.

## Run the sample

Run [Violins.cs](Violins.cs) or [Violins.fsx](Violins.fsx) from the repository root.

```shell
dotnet run --file plot/samples/Violins/Violins.cs -c Release --
dotnet fsi plot/samples/Violins/Violins.fsx
```

Both commands write `artifacts/plots/Violins.svg` and print its description and path. To choose another directory, pass
its path after `--` in C# or after the script name in F#.
