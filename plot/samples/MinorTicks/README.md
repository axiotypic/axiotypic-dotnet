# Add minor ticks between the labels

Three doses, 2, 20 and 50 milligrams, gave responses of 12%, 31% and 46%. The dose axis is logarithmic, with labels at
1, 10 and 100. Minor ticks at 2, 5, 20 and 50 show where those doses are without more labels.

The ticks follow the scale. From 1 to 2 is as far as from 10 to 20, because each dose is twice the one before. The
dose axis has a grid line at every tick, major and minor.

The response axis has labels at every 10% and minor ticks halfway between them. It has grid lines at the labels only.

## Run the sample

Run [MinorTicks.cs](MinorTicks.cs) or [MinorTicks.fsx](MinorTicks.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/MinorTicks/MinorTicks.cs -c Release --
dotnet fsi plot/samples/MinorTicks/MinorTicks.fsx
```

Both commands write `artifacts/plots/MinorTicks.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
