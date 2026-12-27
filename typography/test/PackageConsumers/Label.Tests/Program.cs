// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var line = TextLayout.SingleLine("−12.5 °C", new TextStyle(DejaVuSans.Regular, 16));
if (line.Advance != 9381 / 128.0 || !line.Diagnostics.IsEmpty)
{
    throw new InvalidOperationException("The report label changed.");
}

Console.WriteLine(line.Advance);
