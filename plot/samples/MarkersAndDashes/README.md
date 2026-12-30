# Tell a plan from its measurements without color

The plan rises from 10 to 14. The measurements go from 11 to 15 and back to 14. The rectangle covers outputs from
10 to 14, so only the measurement on day 2 lies outside it.

The plan has long dashes. The measurements have a solid line and large diamonds, and share one legend entry. The rectangle
has a pattern of level lines. A reader can tell the three apart on a page printed in gray.

## Run the sample

Run [MarkersAndDashes.cs](MarkersAndDashes.cs) or [MarkersAndDashes.fsx](MarkersAndDashes.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/MarkersAndDashes/MarkersAndDashes.cs -c Release --
dotnet fsi plot/samples/MarkersAndDashes/MarkersAndDashes.fsx
```

Both commands write `artifacts/plots/MarkersAndDashes.svg` and print its description and path. Open the file in a
browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.
