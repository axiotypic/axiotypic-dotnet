// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Finds nullable columns made NOT NULL, for which sqlpackage writes a warning to the console alone. Under
/// BlockOnPossibleDataLoss it still refuses the change over any row, whatever the column holds, so a publish fails
/// even after a backfill has filled every NULL. The allowance covers it, because SQL Server itself refuses the
/// change over a NULL.
/// </summary>
internal static class NullabilityChanges
{
    public static async Task<IReadOnlyList<DataLossIssue>> ReadAsync(SqlServerTarget target, string scriptPath, CancellationToken cancellationToken)
    {
        var script = await File.ReadAllTextAsync(scriptPath, cancellationToken).ConfigureAwait(false);
        var tightened = NotNullWrites(script)
            .DistinctBy(write => (write.Schema, write.Table, write.Column))
            .ToList();
        if (tightened.Count is 0)
        {
            return [];
        }

        var issues = new List<DataLossIssue>();
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            foreach (var write in tightened)
            {
                bool? nullable = null;
                foreach (var name in write.InDatabase)
                {
                    nullable ??= await IsNullableAsync(connection, name, cancellationToken).ConfigureAwait(false);
                }

                // A column the target does not have yet, or one already NOT NULL, changes no row's nullability.
                if (nullable is not true)
                {
                    continue;
                }

                issues.Add(new DataLossIssue
                {
                    Classification = DataLossKind.NullabilityChange,
                    Authorizable = true,
                    DeclaredRetirement = false,
                    Table = write.Object,
                    Column = write.Column,
                    CurrentType = "NULL",
                    NewType = "NOT NULL",
                    Text = $"{write.Object}.[{write.Column}] changes from NULL to NOT NULL (script line {write.Line}). " +
                        "BlockOnPossibleDataLoss stops the publish on any row in the table, even when no value is NULL; " +
                        "without it, the engine refuses the change over a NULL rather than losing it.",
                });
            }
        }

        return issues;
    }

    // Whether the column that the database has under this name allows NULL, or null when it has none.
    private static async Task<bool?> IsNullableAsync(SqlConnection connection, ColumnName name, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            select c.is_nullable
            from sys.columns c
            where c.object_id = object_id(quotename(@schema) + N'.' + quotename(@table))
              and c.name = @column;
            """;
        _ = command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = name.Schema;
        _ = command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = name.Table;
        _ = command.Parameters.Add("@column", SqlDbType.NVarChar, 128).Value = name.Column;
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as bool?;
    }

    /// <summary>
    /// Every column the script makes <c>NOT NULL</c>, wherever its control flow puts it: with an <c>ALTER COLUMN</c>,
    /// or in the new table of a rebuild, which can hold columns that already were.
    /// </summary>
    internal static List<NotNullWrite> NotNullWrites(string script)
    {
        var writes = new List<NotNullWrite>();
        var renames = new ScriptRenames();
        foreach (var (startLine, fragment) in SqlCmdScript.Parse(script, "the publish script"))
        {
            foreach (var statement in ((TSqlScript)fragment).Batches.SelectMany(batch => Collation.Executed(batch.Statements)))
            {
                renames.Observe(statement);
                (SchemaObjectName? name, var prefix, IEnumerable<(Identifier Column, TSqlFragment At)> columns) = statement switch
                {
                    AlterTableAlterColumnStatement { AlterTableAlterColumnOption: AlterTableAlterColumnOption.NotNull } alter when alter.SchemaObjectName.BaseIdentifier.Value is not ['#', ..] =>
                        (alter.SchemaObjectName, "", [(alter.ColumnIdentifier, (TSqlFragment)alter)]),
                    CreateTableStatement create when create.SchemaObjectName.BaseIdentifier.Value.StartsWith(ScriptRenames.RebuildPrefix, StringComparison.OrdinalIgnoreCase) =>
                        (create.SchemaObjectName, ScriptRenames.RebuildPrefix, (create.Definition?.ColumnDefinitions ?? [])
                            .Where(definition => definition.ComputedColumnExpression is null && definition.Constraints.OfType<NullableConstraintDefinition>().Any(constraint => !constraint.Nullable))
                            .Select(definition => (definition.ColumnIdentifier, (TSqlFragment)definition))),
                    _ => (null, "", []),
                };
                if (name is null)
                {
                    continue;
                }

                var schema = name.SchemaIdentifier?.Value ?? "dbo";
                var table = name.BaseIdentifier.Value[prefix.Length..];
                writes.AddRange(columns.Select(column =>
                    new NotNullWrite(schema, table, column.Column.Value, startLine + column.At.StartLine - 1, renames.InDatabase(schema, table, column.Column.Value))));
            }
        }

        return writes;
    }
}

internal sealed record NotNullWrite(string Schema, string Table, string Column, int Line, IReadOnlyList<ColumnName> InDatabase)
{
    public string Object => SqlModelName.Format([Schema, Table]);
}
