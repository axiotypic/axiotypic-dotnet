// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

public static partial class Column
{
    /// <summary>Copies an array of category keys and the order of the categories.</summary>
    /// <remarks>
    /// <para>
    /// The axis follows <paramref name="categories"/>, not the order in which the values appear. A category that no row has
    /// keeps its place, and a count of it is zero. Give layers on one axis the same categories in the same order, even if
    /// each layer has only some of them.
    /// </para>
    /// <para>
    /// A null or another missing key, such as <see cref="double.NaN"/>, stays in its row as a missing value. It cannot be a
    /// category. Keys match by their own <c>Equals</c>, so text must have the same case. An empty list of categories declares
    /// none, as in a series.
    /// </para>
    /// <para>
    /// The column has no name and no value labels. For those, or for a comparer, give a series its categories and call
    /// <see cref="FromSeries"/>.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type of the keys.</typeparam>
    /// <param name="values">The key of each row.</param>
    /// <param name="categories">Every category once, in order. Include those that no row has.</param>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">
    /// A category is listed twice or is missing, or a value is neither a category nor missing.
    /// </exception>
    // C# prefers a span for a collection expression and an array for an array. Without this, a call with one of each is ambiguous.
    [OverloadResolutionPriority(1)]
    public static Column<T> Categorical<T>(T?[] values, T[] categories)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(categories);
        return Categorical(new ReadOnlySpan<T?>(values), new ReadOnlySpan<T>(categories));
    }

    /// <summary>Copies a span of category keys and the order of the categories.</summary>
    /// <inheritdoc cref="Categorical{T}(T[], T[])" path="/remarks"/>
    /// <typeparam name="T">The type of the keys.</typeparam>
    /// <param name="values">The key of each row.</param>
    /// <param name="categories">Every category once, in order. Include those that no row has.</param>
    /// <exception cref="ArgumentException">
    /// A category is listed twice or is missing, or a value is neither a category nor missing.
    /// </exception>
    public static Column<T> Categorical<T>(ReadOnlySpan<T?> values, ReadOnlySpan<T> categories)
        where T : IEquatable<T>
    {
        var levels = ReadOnlyCategorySet.CreateOrdered(categories);

        // The set rejects what its declared type calls missing. A column also asks each object.
        if (levels.Any(Column<T>.IsMissing))
        {
            throw new ArgumentException("A missing value cannot be a category.", nameof(categories));
        }

        var lookup = IndexCategories(levels);

        // Check the copy, because another thread can change the source.
        ImmutableArray<T> copy = [.. values!];
        for (var row = 0; row < copy.Length; row++)
        {
            if (!Column<T>.IsMissing(copy[row]) && lookup.IndexOf(copy[row]) < 0)
            {
                throw new ArgumentException(
                    $"The value {MessageText.Describe(copy[row])} in row {row} is not one of the categories.", nameof(values));
            }
        }

        // A series with an empty set is not categorical either.
        return levels.IsEmpty ? new(copy) : new(copy, categories: levels, categoryOf: lookup.IndexOf);
    }
}
