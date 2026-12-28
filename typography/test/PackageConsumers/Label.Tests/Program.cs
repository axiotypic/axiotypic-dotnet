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

// DejaVu Sans has no script N, so the second font must supply it.
var style = new TextStyle(DejaVuSans.Regular, 16) { FallbackFaces = [NotoSansMath.Regular] };
var formula = TextLayout.SingleLine("𝒩(μ, σ²)", style);
if (formula.Runs[0].Face != NotoSansMath.Regular || !formula.Diagnostics.IsEmpty)
{
    throw new InvalidOperationException("The symbol did not come from the mathematical font.");
}

Console.WriteLine(line.Advance);
Console.WriteLine(formula.Advance);
