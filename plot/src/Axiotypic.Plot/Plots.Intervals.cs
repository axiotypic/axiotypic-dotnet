// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <summary>Copies a series and counts its categories. Missing rows fail preparation.</summary>
    public static Panel Counts<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        return Panel.Create(Mark.Counts(values));
    }

    /// <summary>Copies categories and heights and draws a bar from zero for each complete row.</summary>
    public static Panel Bars<T, THeight>(T[] categories, THeight[] heights)
        where T : notnull
        where THeight : notnull
    {
        return Panel.Create(Mark.Bars(categories, heights));
    }
}
