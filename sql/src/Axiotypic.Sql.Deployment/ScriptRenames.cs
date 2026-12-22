// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>A column by the names of its schema and table.</summary>
internal sealed record ColumnName(string Schema, string Table, string Column);

/// <summary>
/// Follows the renames and moves of a publish script. sqlpackage makes them first and alters each table and column under
/// its new name, which the database does not have yet. Give it each statement in order, and it says what a column is
/// called in the database that the script has not run on.
/// </summary>
internal sealed class ScriptRenames
{
    /// <summary>DacFx's prefix for what a rebuild makes and then renames over the original.</summary>
    public const string RebuildPrefix = "tmp_ms_xx_";

    // By the name a table has at this point of the script, the one it has in the database.
    private readonly Dictionary<(string Schema, string Table), (string Schema, string Table)> _tables = new(NameComparer.Instance);
    // By a table's name in the database and a column's at this point, the column's in the database.
    private readonly Dictionary<(string Table, string Column), string> _columns = new(NameComparer.Instance);

    public void Observe(TSqlStatement statement)
    {
        if (statement is AlterSchemaStatement { ObjectKind: SecurityObjectKind.NotSpecified or SecurityObjectKind.Object } move)
        {
            var (schema, table) = (move.ObjectName.SchemaIdentifier?.Value ?? "dbo", move.ObjectName.BaseIdentifier.Value);
            RenameTable((schema, table), (move.Name.Value, table));
        }
        else if (ReadRename(statement) is var (parts, newName) && !parts[^1].StartsWith(RebuildPrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (parts is [var schema, var table, var column])
            {
                var inDatabase = Key(TableInDatabase((schema, table)));
                _ = _columns.Remove((inDatabase, column), out var original);
                _columns[(inDatabase, newName)] = original ?? column;
            }
            else if (parts is [var ownSchema, var name])
            {
                RenameTable((ownSchema, name), (ownSchema, newName));
            }
        }
    }

    /// <summary>
    /// The names to look a column up under, best first. The name in the script follows, because a rename inside a
    /// condition, such as a once-only step's, may have been made by an earlier publish.
    /// </summary>
    public IReadOnlyList<ColumnName> InDatabase(string schema, string table, string column)
    {
        var (originalSchema, originalTable) = TableInDatabase((schema, table));
        var original = _columns.GetValueOrDefault((Key((originalSchema, originalTable)), column), column);
        return [.. new[] { new ColumnName(originalSchema, originalTable, original), new ColumnName(schema, table, column) }.Distinct()];
    }

    private void RenameTable((string Schema, string Table) from, (string Schema, string Table) to)
    {
        var original = TableInDatabase(from);
        _ = _tables.Remove(from);
        _tables[to] = original;
    }

    private (string Schema, string Table) TableInDatabase((string Schema, string Table) table) => _tables.GetValueOrDefault(table, table);

    private static string Key((string Schema, string Table) table) => SqlModelName.Format([table.Schema, table.Table]);

    // execute sp_rename N'[schema].[table]', N'new name', or the same with a column's name or named parameters. The new
    // name is one identifier, never bracketed.
    private static (IReadOnlyList<string> Parts, string NewName)? ReadRename(TSqlStatement statement)
    {
        if (statement is not ExecuteStatement { ExecuteSpecification.ExecutableEntity: ExecutableProcedureReference { ProcedureReference.ProcedureReference.Name.BaseIdentifier.Value: { } procedure } call } ||
            !procedure.Equals("sp_rename", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? Argument(string name, int position) =>
            (call.Parameters.FirstOrDefault(parameter => name.Equals(parameter.Variable?.Name, StringComparison.OrdinalIgnoreCase)) ??
                (call.Parameters.Count > position && call.Parameters[position].Variable is null ? call.Parameters[position] : null))?.ParameterValue is StringLiteral literal
                ? literal.Value
                : null;

        // A name without its schema is not one that sqlpackage writes. An index, a statistic and a type can each share a
        // name with a column or a table, so the type says which was renamed.
        return Argument("@objname", 0) is { } name && Argument("@newname", 1) is { } newName && SqlModelName.SplitParts(name) is { Count: 2 or 3 } parts &&
            (Argument("@objtype", 2) ?? "") is var type &&
            (type.Length is 0 || type.Equals(parts.Count is 3 ? "COLUMN" : "OBJECT", StringComparison.OrdinalIgnoreCase))
            ? (parts, newName)
            : null;
    }

    private sealed class NameComparer : IEqualityComparer<(string, string)>
    {
        public static readonly NameComparer Instance = new();

        public bool Equals((string, string) x, (string, string) y) =>
            x.Item1.Equals(y.Item1, StringComparison.OrdinalIgnoreCase) && x.Item2.Equals(y.Item2, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string, string) name) =>
            HashCode.Combine(name.Item1.GetHashCode(StringComparison.OrdinalIgnoreCase), name.Item2.GetHashCode(StringComparison.OrdinalIgnoreCase));
    }
}
