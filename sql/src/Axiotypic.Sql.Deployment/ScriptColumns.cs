// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The writes to permanent columns in script order. Follow each rename once so the type, collation and nullability
/// checks all look up a column under the same names, even if the script renames it again later.
/// </summary>
internal sealed class ScriptColumns
{
    public List<CharacterColumnWrite> Characters { get; } = [];

    public List<TypeWrite> Types { get; } = [];

    public List<NotNullWrite> NotNullWrites { get; } = [];

    public static ScriptColumns Read(string script, IReadOnlyDictionary<string, SqlColumnType> aliasTypes)
    {
        var columns = new ScriptColumns();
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
                    AlterTableAlterColumnStatement change => (change.SchemaObjectName, "AlterColumn", null),
                    _ => (null, null, null),
                };
                if (name is null || kind is null || name.BaseIdentifier.Value is ['#', ..])
                {
                    continue;
                }

                var schema = name.SchemaIdentifier?.Value ?? "dbo";
                var table = kind is "TableRebuild" ? name.BaseIdentifier.Value[ScriptRenames.RebuildPrefix.Length..] : name.BaseIdentifier.Value;
                if (statement is AlterTableAlterColumnStatement alter)
                {
                    Add(alter.ColumnIdentifier.Value, alter.DataType, alter.Collation, alter.AlterTableAlterColumnOption is AlterTableAlterColumnOption.NotNull, alter);
                }
                else
                {
                    // File tables have no definitions. Computed columns take their type from their expression.
                    foreach (var definition in definitions ?? [])
                    {
                        if (definition.ComputedColumnExpression is null)
                        {
                            Add(definition.ColumnIdentifier.Value, definition.DataType, definition.Collation,
                                definition.Constraints.OfType<NullableConstraintDefinition>().Any(constraint => !constraint.Nullable), definition);
                        }
                    }
                }

                void Add(string column, DataTypeReference? reference, Identifier? collation, bool required, TSqlFragment at)
                {
                    var line = startLine + at.StartLine - 1;
                    var existing = kind is "AlterColumn" or "TableRebuild";
                    IReadOnlyList<ColumnName> names = existing ? renames.InDatabase(schema, table, column) : [];
                    if (existing && required)
                    {
                        columns.NotNullWrites.Add(new NotNullWrite(schema, table, column, line, names));
                    }

                    // An ALTER COLUMN without a type, such as ADD SPARSE, also leaves the collation alone.
                    if (reference is null)
                    {
                        return;
                    }

                    var type = SqlColumnType.FromScript(reference, aliasTypes);
                    if (existing)
                    {
                        columns.Types.Add(new TypeWrite(schema, table, column, type, line, names));
                    }

                    if (type.Name is "char" or "varchar" or "nchar" or "nvarchar" or "text" or "ntext")
                    {
                        columns.Characters.Add(new CharacterColumnWrite(schema, table, column, Text(reference), type.Name, collation?.Value, kind, line, names));
                    }
                }
            }
        }

        return columns;
    }

    // Descends through control flow (a rebuild's transaction, an IF around a seed, a step's TRY) but
    // never into a module body: a procedure that would create a table creates nothing when defined.
    private static IEnumerable<TSqlStatement> Executed(IEnumerable<TSqlStatement?> statements)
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

    private static string Text(TSqlFragment fragment) =>
        string.Concat(Enumerable.Range(fragment.FirstTokenIndex, fragment.LastTokenIndex - fragment.FirstTokenIndex + 1)
            .Select(index => fragment.ScriptTokenStream[index].Text));
}

internal sealed record CharacterColumnWrite(
    string Schema, string Table, string Column, string Type, string CharacterType, string? Collation, string Kind, int Line,
    IReadOnlyList<ColumnName> InDatabase)
{
    public string Object => SqlModelName.Format([Schema, Table]);
}
