// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.Function"/>
    public static Panel Function(Func<double, double> function, Range<double> domain, int sampleCount)
    {
        return Panel.Create(Mark.Function(function, domain, sampleCount));
    }
}
