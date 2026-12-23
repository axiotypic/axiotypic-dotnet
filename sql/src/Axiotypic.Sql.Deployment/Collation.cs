// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The collation gate. sqlpackage writes no COLLATE for a column in the model's default collation, and SQL Server
/// gives such a column the database's. Where the two differ, the column silently lands in the database's, and no
/// later report shows it. So the gate reads the script for character columns written without a COLLATE. No allowance
/// covers one: the remedy is a COLLATE in the SQL project.
/// </summary>
internal static class Collation
{
    private static readonly HashSet<SqlDataTypeOption> s_characterTypes =
    [
        SqlDataTypeOption.Char, SqlDataTypeOption.VarChar, SqlDataTypeOption.NChar,
        SqlDataTypeOption.NVarChar, SqlDataTypeOption.Text, SqlDataTypeOption.NText,
    ];

    public static async Task<CollationCheck> CheckAsync(SqlServerTarget target, Dacpac dacpac, string scriptPath, CancellationToken cancellationToken)
    {
        var database = await ReadDatabaseCollationAsync(target, cancellationToken).ConfigureAwait(false);
        var model = dacpac.Collation();
        // SQL Server compares collation names case-insensitively.
        if (string.Equals(database, model, StringComparison.OrdinalIgnoreCase))
        {
            return new CollationCheck(database, model, [], null);
        }

        try
        {
            var script = await File.ReadAllTextAsync(scriptPath, cancellationToken).ConfigureAwait(false);
            return new CollationCheck(database, model, DefaultCollationColumns(script, dacpac.AliasTypes()), null);
        }
        catch (SqlDeploymentException exception)
        {
            return new CollationCheck(database, model, [], exception.Message);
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

    // Every character column the script creates or alters without COLLATE, or with COLLATE
    // database_default, in script order: CREATE TABLE (a rebuild's tmp_ms_xx_ copy too), ALTER TABLE
    // ... ADD, an ALTER COLUMN that restates the type, and CREATE TYPE ... AS TABLE. DDL inside a string
    // is out of reach, and #temp tables and computed columns take their collation elsewhere.
    private static List<DefaultCollationColumn> DefaultCollationColumns(string script, IReadOnlyDictionary<string, SqlColumnType> aliasTypes) =>
        WrittenColumns(script, aliasTypes)
            .Where(column => TakesDatabaseCollation(column.Collation))
            .Select(column => new DefaultCollationColumn(column.Object, column.Column, Text(column.Type), column.Kind, column.Line))
            .ToList();

    /// <summary>Character-column writes, including the replacement table of a DacFx rebuild.</summary>
    internal static List<CharacterColumnWrite> WrittenColumns(string script, IReadOnlyDictionary<string, SqlColumnType> aliasTypes)
    {
        var columns = new List<CharacterColumnWrite>();
        var renames = new ScriptRenames();
        foreach (var (startLine, fragment) in SqlCmdScript.Parse(script, "the publish script"))
        {
            foreach (var statement in ((TSqlScript)fragment).Batches.SelectMany(batch => Executed(batch.Statements)))
            {
                renames.Observe(statement);
                var (name, kind, definitions) = statement switch
                {
                    CreateTableStatement create => (create.SchemaObjectName,
                        create.SchemaObjectName.BaseIdentifier.Value.StartsWith(ScriptRenames.RebuildPrefix, StringComparison.OrdinalIgnoreCase) ? "TableRebuild" : "CreateTable",
                        create.Definition?.ColumnDefinitions),
                    AlterTableAddTableElementStatement add => (add.SchemaObjectName, "AddColumn", add.Definition?.ColumnDefinitions),
                    CreateTypeTableStatement type => (type.Name, "CreateTableType", type.Definition?.ColumnDefinitions),
                    AlterTableAlterColumnStatement => (((AlterTableAlterColumnStatement)statement).SchemaObjectName, "AlterColumn", null),
                    _ => (null, null, null),
                };
                if (name is null || kind is null || name.BaseIdentifier.Value is ['#', ..])
                {
                    continue;
                }

                var schema = name.SchemaIdentifier?.Value ?? "dbo";
                var baseName = kind is "TableRebuild" ? name.BaseIdentifier.Value[ScriptRenames.RebuildPrefix.Length..] : name.BaseIdentifier.Value;
                IEnumerable<(Identifier Column, DataTypeReference? Type, Identifier? Collation, TSqlFragment At)> candidates = statement is AlterTableAlterColumnStatement alter
                    // An ALTER COLUMN without a type (ADD SPARSE, DROP ROWGUIDCOL) leaves the collation alone.
                    ? alter.DataType is { } ? [(alter.ColumnIdentifier, alter.DataType, alter.Collation, alter)] : []
                    // A file table is created without column definitions, because its columns are fixed.
                    : (definitions ?? []).Where(definition => definition.ComputedColumnExpression is null)
                        .Select(definition => (definition.ColumnIdentifier, (DataTypeReference?)definition.DataType, (Identifier?)definition.Collation, (TSqlFragment)definition));
                foreach (var candidate in candidates)
                {
                    if (CharacterType(candidate.Type, aliasTypes) is { } characterType)
                    {
                        columns.Add(new CharacterColumnWrite(
                            schema, baseName, candidate.Column.Value, candidate.Type!, characterType, candidate.Collation, kind, startLine + candidate.At.StartLine - 1,
                            renames.InDatabase(schema, baseName, candidate.Column.Value)));
                    }
                }
            }
        }

        return columns;
    }

    // Descends through control flow (a rebuild's transaction, an IF around a seed, a step's TRY) but
    // never into a module body: a procedure that would create a table creates nothing when defined.
    internal static IEnumerable<TSqlStatement> Executed(IEnumerable<TSqlStatement?> statements)
    {
        foreach (var statement in statements)
        {
            if (statement is null)
            {
                continue;
            }

            yield return statement;
            var nested = statement switch
            {
                BeginEndBlockStatement block => Executed(block.StatementList.Statements),
                IfStatement condition => Executed([condition.ThenStatement, condition.ElseStatement]),
                TryCatchStatement attempt => Executed([.. attempt.TryStatements.Statements, .. attempt.CatchStatements.Statements]),
                WhileStatement loop => Executed([loop.Statement]),
                _ => [],
            };
            foreach (var inner in nested)
            {
                yield return inner;
            }
        }
    }

    // `collate database_default` says outright that the column takes the database's collation: right
    // for a #temp table, and on a permanent table the same invisible column as no clause.
    private static bool TakesDatabaseCollation(Identifier? collation) =>
        collation is null || collation.Value.Equals("database_default", StringComparison.OrdinalIgnoreCase);

    // The built-in character type of a column, or null for any other. sysname is nvarchar(128) and parses as a user
    // type, as each of the project's alias types does.
    private static SqlDataTypeOption? CharacterType(DataTypeReference? type, IReadOnlyDictionary<string, SqlColumnType> aliasTypes) => type switch
    {
        SqlDataTypeReference sql when s_characterTypes.Contains(sql.SqlDataTypeOption) => sql.SqlDataTypeOption,
        UserDataTypeReference { Name: { } name } when name.BaseIdentifier.Value.Equals("sysname", StringComparison.OrdinalIgnoreCase) &&
            name.SchemaIdentifier?.Value.Equals("sys", StringComparison.OrdinalIgnoreCase) is not false => SqlDataTypeOption.NVarChar,
        UserDataTypeReference { Name: { } name } when aliasTypes.TryGetValue(SqlModelName.Format([name.SchemaIdentifier?.Value ?? "dbo", name.BaseIdentifier.Value]), out var alias) &&
            Enum.TryParse<SqlDataTypeOption>(alias.Name, ignoreCase: true, out var option) && s_characterTypes.Contains(option) => option,
        _ => null,
    };

    internal static string Text(TSqlFragment fragment) =>
        string.Concat(Enumerable.Range(fragment.FirstTokenIndex, fragment.LastTokenIndex - fragment.FirstTokenIndex + 1)
            .Select(index => fragment.ScriptTokenStream[index].Text));
}

internal sealed record CharacterColumnWrite(
    string Schema, string Table, string Column, DataTypeReference Type, SqlDataTypeOption CharacterType, Identifier? Collation, string Kind, int Line,
    IReadOnlyList<ColumnName> InDatabase)
{
    public string Object => SqlModelName.Format([Schema, Table]);
}
