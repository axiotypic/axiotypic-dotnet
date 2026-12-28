# Bicycle trip times

[TripTimes.cs](TripTimes.cs) and [TripTimes.fsx](TripTimes.fsx) fit a straight line to eight fictional bicycle trips.
They write the data frame and regression fit as Markdown tables. The plot joins the fitted values in distance order.
The same description goes into the SVG and the Markdown image link. A second Markdown file shows how the route
could affect both time and distance. A formatter changes the graph's Mermaid opening line to the form Quarto reads.

## Run the sample

From the repository root, run either command with the .NET SDK.

```shell
dotnet run --file content/samples/TripTimes/TripTimes.cs -c Release
dotnet fsi content/samples/TripTimes/TripTimes.fsx
```

Open `artifacts/trip-times/_trip-times.md` with a Markdown viewer. Keep `time-by-distance.svg` beside it so that the link
works. Open `_route.md` to see the diagram source. To write the files elsewhere, pass a directory as the first argument.

## Update the example on the site

The [page](../../../site/examples/trip-times.qmd) includes the saved Markdown. To update it after an intentional change,
run one program with `site/examples` as the output directory and review the changes to all three files.

```shell
dotnet run --file content/samples/TripTimes/TripTimes.cs -c Release -- site/examples
```

The sample test runs both programs in separate directories and compares each result with the saved files. It ignores
line endings. The tables show five significant digits, and every displayed digit must match. The test needs no Quarto.

```shell
dotnet test --project content/test/Axiotypic.Content.Samples.Tests -c Release
```
