// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Numerics;

namespace Axiotypic.Measurements.Numerics;

/// <summary>Summaries that respect the projected variable's scale and validity mask.</summary>
public static class ProjectedStatistics
{
    /// <summary>Counts present values in declaration order, including zero counts for unused categories.</summary>
    public static int[] CategoryCounts<T>(this ColumnProjection<T> column) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.SourceDefinition is not VariableDefinition<T> { Domain: CategoryDomain<T> domain })
        {
            throw new InvalidOperationException("A categorical definition is required.");
        }

        if (domain.IsOrdered && (column.Present is null || column.MissingCount == 0))
        {
            return column.Values.CategoryCounts();
        }

        // Unordered set enumeration need not be declaration order. Use the definition's positions.
        var positions = new Dictionary<T, int>(domain.Categories.Count);
        for (int i = 0; i < domain.Categories.Count; i++)
        {
            positions.Add(domain.Categories[i].Code, i);
        }

        var counts = new int[positions.Count];
        for (int i = 0; i < column.Values.Length; i++)
        {
            if (column.Present is null || column.Present[i]) counts[positions[column.Values[i]]]++;
        }

        return counts;
    }

    /// <summary>Gets an observed order statistic without interpolation. At 0.5 this gives the lower median.</summary>
    /// <returns>False for an empty input or any retained missing row. Omitted rows do not contribute.</returns>
    /// <exception cref="InvalidOperationException">The definition does not declare an applicable order.</exception>
    public static bool TryQuantile<T>(this ColumnProjection<T> column, double probability,
        [MaybeNullWhen(false)] out T value) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (probability is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(probability));
        }

        var definition = column.SourceDefinition;
        if (!ScaleRules.SupportsOrder(definition.Scale) || definition.DomainKind == DomainKind.Custom)
        {
            throw new InvalidOperationException("An ordered numeric or categorical definition is required.");
        }

        if (column.Values.Length == 0 || (column.Present is not null && column.MissingCount != 0))
        {
            value = default;
            return false;
        }

        if (definition.DomainKind == DomainKind.Categorical)
        {
            value = column.Values.CategoryQuantile(probability);
        }
        else
        {
            // Rank the original representation. Converting to double here can merge distinct ranks.
            var sorted = column.Values.AsReadOnlySpan().ToArray();
            Array.Sort(sorted);
            int rank = Math.Max(1, (int)Math.Ceiling(probability * sorted.Length));
            value = sorted[rank - 1];
        }

        return true;
    }
}
