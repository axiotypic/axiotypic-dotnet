// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;

namespace Axiotypic.Plot;

/// <summary>Makes columns from the caller's data.</summary>
/// <remarks>
/// Every method copies the values except <see cref="Share"/>. A later change to a copied source does not change the
/// column. If the values are objects, the column holds the same objects as the source, so do not change them while the
/// column is in use.
/// </remarks>
public static partial class Column
{
    /// <summary>Copies an array.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public static Column<T> Copy<T>(T[] values)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return new([.. values]);
    }

    /// <summary>Copies a span, such as part of an array.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    public static Column<T> Copy<T>(ReadOnlySpan<T> values)
        where T : notnull
    {
        return new([.. values]);
    }

    /// <summary>Keeps the storage of an immutable array, with no copy.</summary>
    /// <remarks>
    /// To avoid copying a large array, wrap it with
    /// <see cref="System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray{T}(T[])"/> and never write
    /// to it again. The column does not notice a later change, so its values and its missing rows could then disagree.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="values"/> is a default value with no array.</exception>
    public static Column<T> Share<T>(ImmutableArray<T> values)
        where T : notnull
    {
        return values.IsDefault
            ? throw new ArgumentException("Create the immutable array before you share it.", nameof(values))
            : new(values);
    }

    /// <summary>Copies the values of a series, with its name, its categories, their order and its value labels.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A copy of the categories would lose some of them, because their set hides the comparer that tells them apart. Give
    /// the comparer to <see cref="ReadOnlyCategorySet.Create{T}(IReadOnlySet{T}, IEqualityComparer{T})"/>.
    /// </exception>
    public static Column<T> FromSeries<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return CopySeries(values, values.Name, nameof(values));
    }

    /// <summary>Copies a one-dimensional tensor in order, even if it skips or repeats storage.</summary>
    /// <remarks>
    /// An empty tensor of rank zero gives an empty column. To draw a row or a column of a matrix, slice the matrix
    /// and call <c>Squeeze</c> on the result.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentException">
    /// <paramref name="values"/> has another shape or more values than an array can hold.
    /// </exception>
    public static Column<T> FromTensor<T>(in ReadOnlyTensorSpan<T> values)
        where T : notnull
    {
        // ReadOnlyTensorSpan<T>.Empty has no dimension and no values.
        if (values.Rank != 1 && !(values.Rank == 0 && values.IsEmpty))
        {
            throw new ArgumentException($"The tensor has {values.Rank} dimensions. A column needs one.", nameof(values));
        }

        // A tensor that repeats its storage can be longer than any array.
        if (values.FlattenedLength > Array.MaxLength)
        {
            throw new ArgumentException(
                $"The tensor has {values.FlattenedLength} values. A column can hold {Array.MaxLength}.", nameof(values));
        }

        var copy = new T[values.FlattenedLength];
        values.FlattenTo(copy);
        return new(ImmutableCollectionsMarshal.AsImmutableArray(copy));
    }

    /// <summary>Copies a series under a name of its own, for a method whose caller gives the series.</summary>
    /// <param name="values">The series.</param>
    /// <param name="name">The name of the column. The series can have another name by now.</param>
    /// <param name="parameter">The argument of that method to name in an exception.</param>
    /// <exception cref="ArgumentException">A copy of the categories would lose some of them.</exception>
    internal static Column<T> CopySeries<T>(IReadOnlySeries<T> values, string? name, string parameter)
        where T : IEquatable<T>
    {
        var categories = values.IsCategorical ? CopyCategories(values, parameter) : null;
        var lookup = categories is null ? null : IndexCategories(categories);
        var labels = values.HasValueLabels ? new ReadOnlyValueLabelCollection<T>(values.ValueLabels) : null;
        return new(
            [.. values.AsReadOnlySpan()],
            name,
            categories,
            lookup is null ? null : lookup.IndexOf,
            labels)
        {
            LabelOf = labels is null ? null : value => labels.TryGetLabel(value, out var label) ? label : null,
            CategoryOf = lookup is null ? null : value => lookup.IndexOf(value) is >= 0 and var index ? lookup.Keys[index] : value,
        };
    }

    private static ReadOnlyCategorySet<T> CopyCategories<T>(IReadOnlySeries<T> values, string parameter)
        where T : IEquatable<T>
    {
        var source = (IReadOnlyCategorySet<T>)values.Categories;
        const string Message =
            "Cannot copy the categories. If the set hides its comparer, pass it to ReadOnlyCategorySet.Create.";
        ReadOnlyCategorySet<T> copy;
        try
        {
            copy = ReadOnlyCategorySet.Create(source).Copy();
        }
        catch (InvalidOperationException error)
        {
            // Numerics rejects a copy that would merge categories. Name the caller's series argument.
            throw new ArgumentException(Message, parameter, error);
        }

        // Even with the same categories, default equality can leave a row without its category.
        foreach (var value in values.AsReadOnlySpan())
        {
            if (!CategorySet.IsMissing(value) && copy.Contains(value) != source.Contains(value))
            {
                throw new ArgumentException(Message, parameter);
            }
        }

        return copy;
    }

    /// <summary>Gives each category that is not missing its position, by the set's own rule for equal categories.</summary>
    private static CategoryLookup<T> IndexCategories<T>(ReadOnlyCategorySet<T> categories)
        where T : IEquatable<T>
    {
        // An unordered set can list a missing category, which a lookup cannot hold.
        var present = categories.ToCategorySet();
        foreach (var category in categories.Where(category => CategorySet.IsMissing(category)))
        {
            _ = present.Remove(category);
        }

        T[] keys = [.. present];
        try
        {
            return new(present, keys);
        }
        catch (ArgumentException)
        {
            // Numerics cannot find the comparer of this set, so the copy uses default equality.
            return new(keys);
        }
    }
}
