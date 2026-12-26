// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Axiotypic.Measurements;

/// <summary>A nonempty snapshot of categories in declaration order.</summary>
public sealed class CategoryDomain<T> : IValueDomain<T> where T : notnull
{
    private readonly Dictionary<T, int> indices;

    internal CategoryDomain(Category<T>[] categories, bool isOrdered)
    {
        ArgumentNullException.ThrowIfNull(categories);
        if (categories.Length == 0)
        {
            throw new ArgumentException("At least one category is required.", nameof(categories));
        }

        var snapshot = (Category<T>[])categories.Clone();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        indices = new Dictionary<T, int>(snapshot.Length, CodeComparer<T>.ForCount(snapshot.Length));
        for (int i = 0; i < snapshot.Length; i++)
        {
            var category = snapshot[i] ?? throw new ArgumentException("A category is missing.", nameof(categories));
            if (!keys.Add(category.Key) || !indices.TryAdd(category.Code, i))
            {
                throw new ArgumentException("Category keys and codes must each be unique.", nameof(categories));
            }
        }

        // Only the domain owns this copy. A read-only wrapper would expose it through ICollection.SyncRoot.
        Categories = ImmutableCollectionsMarshal.AsImmutableArray(snapshot);
        IsOrdered = isOrdered;
    }

    /// <inheritdoc/>
    public DomainKind Kind => DomainKind.Categorical;

    /// <summary>The declared categories, including any absent from a sample.</summary>
    public IReadOnlyList<Category<T>> Categories { get; }

    /// <summary>Whether the declaration order defines ordinal ranks.</summary>
    public bool IsOrdered { get; }

    /// <inheritdoc/>
    public bool Contains(T value) => value is not null && indices.ContainsKey(value);

    // A code's declaration position is defined even if the categories have no ordinal ranks.
    internal int PositionOf(T code) => indices[code];

    /// <summary>Looks up a category by its stored code.</summary>
    public bool TryGetCategory(T code, [NotNullWhen(true)] out Category<T>? category)
    {
        category = code is not null && indices.TryGetValue(code, out int index) ? Categories[index] : null;
        return category is not null;
    }

    /// <summary>Finds a zero-based ordinal rank. Nominal and unknown codes have no rank.</summary>
    public bool TryGetRank(T code, out int rank)
    {
        rank = default;
        return IsOrdered && code is not null && indices.TryGetValue(code, out rank);
    }
}
