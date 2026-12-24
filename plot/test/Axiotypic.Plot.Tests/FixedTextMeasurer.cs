// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.Tests;

/// <summary>Gives every character the same width, so that a test can work out a layout by hand.</summary>
internal sealed class FixedTextMeasurer(double advance = 6, double ascent = 8, double descent = 2) : TextMeasurer
{
    public override double Ascent => ascent;

    public override double Descent => descent;

    public override double Measure(string text)
    {
        return text.Length * advance;
    }
}
