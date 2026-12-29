# Share a legend entry between bars and points

The bars have heights 2 for West and 3 for East. Look inside each bar for a point, at 1 for West and 2 for East.

The layers share the title "Sales" and the same style. Plot combines the bar and point in one legend entry on
the dark background. Give the points a different title to see two entries.

## Run the sample

Run [SharedLegend.cs](SharedLegend.cs) or [SharedLegend.fsx](SharedLegend.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/SharedLegend/SharedLegend.cs -c Release --
dotnet fsi plot/samples/SharedLegend/SharedLegend.fsx
```

Both commands write `artifacts/plots/SharedLegend.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
