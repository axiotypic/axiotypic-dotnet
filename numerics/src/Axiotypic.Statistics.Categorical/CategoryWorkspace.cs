// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Bounds the numerical buffers of a fit of class counts before it allocates them.</summary>
internal static class CategoryWorkspace
{
    internal static long? Estimate(CategoricalResponseSpec spec) =>
        Estimate(spec.Response.Count, spec.Classes.LevelCount, spec.Design.ColumnCount);

    // The sum adds buffers of successive phases, so it is a budget for numeric storage and not the size of the process.
    internal static long? Estimate(long profiles, long classes, long columns)
    {
        Int128 cells = (Int128)profiles * classes;
        var width = (Int128)columns * (classes - 1);
        var weighted = cells * width;
        if (weighted > Array.MaxLength || width * width > Array.MaxLength || (Int128)profiles * columns * 2 > Array.MaxLength
            || (Int128)classes * classes > Array.MaxLength)
            return null;

        // The weighted design, the equations of a separating direction, and the working copies and factors of both.
        var matrices = (10 * weighted) + (8 * width * width);
        // The rows with trials, the rank check, the scaled design, its factors and the columns of the current step.
        var design = (16 * (Int128)profiles * columns) + (8 * (Int128)columns * columns);
        var vectors = (12 * cells) + (8 * (Int128)profiles) + (16 * width) + (2 * (Int128)classes * classes);
        return (long)(sizeof(double) * (matrices + design + vectors));
    }
}
