# Draw a histogram with unequal bin widths

The observations are 0, 1, 1, 2 and 4. Both observations at 1 go in the second bin. The last bin includes its upper
edge, so it also contains 4.

With `HistogramScale.Density`, the area of each bar gives the share of observations in the bin. Divide that share by
the width to get the height.

| Bin | Count | Width | Height | Area |
| --- | ---: | ---: | ---: | ---: |
| 0 up to 1 | 1 | 1 | 1/5 | 1/5 |
| 1 through 4 | 4 | 3 | 4/15 | 4/5 |

The second bar has four times the area of the first. It only needs to be one third taller because it is three times
as wide. A thin line in the background color marks the edge between them.

## Run the sample

Run [Histogram.cs](Histogram.cs) or [Histogram.fsx](Histogram.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/Histogram/Histogram.cs -c Release --
dotnet fsi plot/samples/Histogram/Histogram.fsx
```

Both commands write `artifacts/plots/Histogram.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.
