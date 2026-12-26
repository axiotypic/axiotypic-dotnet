// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The collation gate. sqlpackage writes no COLLATE for a column in the model's default collation, and SQL Server
/// gives such a column the database's. Where the two differ, the column silently lands in the database's, and no
/// later report shows it. So the gate reads the script for character columns written without a COLLATE. No allowance
/// covers one: the remedy is a COLLATE in the SQL project.
/// </summary>
internal static class Collation
{
    public static async Task<(CollationCheck Check, ScriptColumns Columns)> CheckAsync(
        SqlServerTarget target, Dacpac dacpac, string script, CancellationToken cancellationToken)
    {
        var database = await ReadDatabaseCollationAsync(target, cancellationToken).ConfigureAwait(false);
        var model = dacpac.Collation();
        // SQL Server compares collation names case-insensitively.
        var differs = !string.Equals(database, model, StringComparison.OrdinalIgnoreCase);
        try
        {
            var columns = ScriptColumns.Read(script, dacpac.AliasTypes());
            return (new CollationCheck(database, model, differs ? DefaultCollationColumns(columns) : [], null), columns);
        }
        catch (SqlDeploymentException exception) when (differs)
        {
            // The collation gate refuses a script it cannot check. No other gate may use a partial parse.
            return (new CollationCheck(database, model, [], exception.Message), new ScriptColumns());
        }
    }

    public static GateResult Gate(CollationCheck check)
    {
        if (check.Error is null && check.Columns.Count is 0)
        {
            return GateResult.Pass("collation");
        }

        // SQL Server accepts a COLLATE on a sysname column, and on no other type of the project's own.
        var aliased = check.Columns.Any(column => column.DataType is ['[', ..] && !column.DataType.EndsWith("[sysname]", StringComparison.OrdinalIgnoreCase))
            ? " A column of an alias type cannot have one, so give it the type that the alias stands for."
            : "";
        var lead = $"The database's default collation is `{check.Database}`, not the model's `{check.Model}`, and sqlpackage writes no COLLATE for a column at the model's default";
        return GateResult.Refuse("collation", check.Error is { } error
            ? $"{lead}. The publish script could not be read to find the character columns that would take `{check.Database}`: {error}"
            : $"{lead}. So these character columns would be created or altered in `{check.Database}`: " +
              string.Join("; ", check.Columns.Select(column => $"`{column.Object}.[{column.Column}]` {column.DataType}, {column.Kind} (script line {column.Line})")) +
              $". Declare `collate {check.Model}` on each in the SQL project, then take a new report.{aliased} Nothing can allow this: once a column is in the database's collation, no report shows it.");
    }

    private static async Task<string> ReadDatabaseCollationAsync(SqlServerTarget target, CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using var command = connection.CreateCommand();
            command.CommandText = "select convert(nvarchar(128), databasepropertyex(db_name(), N'Collation'));";
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string
                ?? throw new SqlDeploymentException("The database's default collation could not be read.");
        }
    }

    // An explicit database_default takes the same collation as no COLLATE clause.
    private static List<DefaultCollationColumn> DefaultCollationColumns(ScriptColumns columns) =>
        columns.Characters
            .Where(column => column.Collation is null || column.Collation.Equals("database_default", StringComparison.OrdinalIgnoreCase))
            .Select(column => new DefaultCollationColumn(column.Object, column.Column, column.Type, column.Kind, column.Line))
            .ToList();
}
