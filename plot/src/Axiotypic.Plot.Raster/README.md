# Axiotypic.Plot.Raster

Use `WritePng` and `ToBitmap` on a [figure][plot] or a completed layout. Use `WriteSvg` with the keys of some layers to
[draw them as images in an SVG file](#draw-dense-layers-as-images-in-an-svg-file). This package includes `Axiotypic.Plot`
and [Axiotypic.Drawing.Raster][raster] as dependencies.

Each example writes a 1280 by 960 PNG and makes a 640 by 480 preview with the same ticks, labels and margins.

```csharp
using System.IO;
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;

var figure = Figure.Single(Plots.Line([1, 2, 3], [2, 4, 3]));
var layout = figure.Layout();
using var output = File.Create("line.png");
layout.WritePng(output, scale: 2);
using var preview = layout.ToBitmap();
```

```fsharp
open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.Raster

let save () =
    let figure = Figure.Single(Plots.Line([| 1; 2; 3 |], [| 2; 4; 3 |]))
    let layout = figure.Layout()
    use output = File.Create "line.png"
    layout.WritePng(output, scale = 2.)
    use preview = layout.ToBitmap()
    preview.Width, preview.Height

save () |> ignore
```

For one output, call `figure.WritePng(output)` or `figure.ToBitmap()` directly. To choose the page size and font,
call `figure.Layout(size, style)` first. Changing the scale changes the pixel count and keeps the page layout.

The caller owns the stream and the bitmap. Dispose the bitmap when you finish reading its rows. Both methods accept a
cancellation token, which also stops the preparation. Discard a partial PNG if writing fails or you cancel the
operation.

## Draw dense layers as images in an SVG file

A layer with many thousands of points can make an SVG file large and slow to open. Name such layers when you write the
file. Each becomes a transparent PNG inside the SVG. The axes, labels, legend and other layers stay as shapes, in the
same order.

```csharp
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;

var x = Enumerable.Range(0, 100_000).Select(i => i / 10_000.0).ToArray();
var y = x.Select((value, i) => (2 * value) + Math.Sin(i)).ToArray();
var figure = Figure.Single(Panel.Create(
    Mark.Points(x, y).WithKey("observations").WithOpacity(0.3),
    Mark.RuleY(10.0).WithKey("limit")));
using var output = File.Create("dense.svg");
figure.WriteSvg(output, ["observations"], scale: 300.0 / 96);
```

```fsharp
open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Raster

let saveDense () =
    let x = Array.init 100_000 (fun i -> float i / 10_000.)
    let y = x |> Array.mapi (fun i value -> 2. * value + sin (float i))
    let points = Mark.points x y |> Mark.withKey "observations" |> Mark.withOpacity 0.3
    let limit = Mark.ruleY 10. |> Mark.withKey "limit"
    let figure = Panel.create [ points; limit ] |> Figure.single
    use output = File.Create "dense.svg"
    figure.WriteSvg(output, [ "observations" ], scale = 300. / 96.)

saveDense ()
```

The F# code also uses the `Axiotypic.Plot.FSharp` package.

- **Scale.** A logical inch is 96 units, so this scale gives 300 pixels per inch at the size of the page. Zoom in further
  and the image shows its pixels.
- **Layers.** A key selects the layer in every panel that has it. To select it in one panel, give the
  [keys of the panel and the layer](#choose-a-layer-in-one-panel). A key that matches no layer throws `ArgumentException`.
  Without keys, the file is the same as from `WriteSvg(stream)`. Text that a selected layer draws, such as the labels in
  the cells of a heat map, becomes part of its image.
- **Order.** Selected layers of a panel with nothing drawn between them share one image. A shape between them stays
  between two images.
- **File size.** An image can make the file larger. In one [comparison][measurements] it did so at 1,000 points and saved
  space at 100,000. At 10,000 points the result depended on the scale and on compression. Compare both files for your
  data.
- **Time.** An image takes longer to write than shapes. Points with an outline take longest. Points have one when
  their layer has a title.
- **Limits.** The limits below apply to each image. If an image exceeds a limit, or you cancel, nothing is written. Some
  programs [reject very large images][large-images] in SVG.

### Choose a layer in one panel

Give a pair for each layer, with the key of its panel first. The panels of a grid have the keys `panel-1`, `panel-2` and
so on. Here the points become an image in the second panel alone.

```csharp
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;

static void WriteSecond(Figure figure, Stream output) =>
    figure.WriteSvg(output, [("panel-2", "observations")], scale: 300.0 / 96);
```

```fsharp
open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.Raster

let writeSecond (figure: Figure) (output: Stream) =
    figure.WriteSvg(output, [ struct ("panel-2", "observations") ], scale = 300. / 96.)
```

Several pairs can choose different layers in different panels.

## Limits

A bitmap can have at most 65,536 pixels per side and 64 million pixels overall. A larger one throws
`ArgumentOutOfRangeException`. The [renderer][raster] also limits each stroke contour to 500,000 vertices and the whole
picture to two million nonhorizontal edges. A stepped line can need more edges than a straight line with as many
observations. A larger scale can add edges at rounded corners. If a figure exceeds one of these limits, the renderer
throws `RasterizationException`. Write the figure as SVG without images or draw fewer points. The `Reason` of the
exception [says what to change][reasons].

[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[reasons]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md#handle-a-picture-that-cannot-be-rendered
[raster]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md
[measurements]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/benchmarks/Bitmap-layers.md
[large-images]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md#put-a-dense-part-in-an-svg-file-as-a-bitmap
