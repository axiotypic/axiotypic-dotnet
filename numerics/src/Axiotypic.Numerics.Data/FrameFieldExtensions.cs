// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data;

/// <summary>Defines how a typed column is read. Each call returns a new field for use in a schema or row mapping.</summary>
public static class FrameFieldExtensions
{
    /// <summary>Uses the column name and type, with nulls allowed only for NA-aware types.</summary>
    public static ImportField<T, T> Import<T>(this ColumnRef<T> column) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        var type = FieldTypes.For<T>();
        return new(new(column, type.AllowsNull, type.Missing), static value => value, allowScalar: true);
    }

    /// <summary>Substitutes a destination value for a source null.</summary>
    public static ImportField<T, T> NullAs<T>(this ColumnRef<T> column, T value) where T : IEquatable<T>
        => column.Import().NullAs(value);

    /// <summary>Reads a different name from the provider, using ordinal string comparison.</summary>
    public static ImportField<T, T> From<T>(this ColumnRef<T> column, string name) where T : IEquatable<T>
        => column.Import().From(name);

    /// <summary>Reads a zero-based provider ordinal, even when names repeat.</summary>
    public static ImportField<T, T> From<T>(this ColumnRef<T> column, int ordinal) where T : IEquatable<T>
        => column.Import().From(ordinal);

    /// <summary>Copies the declared category set and rejects present values outside it.</summary>
    public static ImportField<T, T> WithCategories<T>(this ColumnRef<T> column, ReadOnlyCategorySet<T> categories) where T : IEquatable<T>
        => column.Import().WithCategories(categories);
}
