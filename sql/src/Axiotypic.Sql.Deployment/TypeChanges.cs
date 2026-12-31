// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Finds columns whose new type cannot hold every value of the old one. sqlpackage raises an alert for some of these,
/// such as a shorter <c>varchar</c>, and none for others: <c>datetime</c> to <c>date</c> and <c>money</c> to
/// <c>decimal(19, 2)</c> cut each value without an error. So it compares the columns that the script writes with the
/// database's own, under the name each has there. The allowance covers one, as it covers those with an alert.
/// </summary>
internal static class TypeChanges
{
    public static async Task<IReadOnlyList<DataLossIssue>> ReadAsync(SqlServerTarget target, ScriptColumns columns, CancellationToken cancellationToken)
    {
        var writes = columns.Types
            .DistinctBy(write => (write.Schema, write.Table, write.Column, write.Type))
            .ToList();
        if (writes.Count is 0)
        {
            return [];
        }

        var issues = new List<DataLossIssue>();
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            foreach (var write in writes)
            {
                SqlColumnType? current = null;
                foreach (var name in write.InDatabase)
                {
                    current ??= await ReadTypeAsync(connection, name, cancellationToken).ConfigureAwait(false);
                }

                // A rebuild can add columns, and it writes the ones that stay as they are.
                if (current is null || write.Type.Holds(current))
                {
                    continue;
                }

                issues.Add(new DataLossIssue
                {
                    Classification = DataLossKind.TypeChange,
                    CanBeAuthorized = true,
                    DeclaredRetirement = false,
                    Table = write.Object,
                    Column = write.Column,
                    CurrentType = $"{current}",
                    NewType = $"{write.Type}",
                    Text = $"{write.Object}.[{write.Column}] changes from {current} to {write.Type} (script line {write.Line}), which cannot hold every value of the old type. " +
                        "sqlpackage raises no alert for this. SQL Server refuses some values, and rounds or cuts others without an error.",
                });
            }
        }

        return issues;
    }

    // The type of the column that the database has under this name, or null when it has none that holds values.
    private static async Task<SqlColumnType?> ReadTypeAsync(SqlConnection connection, ColumnName name, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        // The system type of every CLR type is the same one, and vector's is varbinary, so those are named by the user type.
        // An alias type, as sysname is, is named by the system type that it stands for.
        command.CommandText = """
            select case when t.is_assembly_type = 1 or (t.is_user_defined = 0 and t.name <> N'sysname') then t.name else type_name(c.system_type_id) end,
                   convert(int, c.max_length), convert(int, c.precision), convert(int, c.scale)
            from sys.columns c
            join sys.types t on t.user_type_id = c.user_type_id
            where c.object_id = object_id(quotename(@schema) + N'.' + quotename(@table))
              and c.name = @column and c.is_computed = 0;
            """;
        _ = command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = name.Schema;
        _ = command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = name.Table;
        _ = command.Parameters.Add("@column", SqlDbType.NVarChar, 128).Value = name.Column;
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                ? SqlColumnType.FromCatalog(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3))
                : null;
        }
    }
}

/// <summary>A type that a script gives a column of a table that exists.</summary>
internal sealed record TypeWrite(string Schema, string Table, string Column, SqlColumnType Type, int Line, IReadOnlyList<ColumnName> InDatabase)
{
    public string Object => SqlModelName.Format([Schema, Table]);
}
