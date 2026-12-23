// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Finds changes to a different code page, for which sqlpackage raises no alert. It compares the columns the script
/// writes with the database's own, under the name each has there. A code page that lacks a character replaces it silently, even when the column's
/// type and length stay the same.
/// </summary>
internal static class CollationChanges
{
    private const int Utf8 = 65001;

    public static async Task<IReadOnlyList<DataLossIssue>> ReadAsync(SqlServerTarget target, Dacpac dacpac, string scriptPath, CancellationToken cancellationToken)
    {
        var script = await File.ReadAllTextAsync(scriptPath, cancellationToken).ConfigureAwait(false);
        var writes = Collation.WrittenColumns(script, dacpac.AliasTypes())
            .Where(column => column.Kind is "AlterColumn" or "TableRebuild" &&
                column.CharacterType is SqlDataTypeOption.Char or SqlDataTypeOption.VarChar or SqlDataTypeOption.Text)
            .DistinctBy(column => (column.Schema, column.Table, column.Column, column.Collation?.Value))
            .ToList();
        if (writes.Count is 0)
        {
            return [];
        }

        var issues = new List<DataLossIssue>();
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            foreach (var column in writes)
            {
                Change? change = null;
                foreach (var name in column.InDatabase)
                {
                    change ??= await ReadChangeAsync(connection, column, name, cancellationToken).ConfigureAwait(false);
                }

                // A rebuild can add columns. A new column converts no existing value.
                if (change is null || change.NewCodePage is Utf8 || change.CodePage == change.NewCodePage)
                {
                    continue;
                }

                var currentType = $"{change.Type} COLLATE {change.Collation}";
                var newType = $"{Collation.Text(column.Type)} COLLATE {change.NewCollation}";
                issues.Add(new DataLossIssue
                {
                    Classification = DataLossKind.NonUtf8CollationChange,
                    Authorizable = false,
                    DeclaredRetirement = false,
                    Table = column.Object,
                    Column = column.Column,
                    CurrentType = currentType,
                    NewType = newType,
                    Text = $"{column.Object}.[{column.Column}] changes from {currentType} to {newType} " +
                        $"(script line {column.Line}). The target code page can silently substitute '?' for characters it cannot hold.",
                });
            }
        }

        return issues;
    }

    // What the write does to the column the database has under this name, or null when it has no character column there.
    private static async Task<Change?> ReadChangeAsync(SqlConnection connection, CharacterColumnWrite column, ColumnName name, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            declare @effective nvarchar(128) = case
                when @collation is null
                    then convert(nvarchar(128), databasepropertyex(db_name(), N'Collation'))
                else @collation end;
            select c.collation_name,
                   case when c.system_type_id in (99, 231, 239) then 1200
                        else convert(int, collationproperty(c.collation_name, 'CodePage')) end,
                   type_name(c.system_type_id), @effective,
                   convert(int, collationproperty(@effective, 'CodePage'))
            from sys.columns c
            where c.object_id = object_id(quotename(@schema) + N'.' + quotename(@table))
              and c.name = @column and c.collation_name is not null and c.is_computed = 0;
            """;
        _ = command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = name.Schema;
        _ = command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = name.Table;
        _ = command.Parameters.Add("@column", SqlDbType.NVarChar, 128).Value = name.Column;
        var collation = column.Collation?.Value;
        _ = command.Parameters.Add("@collation", SqlDbType.NVarChar, 128).Value =
            collation is null || collation.Equals("database_default", StringComparison.OrdinalIgnoreCase) ? DBNull.Value : collation;
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            return await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) || await reader.IsDBNullAsync(4, cancellationToken).ConfigureAwait(false)
                ? throw new SqlDeploymentException($"The code pages for {column.Object}.[{column.Column}] could not be read.")
                : new Change(reader.GetString(2), reader.GetString(0), reader.GetInt32(1), reader.GetString(3), reader.GetInt32(4));
        }
    }

    private sealed record Change(string Type, string Collation, int CodePage, string NewCollation, int NewCodePage);
}
