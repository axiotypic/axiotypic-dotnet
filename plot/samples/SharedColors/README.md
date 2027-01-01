# Share a color bar between two panels

Each point is a place where a model was compared with a measurement. The residuals are -10, 0 and 10 mm in the first
panel and 0 and 10 mm in the second. Both panels use one scale, so the two zeros have the same gray and the two tens
have the same color. On a scale of its own, the second panel would stop at 0 and use only the upper half of the colors.

The middle of the scale is zero. Negative and positive residuals therefore have different colors, and equal distances
from zero stand out equally. The first panel sets the scale and its title. The second one sets nothing and takes both.

## Run the sample

Run [SharedColors.cs](SharedColors.cs) or [SharedColors.fsx](SharedColors.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/SharedColors/SharedColors.cs -c Release --
dotnet fsi plot/samples/SharedColors/SharedColors.fsx
```

Both commands write `artifacts/plots/SharedColors.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
