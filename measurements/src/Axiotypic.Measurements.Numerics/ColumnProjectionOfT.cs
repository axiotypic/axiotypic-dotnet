// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Measurements.Numerics;

/// <summary>A projected column whose type parameter describes its output values.</summary>
public class ColumnProjection<T> : ColumnProjection where T : notnull, IEquatable<T>
{
    private readonly ReadOnlySeries<T> series;

    internal ColumnProjection(IVariableDefinition definition, ReadOnlySeries<T> values, ProjectionRows rows,
        ProjectionPrecision precision) : base(definition, values, rows, precision) => series = values;

    /// <summary>The values in output order, including any placeholders. Use <see cref="PresentValues"/> for a summary.</summary>
    public IReadOnlySeries<T> Values => series;

    /// <summary>Gets the present values in source order, retaining the name, categories and value labels.</summary>
    /// <returns>The original series if complete, otherwise a filtered copy. With no observations the series is empty.</returns>
    /// <remarks>For multiple variables, use <see cref="MeasuredFrame.CreateCompleteCases"/> to keep rows paired.</remarks>
    public IReadOnlySeries<T> PresentValues() => Present is null || MissingCount == 0
        ? series
        : SelectValues(Present.AsReadOnlySpan(), series.Length - MissingCount);

    internal override ColumnProjection SelectCompleteCases(ReadOnlySpan<bool> selection, ProjectionRows rows)
    {
        int count = selection.Length - rows.Exclusions.Count;
        var values = count == series.Length ? series : SelectValues(selection, count, SourceIndices);
        return new ColumnProjection<T>(SourceDefinition, values, rows, Precision);
    }

    private ReadOnlySeries<T> SelectValues(ReadOnlySpan<bool> selection, int count, IReadOnlyList<int>? sourceIndices = null)
    {
        // Present indexes the output, while a shared selection indexes the original source.
        var values = new T[count];
        int next = 0;
        for (int i = 0; i < series.Length; i++)
        {
            if (selection[sourceIndices is null ? i : sourceIndices[i]]) values[next++] = series[i];
        }

        return new ReadOnlySeries<T>(values, series.Name, series.IsCategorical ? series.Categories : null,
            series.HasValueLabels ? series.ValueLabels : null);
    }
}
