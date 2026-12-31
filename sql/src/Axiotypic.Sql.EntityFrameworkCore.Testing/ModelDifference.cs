// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A difference between a model and its SQL project.</summary>
/// <param name="Rule">The rule it falls under.</param>
/// <param name="ObjectName">
/// The object that differs: <c>schema.table</c>, <c>schema.table.column</c>, or
/// <c>schema.table(column, ...) -> schema.table(column, ...)</c> for a foreign key.
/// Each column on the left references the column in the same position on the right.
/// Identifiers containing dots, brackets, commas or parentheses appear in brackets.
/// </param>
/// <param name="Detail">How the two sides differ.</param>
public sealed record ModelDifference(ModelDifferenceRule Rule, string ObjectName, string Detail)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Rule} {ObjectName}: {Detail}";
}
