// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Numerics;

namespace Axiotypic.Measurements.Numerics;

/// <summary>Summaries that respect the projected variable's scale and validity mask.</summary>
public static class ProjectedStatistics
{
    /// <summary>Counts present values in declaration order, including zero counts for unused categories.</summary>
    /// <exception cref="InvalidOperationException">The definition is not categorical.</exception>
    public static int[] CategoryCounts<T>(this ColumnProjection<T> column) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.SourceDefinition is not VariableDefinition<T> { Domain: CategoryDomain<T> domain })
        {
            throw new InvalidOperationException("A categorical definition is required.");
        }

        var values = column.Values.AsReadOnlySpan();
        var present = column.Present is { } mask ? mask.AsReadOnlySpan() : default;
        var lookup = new CategoryLookup<T>([.. domain.Categories.Select(static category => category.Code)]);
        var counts = new int[lookup.Keys.Count];
        for (int i = 0; i < values.Length; i++)
        {
            if (present.IsEmpty || present[i]) counts[lookup.IndexOf(values[i])]++;
        }

        return counts;
    }

    /// <summary>Gets an observed order statistic without interpolation. At 0.5 this gives the lower median.</summary>
    /// <remarks>
    /// Its rank, counted from 1 for the lowest value, is the probability times the number of values, rounded up. A
    /// probability of 0 gives the lowest value.
    /// </remarks>
    /// <returns>False for an empty input or any retained missing row. Omitted rows do not contribute.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The probability is not from 0 to 1.</exception>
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
            var values = column.Values.AsReadOnlySpan();
            int rank = Math.Max(1, (int)Math.Ceiling(probability * values.Length));
            value = OrderStatistic.Find(values, rank - 1);
        }

        return true;
    }
}
