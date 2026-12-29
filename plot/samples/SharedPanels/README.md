# Compare sensors on shared axes

The first sensor records temperatures of 12 and 16 at times 0 and 2. The second records 10 and 18 at times 1 and 4.
Together the times run from 0 to 4 and the temperatures from 10 to 18. Plot adds a margin of 5% at each end of these
ranges, so both plots run from -0.2 to 4.2 across and from 9.6 to 18.4 upward.

The grid shares the time axis across all panels and the temperature axis within each row. Here both sensors sit in
one row. Their lines use the same key and title, so the shared legend has one entry for temperature.

## Run the sample

Run [SharedPanels.cs](SharedPanels.cs) or [SharedPanels.fsx](SharedPanels.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/SharedPanels/SharedPanels.cs -c Release --
dotnet fsi plot/samples/SharedPanels/SharedPanels.fsx
```

Both commands write `artifacts/plots/SharedPanels.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
