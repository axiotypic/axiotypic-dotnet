// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var figure = Figure.Single(Plots.Points(new[] { 1, 2, 3 }, new[] { 2, 4, 3 })).WithTitle("Counts");
var layout = figure.Layout(new(240, 160), new TextStyle(DejaVuSans.Regular, 12));
var panel = layout.Panels[0];
foreach (var scale in new[] { 1, 2 })
{
    using var bitmap = layout.ToBitmap(scale);
    if (bitmap.Width != 240 * scale || bitmap.Height != 160 * scale)
    {
        throw new InvalidOperationException("Wrong bitmap dimensions.");
    }

    var x = (int)(scale * panel.X!.ToPosition(2));
    var y = (int)(scale * panel.Y!.ToPosition(4));
    var point = bitmap.GetRowSpan(y).Slice(4 * x, 4);
    if (point[3] != 255 || point.SequenceEqual(bitmap.GetRowSpan(0)[..4]))
    {
        throw new InvalidOperationException("Missing point at the mapped position.");
    }

    using var output = new MemoryStream();
    PngWriter.WriteBitmap(bitmap, output);
    using var direct = new MemoryStream();
    layout.WritePng(direct, scale);
    if (!output.CanWrite || !direct.CanWrite || output.Length == 0 || !output.ToArray().AsSpan().SequenceEqual(direct.ToArray()))
    {
        throw new InvalidOperationException("The two PNG exports must agree and leave both streams open.");
    }

    Console.WriteLine(Convert.ToHexString(point));
}
