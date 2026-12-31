// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using static Axiotypic.Sql.EntityFrameworkCore.Testing.SqlProjectSchema;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>Compares the tables and views that an EF Core model maps with those that a SQL project declares.</summary>
internal static class ContextModelComparer
{
    /// <summary>Compares the two, and orders the differences by object and rule.</summary>
    public static IReadOnlyList<ModelDifference> Compare(IRelationalModel model, SqlProjectSchema schema, ForeignKeyNames? foreignKeys = null)
    {
        foreignKeys ??= new ForeignKeyNames();
        var differences = new List<ModelDifference>();
        foreach (var table in model.Tables)
        {
            CompareTable(table, schema, foreignKeys, differences);
        }

        foreach (var view in model.Views)
        {
            CompareView(view, schema, differences);
        }

        return [.. differences.OrderBy(d => d.ObjectName, StringComparer.Ordinal).ThenBy(d => d.Rule)];
    }

    private static void CompareTable(
        ITable table,
        SqlProjectSchema schema,
        ForeignKeyNames foreignKeys,
        List<ModelDifference> differences)
    {
        var name = Name(table);

        if (!schema.Tables.TryGetValue(name, out var sqlTable) || sqlTable.IsView)
        {
            differences.Add(new(ModelDifferenceRule.MissingTable, name,
                sqlTable is null ? "EF table, no SQL table or view" : "EF table, SQL view"));
            return;
        }

        var storeObject = StoreObjectIdentifier.Table(table.Name, table.Schema);

        foreach (var column in table.Columns)
        {
            var columnName = $"{name}.{NamePart(column.Name)}";

            CompareCollection(column, columnName, differences);

            if (!sqlTable.Columns.TryGetValue(column.Name, out var sqlColumn))
            {
                differences.Add(new(ModelDifferenceRule.MissingColumn, columnName, $"EF {column.StoreType}, no SQL column"));
                continue;
            }

            // SQL Server refuses a value for a computed column, and nothing fills a column that only EF Core takes for one.
            if (sqlColumn.IsComputed ? IsWritten(column) : column.ComputedColumnSql is not null)
            {
                differences.Add(new(ModelDifferenceRule.Computed, columnName,
                    sqlColumn.Type is null ? "EF writes it, SQL computed" : "EF computed, SQL not computed"));
            }

            if (sqlColumn.Type is not { } sqlType)
            {
                // The model does not say what type SQL Server gives the expression.
                continue;
            }

            CompareType(columnName, StoreType(column, sqlType), sqlType, differences);

            // SQL Server writes every row version whatever the column declares, so its nullability means nothing.
            if (sqlType.Name != "rowversion"
                && column.IsNullable != sqlColumn.AcceptsNull
                && !IsSubtypeColumnAlwaysWritten(column, sqlColumn))
            {
                differences.Add(new(ModelDifferenceRule.Nullability, columnName,
                    $"EF {Nullability(column.IsNullable)}, SQL {Nullability(sqlColumn.AcceptsNull)}"
                    + (sqlColumn.HasNotNullCheck ? " by check constraint" : string.Empty)));
            }

            var isIdentity = column.PropertyMappings.Any(mapping =>
                mapping.Property.GetValueGenerationStrategy(storeObject) == SqlServerValueGenerationStrategy.IdentityColumn);

            if (isIdentity != sqlColumn.IsIdentity)
            {
                differences.Add(new(ModelDifferenceRule.Identity, columnName,
                    $"EF {Identity(isIdentity)}, SQL {Identity(sqlColumn.IsIdentity)}"));
            }
        }

        if (table.PrimaryKey is { } primaryKey)
        {
            var columns = primaryKey.Columns.Select(column => column.Name).ToList();

            if (sqlTable.PrimaryKey is not { } sqlColumns || !SameColumns(columns, sqlColumns, schema.NameComparer))
            {
                differences.Add(new(ModelDifferenceRule.PrimaryKey, name,
                    $"EF ({Join(columns)}), SQL {(sqlTable.PrimaryKey is null ? "none" : $"({Join(sqlTable.PrimaryKey)})")}"));
            }
        }

        var mapped = table.Columns.Select(column => column.Name).ToHashSet(schema.NameComparer);
        CompareForeignKeys(table, name, sqlTable, schema.NameComparer, mapped, foreignKeys, differences);

        // A keyless mapping is read-only, so EF Core never attempts an insert.
        if (table.PrimaryKey is null)
        {
            return;
        }

        foreach (var sqlColumn in sqlTable.Columns.Values)
        {
            if (!mapped.Contains(sqlColumn.Name)
                && sqlColumn.Type is { } type
                && type.Name != "rowversion"
                && !sqlColumn.AcceptsNull
                && !sqlColumn.HasDefault
                && !sqlColumn.IsIdentity
                && !sqlColumn.IsGeneratedAlways)
            {
                differences.Add(new(ModelDifferenceRule.UnmappedRequiredColumn, $"{name}.{NamePart(sqlColumn.Name)}",
                    $"SQL {type} not null with no default, not mapped by EF"));
            }
        }
    }

    // A column containing a whole JSON object has no individual property mappings.
    private static bool IsWritten(IColumn column) =>
        column.Table.PrimaryKey is not null
        && (column.PropertyMappings.Count == 0 || column.PropertyMappings.Any(mapping =>
            mapping.Property.GetBeforeSaveBehavior() is PropertySaveBehavior.Save
            || mapping.Property.GetAfterSaveBehavior() is PropertySaveBehavior.Save));

    // EF Core leaves a column nullable when only some of the types in a table-per-hierarchy mapping have
    // it, even if each of them requires a value. It never writes the column for the other types' rows, so a
    // SQL default fills them, and a NOT NULL column with a default holds both. Without a default, the column
    // holds every row only if each concrete type in the table requires it.
    private static bool IsSubtypeColumnAlwaysWritten(IColumn column, SqlColumnSchema sqlColumn)
    {
        if (!column.IsNullable || sqlColumn.AcceptsNull)
        {
            return false;
        }

        var owners = column.PropertyMappings.Select(mapping => RequiringEntityType(mapping.Property)).ToList();

        // A column that holds a whole object as JSON has no property. EF Core writes NULL to it when there is no object.
        if (owners.Count is 0 || !owners.All(owner => owner is { BaseType: not null }
            && owner.GetMappingStrategy() is null or RelationalAnnotationNames.TphMappingStrategy))
        {
            return false;
        }

        // An owned type can share the table, and its values are in the rows of these types.
        var root = owners[0]!.GetRootType();
        return sqlColumn.HasDefault
            || column.Table.EntityTypeMappings
                .Select(mapping => mapping.TypeBase)
                .OfType<IEntityType>()
                .Where(type => type.GetRootType() == root && !type.IsAbstract())
                .All(type => owners.Any(owner => owner!.IsAssignableFrom(type)));
    }

    // The entity type whose rows always have a value for the property: its declaring type, through any
    // required complex properties. Null if the property, or a complex property on the way, is optional.
    private static IEntityType? RequiringEntityType(IProperty property)
    {
        if (property.IsNullable)
        {
            return null;
        }

        var type = property.DeclaringType;

        while (type is IComplexType complexType)
        {
            if (complexType.ComplexProperty.IsNullable)
            {
                return null;
            }

            type = complexType.ComplexProperty.DeclaringType;
        }

        return type as IEntityType;
    }

    private static void CompareForeignKeys(
        ITable table,
        string name,
        SqlTableSchema sqlTable,
        StringComparer names,
        HashSet<string> mapped,
        ForeignKeyNames foreignKeys,
        List<ModelDifference> differences)
    {
        if (sqlTable.ForeignKeys.Count == 0 && !table.ForeignKeyConstraints.Any())
        {
            return;
        }

        // Match complete relationships first. A column may reference several tables, or several keys on one table.
        // Only a relationship that needs a constraint can use a partial match to explain what differs.
        var byPrincipal = sqlTable.ForeignKeys.ToLookup(key => key.PrincipalTable, names);
        var compared = new HashSet<SqlForeignKeySchema>(ReferenceEqualityComparer.Instance);
        var missing = new List<IForeignKeyConstraint>();
        var actions = new HashSet<ReferentialAction>();
        foreach (var foreignKey in table.ForeignKeyConstraints)
        {
            var principal = Name(foreignKey.PrincipalTable);
            actions.Clear();
            foreach (var candidate in byPrincipal[principal])
            {
                if (SamePairs(candidate, foreignKey, names))
                {
                    // Repeated constraints belong to this relationship but may disagree on delete behavior.
                    _ = compared.Add(candidate);
                    _ = actions.Add(candidate.OnDelete);
                }
            }

            var excluded = IsExcludedFromMigrations(foreignKey);
            if (actions.Count == 0)
            {
                if (!excluded)
                {
                    missing.Add(foreignKey);
                }

                continue;
            }

            if (excluded)
            {
                differences.Add(new(ModelDifferenceRule.ForeignKey, foreignKeys.For(ModelDifferenceRule.ForeignKey, name, foreignKey),
                    $"EF excludes the constraint to {principal} from migrations, SQL references {principal}"));
                continue;
            }

            // SQL Server has no RESTRICT. EF Core creates Restrict as NO ACTION.
            var onDelete = foreignKey.OnDeleteAction == ReferentialAction.Restrict
                ? ReferentialAction.NoAction
                : foreignKey.OnDeleteAction;

            if (actions.Count != 1 || !actions.Contains(onDelete))
            {
                differences.Add(new(ModelDifferenceRule.DeleteBehavior, foreignKeys.For(ModelDifferenceRule.DeleteBehavior, name, foreignKey),
                    $"EF {onDelete}, SQL {string.Join(", ", actions.Order())}"));
            }
        }

        foreach (var foreignKey in missing)
        {
            var columns = foreignKey.Columns.Select(column => column.Name).ToList();
            var columnSet = columns.ToHashSet(names);
            var principal = Name(foreignKey.PrincipalTable);
            var keyName = foreignKeys.For(ModelDifferenceRule.ForeignKey, name, foreignKey);
            var sqlKey = sqlTable.ForeignKeys.FirstOrDefault(key => !compared.Contains(key) && columnSet.SetEquals(key.Columns));
            if (sqlKey is null)
            {
                differences.Add(new(ModelDifferenceRule.ForeignKey, keyName, $"EF references {principal}, no SQL constraint"));
                continue;
            }

            _ = compared.Add(sqlKey);
            if (!names.Equals(sqlKey.PrincipalTable, principal))
            {
                differences.Add(new(ModelDifferenceRule.ForeignKey, keyName,
                    $"EF references {principal}, SQL references {sqlKey.PrincipalTable}"));
            }
            else
            {
                var referenced = columns.Select(column => ReferencedColumn(sqlKey, column, names)!);
                differences.Add(new(ModelDifferenceRule.ForeignKey, keyName,
                    $"EF references {principal}({Join(foreignKey.PrincipalColumns.Select(column => column.Name))}), "
                    + $"SQL references {sqlKey.PrincipalTable}({Join(referenced)})"));
            }
        }

        foreach (var sqlKey in sqlTable.ForeignKeys)
        {
            if (!compared.Contains(sqlKey) && sqlKey.Columns.All(mapped.Contains))
            {
                differences.Add(new(ModelDifferenceRule.UnmodeledForeignKey, foreignKeys.For(name, sqlKey),
                    $"SQL references {sqlKey.PrincipalTable}({Join(sqlKey.PrincipalColumns)}), EF has no relationship"));
            }
        }
    }

    // Track the old names as we form the new ones. Parsing a display name would confuse separators in quoted identifiers.
    internal sealed class ForeignKeyNames
    {
        private readonly Dictionary<(ModelDifferenceRule, string), string?> _aliases = [];

        public string For(ModelDifferenceRule rule, string table, IForeignKeyConstraint key) =>
            Register(rule, table, key.Columns.Select(column => column.Name), Name(key.PrincipalTable), key.PrincipalColumns.Select(column => column.Name));

        public string For(string table, SqlForeignKeySchema key) =>
            Register(ModelDifferenceRule.UnmodeledForeignKey, table, key.Columns, key.PrincipalTable, key.PrincipalColumns);

        // A null alias means the same name referred to more than one relationship for this rule.
        public string? Resolve(KnownDifference difference) =>
            _aliases.GetValueOrDefault((difference.Rule, difference.ObjectName), difference.ObjectName);

        private string Register(ModelDifferenceRule rule, string table, IEnumerable<string> columns, string principal, IEnumerable<string> referenced)
        {
            var previous = $"{table}({Join(columns)}) -> {principal}";
            var current = $"{previous}({Join(referenced)})";
            var key = (rule, previous);
            if (!_aliases.TryAdd(key, current) && _aliases[key] != current)
            {
                _aliases[key] = null;
            }

            return current;
        }
    }

    // Whether each dependent column references the same principal column. The order of the pairs means nothing.
    private static bool SamePairs(SqlForeignKeySchema sqlKey, IForeignKeyConstraint foreignKey, StringComparer names)
    {
        if (sqlKey.Columns.Count != foreignKey.Columns.Count)
        {
            return false;
        }

        for (var index = 0; index < foreignKey.Columns.Count; index++)
        {
            var referenced = ReferencedColumn(sqlKey, foreignKey.Columns[index].Name, names);
            if (!names.Equals(referenced, foreignKey.PrincipalColumns[index].Name))
            {
                return false;
            }
        }

        return true;
    }

    private static string? ReferencedColumn(SqlForeignKeySchema key, string column, StringComparer names)
    {
        for (var index = 0; index < key.Columns.Count; index++)
        {
            if (names.Equals(key.Columns[index], column))
            {
                return key.PrincipalColumns[index];
            }
        }

        return null;
    }

    // A relationship declared with ExcludeForeignKeyFromMigrations() deliberately has no constraint.
    private static bool IsExcludedFromMigrations(IForeignKeyConstraint foreignKey)
    {
        return foreignKey.MappedForeignKeys.All(key => key.IsExcludedFromMigrations());
    }

    private static void CompareView(IView view, SqlProjectSchema schema, List<ModelDifference> differences)
    {
        var name = Name(view);

        // EF Core only reads a view, so a table serves as well.
        if (!schema.Tables.TryGetValue(name, out var sqlView))
        {
            differences.Add(new(ModelDifferenceRule.MissingTable, name, "EF view, no SQL view or table"));
            return;
        }

        foreach (var column in view.Columns)
        {
            var columnName = $"{name}.{NamePart(column.Name)}";
            CompareCollection(column, columnName, differences);

            if (!sqlView.Columns.ContainsKey(column.Name))
            {
                differences.Add(new(ModelDifferenceRule.MissingColumn, columnName,
                    $"EF {column.StoreType}, no SQL column"));
            }
        }
    }

    // EF Core 11's Property() configures a collection as a scalar: EF Core gives it no element type and
    // stores it as a JSON string through its own converter. It still reads and writes, but a query over its
    // elements no longer translates. A converter the model configures itself is deliberate.
    private static void CompareCollection(IColumnBase column, string columnName, List<ModelDifference> differences)
    {
        var property = column.PropertyMappings
            .Select(mapping => mapping.Property)
            .FirstOrDefault(property => property.GetElementType() is null
                && property.GetTypeMapping().Converter?.GetType() is { IsGenericType: true } converter
                && converter.GetGenericTypeDefinition() == typeof(CollectionToJsonStringConverter<>));

        if (property is not null)
        {
            differences.Add(new(ModelDifferenceRule.ScalarCollection, columnName,
                $"EF maps {property.DeclaringType.DisplayName()}.{property.Name} as a JSON string, not a primitive "
                + "collection, so queries over its elements do not translate. Configure it with PrimitiveCollection()."));
        }
    }

    private static SqlStoreType StoreType(IColumn column, SqlStoreType sql)
    {
        var storeType = SqlStoreType.Parse(column.StoreType);

        // EF Core gives a Unicode string declared longer than 4,000 characters nvarchar(max), the only
        // Unicode type that holds it, so over a varchar the declared length is the one to compare.
        return storeType is { Name: "nvarchar", IsMax: true }
               && sql.Name == "varchar"
               && column.MaxLength is > 4000 and var length
            ? storeType with { Length = length }
            : storeType;
    }

    private static void CompareType(string column, SqlStoreType ef, SqlStoreType sql, List<ModelDifference> differences)
    {
        var detail = $"EF {ef}, SQL {sql}";

        if ((ef.IsString && sql.IsString) || (ef.IsBinary && sql.IsBinary))
        {
            // EF Core's Unicode parameters reach a UTF-8 varchar column intact; non-Unicode ones
            // cannot carry everything an nvarchar column holds.
            if (sql.IsUnicode && !ef.IsUnicode)
            {
                differences.Add(new(ModelDifferenceRule.ColumnType, column, detail));
            }

            if (ef.IsFixedLength != sql.IsFixedLength)
            {
                differences.Add(new(ModelDifferenceRule.FixedLength, column, detail));
            }

            if (ef.Length != sql.Length)
            {
                differences.Add(new(ModelDifferenceRule.Length, column, detail));
            }

            return;
        }

        // A JSON string EF Core serializes itself, stored in a native json column.
        if (sql.Name == "json" && ef.IsString && ef.IsMax)
        {
            return;
        }

        if (ef.Name != sql.Name || ef.Length != sql.Length)
        {
            differences.Add(new(ModelDifferenceRule.ColumnType, column, detail));
        }
        else if (ef.Precision != sql.Precision || ef.Scale != sql.Scale)
        {
            differences.Add(new(ModelDifferenceRule.Precision, column, detail));
        }
    }

    private static bool SameColumns(IEnumerable<string> first, IEnumerable<string> second, StringComparer names) =>
        first.ToHashSet(names).SetEquals(second);

    private static string Name(ITableBase table) => $"{NamePart(table.Schema ?? "dbo")}.{NamePart(table.Name)}";

    private static string Join(IEnumerable<string> columns) => string.Join(", ", columns.Select(NamePart));

    private static string Nullability(bool isNullable) => isNullable ? "null" : "not null";

    private static string Identity(bool isIdentity) => isIdentity ? "identity" : "not identity";
}
