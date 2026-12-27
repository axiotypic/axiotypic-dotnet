// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using System;
using System.IO;
using System.Text;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var page = new PictureBuilder(new SizeD(120, 40));
var label = TextLayout.SingleLine("AV office", new TextStyle(DejaVuSans.Regular, 16));
page.DrawText(label, new(8, 26), Colors.Black);
using var output = new MemoryStream();
SvgWriter.Write(page.Build(), output);
var svg = Encoding.UTF8.GetString(output.ToArray());
if (!svg.Contains("<path", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Missing glyph paths.");
}

Console.WriteLine(svg);
