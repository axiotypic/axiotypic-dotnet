// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A table or view, as a SQL project declares it.</summary>
/// <param name="Name">The name, as <c>schema.name</c>.</param>
/// <param name="IsView">Whether the object is a view.</param>
/// <param name="Columns">The columns, by name.</param>
/// <param name="PrimaryKey">The primary key's columns, or <see langword="null"/> if the table has none.</param>
/// <param name="ForeignKeys">The foreign keys the table declares.</param>
internal sealed record SqlTableSchema(
    string Name,
    bool IsView,
    IReadOnlyDictionary<string, SqlColumnSchema> Columns,
    IReadOnlyList<string>? PrimaryKey,
    IReadOnlyList<SqlForeignKeySchema> ForeignKeys);
