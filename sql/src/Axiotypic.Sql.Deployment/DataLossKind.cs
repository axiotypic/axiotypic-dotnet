// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>How a change can lose data. It decides whether the data-loss allowance covers the change.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DataLossKind>))]
public enum DataLossKind
{
    /// <summary>A warning the library does not know. Never allowed.</summary>
    Unclassified,

    /// <summary>A dropped column. Allowed only when the DACPAC declares the column's retirement.</summary>
    ColumnDrop,

    /// <summary>
    /// A new type that cannot hold every value of the old one. It needs the allowance, because SQL Server refuses some
    /// values and rounds or cuts others without an error.
    /// </summary>
    TypeChange,

    /// <summary>
    /// A new type in a collation that is not UTF-8. Never allowed, because characters that its code page lacks
    /// become question marks.
    /// </summary>
    NonUtf8TypeChange,

    /// <summary>A new collation with a code page that is not UTF-8. Never allowed, for the same reason.</summary>
    NonUtf8CollationChange,

    /// <summary>A nullable column made NOT NULL. Allowed, because SQL Server refuses the change over a NULL.</summary>
    NullabilityChange,

    /// <summary>A dropped table. Never allowed.</summary>
    ObjectDrop,
}
