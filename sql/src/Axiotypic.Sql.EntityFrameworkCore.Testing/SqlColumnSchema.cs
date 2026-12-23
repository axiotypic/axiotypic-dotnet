// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A column of a table or view, as a SQL project declares it.</summary>
/// <param name="Name">The column name.</param>
/// <param name="Type">The declared type, or <see langword="null"/> for a computed column.</param>
/// <param name="IsNullable">Whether the column is declared <c>null</c>.</param>
/// <param name="IsIdentity">Whether the column is an identity column.</param>
/// <param name="IsGeneratedAlways">Whether SQL Server generates the value, as for a period column.</param>
internal sealed record SqlColumnSchema(
    string Name,
    SqlStoreType? Type,
    bool IsNullable,
    bool IsIdentity = false,
    bool IsGeneratedAlways = false)
{
    /// <summary>Gets a value indicating whether the column is computed, or is a view's column.</summary>
    public bool IsComputed => Type is null;

    /// <summary>Gets a value indicating whether a default constraint supplies the column's value.</summary>
    public bool HasDefault { get; init; }

    /// <summary>
    /// Gets a value indicating whether a check constraint of the form <c>column is not null</c> forbids
    /// nulls in a column declared <c>null</c>.
    /// </summary>
    public bool HasNotNullCheck { get; init; }

    /// <summary>Gets a value indicating whether the column accepts nulls, after any not-null check.</summary>
    public bool AcceptsNull => IsNullable && !HasNotNullCheck;
}
