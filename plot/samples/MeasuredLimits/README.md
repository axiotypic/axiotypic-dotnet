# Set distance limits in meters

The line starts at 1 meter at time zero and ends at 3 meters after 1 second. The distance axis runs from 0 to
4 meters, so the line has a meter of space above and below it.

The F# script gives each number a unit. Because the distances use `<m>`, the compiler checks that the limits also
use meters. Try changing a limit to seconds (`<s>`) to see the error. The C# app supplies the units in the axis
titles and sets the limits with `Range<double>`.

## Run the sample

Run [MeasuredLimits.cs](MeasuredLimits.cs) or [MeasuredLimits.fsx](MeasuredLimits.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/MeasuredLimits/MeasuredLimits.cs -c Release --
dotnet fsi plot/samples/MeasuredLimits/MeasuredLimits.fsx
```

Both commands write `artifacts/plots/MeasuredLimits.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
