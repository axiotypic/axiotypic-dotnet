// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Migrations;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A foreign key constraint, as a SQL project declares it.</summary>
/// <param name="Columns">The dependent columns, in declaration order.</param>
/// <param name="PrincipalTable">The principal table, as <c>schema.name</c>.</param>
/// <param name="OnDelete">The action taken when a principal row is deleted.</param>
internal sealed record SqlForeignKeySchema(
    IReadOnlyList<string> Columns,
    string PrincipalTable,
    ReferentialAction OnDelete);
