# Axiotypic.Plot.Raster

Use `WritePng` and `ToBitmap` on a [figure][plot] or a completed layout. This package includes
`Axiotypic.Plot` and [Axiotypic.Drawing.Raster][raster] as dependencies.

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

The caller owns the stream and the bitmap. Dispose the bitmap when you finish reading its rows. Both methods
accept a cancellation token. Discard a partial PNG if writing fails or you cancel the operation.

A picture can have at most 65,536 pixels on a side and 64 million in all. The [renderer][raster] also limits its own work,
and throws `InvalidOperationException` for a figure that needs more. At scale 1 an empirical distribution of 100,000
distinct values is over the limit, and so is a line of 150,000 points. A larger scale lowers these numbers. Write such a
figure as SVG, or draw fewer points.

[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[raster]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md
