# Draw dense layers as images in an SVG file

Two groups of 20,000 translucent points overlap, with a reference line at a response of 10 between them. The file holds
one image for each group. The axes, the labels and the line stay as shapes, so they are sharp at any zoom.

The morning points come first, then the line, then the evening points. The line covers the morning points, and the
evening points tint the line. A fully vector file has the same order.

The scale gives 300 pixels per inch at the size of the page. Enlarge the page far enough and the points show pixels. A
higher scale delays this and makes the file larger. The [measurements](../../benchmarks/Bitmap-layers.md) show when an
image saves space and when it does not.

## Run the sample

Run [BitmapLayers.cs](BitmapLayers.cs) or [BitmapLayers.fsx](BitmapLayers.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/BitmapLayers/BitmapLayers.cs -c Release --
dotnet fsi plot/samples/BitmapLayers/BitmapLayers.fsx
```

Both commands write `artifacts/plots/BitmapLayers.svg` and print its description and path. Open the file in a browser.
To choose another directory, pass its path after `--` in C# or after the script name in F#.
