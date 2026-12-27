// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using System.Text;
using Axiotypic.Plot;
using Axiotypic.Plot.Svg;
using Axiotypic.Typography;

using var font = typeof(Program).Assembly.GetManifestResourceStream("NotoSans-Regular.ttf")!;
var style = new TextStyle(FontFace.Load(font), 12);
var figure = Figure.Single(Plots.Points(new[] { 1, 2, 3 }, new[] { 2, 4, 3 })).WithTitle("Counts");
using var output = new MemoryStream();
PlotSvg.Write(figure, output, new(360, 240), style);
var svg = Encoding.UTF8.GetString(output.ToArray());
if (!svg.Contains("Counts", StringComparison.Ordinal) || !svg.Contains("<path", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Missing title or paths.");
}

Console.WriteLine(svg);
