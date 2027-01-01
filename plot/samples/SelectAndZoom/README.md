# Select, pan and zoom in two views

The program shows one prepared figure in two views. Each view has its own selection and its own range on each axis. The
program has no window. It reads commands that stand for a pointer or a key, and draws the view again after each one.

The figure has a scatter plot and a histogram. Row 1 of the scatter plot has no time, so it has no point. The point
after it is still row 2. The second bin of the histogram goes from 1 to 4 and includes both edges, so it has rows 1, 2,
3 and 4. A red rectangle marks the selected point or bin.

| Command | What it does |
| --- | --- |
| `click 185 30` | Selects what is at this position, or clears the selection if nothing is there |
| `drag 180 120 200 120` | Moves the contents of a panel from the first position to the second |
| `wheel 180 120 2` | Draws the contents twice as large and keeps this position in place |
| `size 480 280` | Draws the view on a page of another size |
| `view 2` | Sends the next commands to the second view |
| `SelectNext`, `PanRight`, `ZoomIn`, `Reset` and the other [actions][actions] | Does what a key would do in an app |

Positions are in units of the page, from its top left corner. After each command the program prints the selection with
its exact values, then the limits of the axes. The SVG file has the same text for a screen reader. If a view does not
fit the page, the program prints the reason and keeps the view that it had.

## Run the sample

Run [SelectAndZoom.cs](SelectAndZoom.cs) or [SelectAndZoom.fsx](SelectAndZoom.fsx) from the repository root. Each
command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/SelectAndZoom/SelectAndZoom.cs -c Release --
dotnet fsi plot/samples/SelectAndZoom/SelectAndZoom.fsx
```

Type one command on each line, and an empty line to stop. Or pass a directory and then the commands:

```shell
dotnet run --file plot/samples/SelectAndZoom/SelectAndZoom.cs -c Release -- artifacts/plots SelectNext ZoomIn "view 2" NextPanel SelectLast
```

Both programs write `SelectAndZoom-1.svg` and `SelectAndZoom-2.svg`, one for each view. Without a directory they use
`artifacts/plots`. Open the files in a browser.

[actions]: ../../src/Axiotypic.Plot/ViewAction.cs
