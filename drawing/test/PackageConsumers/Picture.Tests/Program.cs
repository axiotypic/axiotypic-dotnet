// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using System;
using System.IO;
using System.Text;
using Axiotypic.Drawing;

var page = new PictureBuilder(new SizeD(80, 50));
page.FillRectangle(new(2, 2, 76, 46), Colors.Blue);
using var output = new MemoryStream();
SvgWriter.Write(page.Build(), output);
var svg = Encoding.UTF8.GetString(output.ToArray());
if (!svg.Contains("<svg", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Missing SVG root.");
}

Console.WriteLine(svg);
