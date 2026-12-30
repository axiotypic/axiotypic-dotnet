# Count responses in a declared order

The survey lists stages 40, 10 and 70 in that order. The three responses are 70, 40 and 70. The stage numbers are
labels, so sorting them by value would change the order of the survey.

`CategorySet.CreateOrdered` gives the axis its order. `Plots.Counts` keeps all three stages. Look for a bar of height 1
at 40, an empty position at 10 and a bar of height 2 at 70. The vertical axis has ticks at 0, 1 and 2 only, because a
count is a whole number.

## Run the sample

Run [OrderedCounts.cs](OrderedCounts.cs) or [OrderedCounts.fsx](OrderedCounts.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/OrderedCounts/OrderedCounts.cs -c Release --
dotnet fsi plot/samples/OrderedCounts/OrderedCounts.fsx
```

Both commands write `artifacts/plots/OrderedCounts.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
