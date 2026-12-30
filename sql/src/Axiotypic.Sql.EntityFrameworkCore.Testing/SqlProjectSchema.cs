// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>The tables and views that a SQL project declares, read from the <c>model.xml</c> in its DACPAC.</summary>
/// <remarks>
/// It reads the model as XML, which keeps the large DacFx package out of a test project. A column that it cannot read
/// is an error, and is never left out of the comparison.
/// </remarks>
internal sealed class SqlProjectSchema
{
    private static readonly XNamespace s_dac = "http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02";
    private static readonly SearchValues<char> s_separators = SearchValues.Create(".[](),");

    private SqlProjectSchema(IReadOnlyDictionary<string, SqlTableSchema> tables, StringComparer nameComparer)
    {
        Tables = tables;
        NameComparer = nameComparer;
    }

    /// <summary>The tables and views by <c>schema.name</c>.</summary>
    public IReadOnlyDictionary<string, SqlTableSchema> Tables { get; }

    /// <summary>Ordinal comparison with the project's case sensitivity.</summary>
    public StringComparer NameComparer { get; }

    /// <summary>Reads the model of a DACPAC, which is left open.</summary>
    /// <exception cref="InvalidDataException">There is no model, or it has something this cannot read.</exception>
    public static SqlProjectSchema Load(Stream dacpac)
    {
        using var archive = new ZipArchive(dacpac, ZipArchiveMode.Read, leaveOpen: true);
        return Read(DacpacParts.ReadXml(archive, "model.xml"));
    }

    /// <summary>Reads a <c>model.xml</c>.</summary>
    /// <exception cref="InvalidDataException">It has something this cannot read.</exception>
    public static SqlProjectSchema Read(XDocument model)
    {
        var root = model.Element(s_dac + "DataSchemaModel")
            ?? throw new InvalidDataException("The DACPAC's model.xml has no DataSchemaModel element.");
        var elements = Single(root.Elements(s_dac + "Model"), "Model element").Elements(s_dac + "Element").ToList();

        // A project's collation is case-insensitive unless the model says otherwise.
        var names = DacpacParts.Flag(root.Attribute("CollationCaseSensitive")?.Value, "CollationCaseSensitive")
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;
        var tables = new Dictionary<string, TableBuilder>(names);
        var aliasTypes = new Dictionary<string, XElement>(names);
        foreach (var alias in elements.Where(element => ElementType(element) is "SqlUserDefinedDataType"))
        {
            AddUnique(aliasTypes, ObjectKey(Name(alias)), alias);
        }

        foreach (var element in elements)
        {
            var type = ElementType(element);

            // A file table's columns are fixed, and a context can map them as any others.
            if (type is "SqlTable" or "SqlFileTable" or "SqlView")
            {
                var table = ReadTable(element, isView: type == "SqlView", names, aliasTypes);
                AddUnique(tables, table.Name, table);
            }
        }

        var declared = elements.Select(Name).ToHashSet(names);
        foreach (var element in elements)
        {
            switch (ElementType(element))
            {
                case "SqlPrimaryKeyConstraint":
                    if (DefiningTable(element, tables, declared) is { } keyed)
                    {
                        if (keyed.PrimaryKey is not null)
                        {
                            throw new InvalidDataException("The DACPAC's model.xml declares two primary keys for one table.");
                        }

                        keyed.PrimaryKey = KeyColumns(RelatedElements(element, "ColumnSpecifications")
                            .Select(specification => Single(References(specification, "Column"), "Column reference")), names);
                    }

                    break;
                case "SqlForeignKeyConstraint":
                    DefiningTable(element, tables, declared)?.ForeignKeys.Add(ReadForeignKey(element, names));
                    break;
                case "SqlDefaultConstraint":
                    DefiningTable(element, tables, declared)?.Update(
                        ColumnName(Single(References(element, "ForColumn"), "ForColumn reference")),
                        column => column with { HasDefault = true });
                    break;
                case "SqlCheckConstraint":
                    if (DefiningTable(element, tables, declared) is { } checkedTable)
                    {
                        foreach (var required in NotNullChecks.Columns(Property(element, "CheckExpressionScript") ?? string.Empty))
                        {
                            checkedTable.Update(required, column => column with { HasNotNullCheck = true });
                        }
                    }

                    break;
            }
        }

        return new(tables.ToDictionary(pair => pair.Key, pair => pair.Value.Build(), names), names);
    }

    private static SqlForeignKeySchema ReadForeignKey(XElement element, StringComparer names)
    {
        var columns = KeyColumns(References(element, "Columns"), names);
        var principalColumns = KeyColumns(References(element, "ForeignColumns"), names);
        if (columns.Count != principalColumns.Count)
        {
            throw new InvalidDataException("A foreign key in model.xml must name a referenced column for each dependent column.");
        }

        var principal = ObjectKey(Single(References(element, "ForeignTable"), "ForeignTable reference"));
        var action = IntProperty(element, "OnDeleteAction") switch
        {
            null or 0 => ReferentialAction.NoAction,
            1 => ReferentialAction.Cascade,
            2 => ReferentialAction.SetNull,
            3 => ReferentialAction.SetDefault,
            _ => throw new InvalidDataException("The DACPAC's model.xml has an unknown OnDeleteAction."),
        };
        return new SqlForeignKeySchema(columns, principal, principalColumns, action);
    }

    private static List<string> KeyColumns(IEnumerable<string> references, StringComparer names)
    {
        var columns = references.Select(ColumnName).ToList();
        if (columns.Count == 0 || (columns.Count > 1 && columns.Distinct(names).Count() != columns.Count))
        {
            throw new InvalidDataException("A key in model.xml must name at least one column and cannot repeat a column.");
        }

        return columns;
    }

    private static T Single<T>(IEnumerable<T> values, string description)
    {
        using var iterator = values.GetEnumerator();
        if (iterator.MoveNext())
        {
            var value = iterator.Current;
            if (!iterator.MoveNext())
            {
                return value;
            }
        }

        throw new InvalidDataException($"The DACPAC's model.xml must have exactly one {description} here.");
    }

    private static void AddUnique<T>(Dictionary<string, T> items, string name, T item)
    {
        if (!items.TryAdd(name, item))
        {
            throw new InvalidDataException($"The DACPAC's model.xml declares '{name}' more than once.");
        }
    }

    /// <summary>Splits a name such as <c>[dbo].[orders].[id]</c> into its parts, without their brackets.</summary>
    /// <exception cref="InvalidDataException">It is not a name of bracketed parts.</exception>
    internal static IReadOnlyList<string> ParseName(string name)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        var i = 0;

        if (name.Length == 0 || name[^1] == '.')
        {
            throw new InvalidDataException($"The name '{name}' has a missing part.");
        }

        while (i < name.Length)
        {
            if (name[i++] != '[')
            {
                throw new InvalidDataException($"The name '{name}' is not bracketed.");
            }

            while (true)
            {
                if (i >= name.Length)
                {
                    throw new InvalidDataException($"The name '{name}' has an unclosed part.");
                }

                if (name[i] == ']')
                {
                    if (i + 1 < name.Length && name[i + 1] == ']')
                    {
                        _ = part.Append(']');
                        i += 2;
                        continue;
                    }

                    i++;
                    break;
                }

                _ = part.Append(name[i++]);
            }

            if (part.Length == 0)
            {
                throw new InvalidDataException($"The name '{name}' has an empty part.");
            }

            parts.Add(part.ToString());
            _ = part.Clear();

            if (i < name.Length && name[i++] != '.')
            {
                throw new InvalidDataException($"The name '{name}' has parts not separated by '.'.");
            }
        }

        return parts;
    }

    private static TableBuilder ReadTable(XElement element, bool isView, StringComparer names, Dictionary<string, XElement> aliasTypes)
    {
        var table = new TableBuilder(ObjectKey(Name(element)), isView, names);

        foreach (var column in RelatedElements(element, "Columns"))
        {
            var name = ColumnName(Name(column));

            AddUnique(table.Columns, name, ElementType(column) switch
            {
                "SqlSimpleColumn" => new SqlColumnSchema(
                    name,
                    ReadType(column, aliasTypes),
                    IsNullable: BoolProperty(column, "IsNullable", defaultValue: true),
                    IsIdentity: BoolProperty(column, "IsIdentity"),
                    IsGeneratedAlways: Property(column, "GeneratedAlwaysType") is not (null or "0")),
                "SqlComputedColumn" => new SqlColumnSchema(name, Type: null, IsNullable: true),
                // The xml column that stands for a table's sparse columns.
                "SqlColumnSet" => new SqlColumnSchema(name, ReadType(column, aliasTypes), IsNullable: true),
                var other => throw new InvalidDataException(
                    $"The column {Name(column)} is a {other}, which this does not read."),
            });
        }

        return table;
    }

    private static SqlStoreType ReadType(XElement column, Dictionary<string, XElement> aliasTypes)
    {
        var specifier = Single(RelatedElements(column, "TypeSpecifier"), "TypeSpecifier element");

        static XElement TypeOf(XElement element) => Single(Relationship(element, "Type").Elements(s_dac + "References"), "Type reference");
        var reference = TypeOf(specifier);

        // An alias type has the facets, and the model gives the column the alias's nullability where it declares none.
        if (reference.Attribute("ExternalSource") is null && aliasTypes.TryGetValue(ObjectKey(Name(reference)), out var alias))
        {
            (specifier, reference) = (alias, TypeOf(alias));
        }

        var parts = ParseName(Name(reference));

        // Built-in CLR types are named in the sys schema: [sys].[hierarchyid], [sys].[sysname].
        var typeName = reference.Attribute("ExternalSource")?.Value == "BuiltIns" && parts is ["sys", var builtIn]
            ? builtIn
            : string.Join('.', parts);

        if (ElementType(specifier) == "SqlVectorTypeSpecifier")
        {
            return SqlStoreType.Create(typeName, IntProperty(specifier, "Dimension"), isMax: false, precision: null, scale: null);
        }

        // An omitted facet is serialized at its default: a declared datetime2(0) has no Scale property.
        return SqlStoreType.Create(
            typeName,
            IntProperty(specifier, "Length"),
            BoolProperty(specifier, "IsMax"),
            IntProperty(specifier, "Precision"),
            IntProperty(specifier, "Scale") ?? 0);
    }

    // The table that a constraint is on, or null when it is on something else, such as the table that a function returns,
    // which no context maps.
    private static TableBuilder? DefiningTable(XElement constraint, Dictionary<string, TableBuilder> tables, HashSet<string> declared)
    {
        var reference = Single(References(constraint, "DefiningTable"), "DefiningTable reference");
        var name = ObjectKey(reference);

        return tables.TryGetValue(name, out var table)
            ? table
            : declared.Contains(reference)
            ? null
            : throw new InvalidDataException($"The constraint {Name(constraint)} is defined on {name}, which the model does not declare.");
    }

    private static string ElementType(XElement element) => element.Attribute("Type")?.Value ?? string.Empty;

    private static string Name(XElement element) => element.Attribute("Name")?.Value ?? string.Empty;

    // Bracket separators so [a.b].[c] and [a].[b.c] have distinct keys in both the model and the report.
    internal static string NamePart(string part) => part.AsSpan().ContainsAny(s_separators)
        ? $"[{part.Replace("]", "]]", StringComparison.Ordinal)}]"
        : part;

    private static string ObjectKey(string name) => string.Join('.', ParseName(name).Select(NamePart));

    private static string ColumnName(string name) => ParseName(name)[^1];

    private static string? Property(XElement element, string name)
    {
        var property = element.Elements(s_dac + "Property").FirstOrDefault(p => p.Attribute("Name")?.Value == name);

        return property?.Attribute("Value")?.Value ?? property?.Element(s_dac + "Value")?.Value;
    }

    private static bool BoolProperty(XElement element, string name, bool defaultValue = false) =>
        DacpacParts.Flag(Property(element, name), name, defaultValue);

    private static int? IntProperty(XElement element, string name)
    {
        if (Property(element, name) is not { } value)
        {
            return null;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new InvalidDataException($"The {name} property must be a nonnegative integer.");
    }

    private static IEnumerable<XElement> Relationship(XElement element, string name)
    {
        return element.Elements(s_dac + "Relationship")
            .Where(relationship => relationship.Attribute("Name")?.Value == name)
            .Elements(s_dac + "Entry");
    }

    private static IEnumerable<XElement> RelatedElements(XElement element, string relationship)
    {
        return Relationship(element, relationship).Elements(s_dac + "Element");
    }

    private static IEnumerable<string> References(XElement element, string relationship)
    {
        return Relationship(element, relationship).Elements(s_dac + "References").Select(Name);
    }

    private sealed class TableBuilder(string name, bool isView, StringComparer names)
    {
        public string Name { get; } = name;

        public Dictionary<string, SqlColumnSchema> Columns { get; } = new(names);

        public List<string>? PrimaryKey { get; set; }

        public List<SqlForeignKeySchema> ForeignKeys { get; } = [];

        public void Update(string column, Func<SqlColumnSchema, SqlColumnSchema> update)
        {
            if (Columns.TryGetValue(column, out var existing))
            {
                Columns[column] = update(existing);
            }
        }

        public SqlTableSchema Build() => new(Name, isView, Columns, PrimaryKey, ForeignKeys);
    }
}
