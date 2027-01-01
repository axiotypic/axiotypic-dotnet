# Compare distances in any direction

A route goes 3 km east and 4 km north, then 8 km east and 6 km south. The legs are 5 km and 10 km long. They point in
different directions, so a reader can compare them only if one kilometer has the same length on both axes.

`WithEqualUnits` makes the plot area lower or narrower until that is true. The limits stay the same. On the page, the
second leg is exactly twice as long as the first.

## Run the sample

Run [EqualUnits.cs](EqualUnits.cs) or [EqualUnits.fsx](EqualUnits.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/EqualUnits/EqualUnits.cs -c Release --
dotnet fsi plot/samples/EqualUnits/EqualUnits.fsx
```

Both commands write `artifacts/plots/EqualUnits.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
