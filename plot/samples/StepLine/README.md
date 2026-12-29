# Hold a value until the next change

The store starts with eight units. At hour 2 a sale leaves three. Stock stays at three until
a delivery at hour 5. At hour 6 another sale leaves seven, and the line ends there.

`StepPosition.End` draws the horizontal part of each step first. For a reading that describes the
interval just completed, use `StepPosition.Start` to put the change at the earlier position.

## Run the sample

Run [StepLine.cs](StepLine.cs) or [StepLine.fsx](StepLine.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/StepLine/StepLine.cs -c Release --
dotnet fsi plot/samples/StepLine/StepLine.fsx
```

Both commands write `artifacts/plots/StepLine.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
