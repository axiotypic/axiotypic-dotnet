# Name each point of a figure

Each point is one of the first twelve chemical elements. Its height is the energy that it takes to remove one electron
from an atom of that element. Helium and neon stand above their neighbors, and lithium and sodium below. The symbol over
each point says which element it is, so a reader does not have to look up its number.

`Mark.Text` in C# and `Mark.text` in F# take the same positions as the points and a label for each. The prepared table for
`symbols` gives the labels with their positions. `WithTextConnector(TextConnector.Arrow)` in C# and
`Mark.withTextConnector TextConnector.Arrow` in F# draw from the nearest edge of each label to its point. The arrowheads
keep their page size. If the label covered a point or left too little room for a head, the label would stay and a warning
would name its row. Labels also stay where you put them. If two overlapped, the layout would still draw both, and one
warning in its `Diagnostics` would name their rows. None do here.

The energies are from the [NIST Atomic Spectra Database](https://physics.nist.gov/asd), rounded to two decimal places.

## Run the sample

Run [LabeledPoints.cs](LabeledPoints.cs) or [LabeledPoints.fsx](LabeledPoints.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/LabeledPoints/LabeledPoints.cs -c Release --
dotnet fsi plot/samples/LabeledPoints/LabeledPoints.fsx
```

Both commands write `artifacts/plots/LabeledPoints.svg`. They print its description, the table of `symbols` and its path.
Open the file in a browser. To choose another directory, pass its path after `--` in C# or after the script name in F#.
