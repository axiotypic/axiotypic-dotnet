// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>The tables and views that a SQL project declares, read from the <c>model.xml</c> in its DACPAC.</summary>
/// <remarks>
/// It reads the model as XML, which keeps the large DacFx package out of a test project. A column that it cannot read
/// is an error, and is never left out of the comparison.
/// </remarks>
internal sealed partial class SqlProjectSchema
{
    private static readonly XNamespace s_dac = "http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02";

    private SqlProjectSchema(IReadOnlyDictionary<string, SqlTableSchema> tables, StringComparer nameComparer)
    {
        Tables = tables;
        NameComparer = nameComparer;
    }

    /// <summary>The tables and views by <c>schema.name</c>.</summary>
    public IReadOnlyDictionary<string, SqlTableSchema> Tables { get; }

    /// <summary>How names compare in the project's collation.</summary>
    public StringComparer NameComparer { get; }

    /// <summary>Reads the model of a DACPAC, which is left open.</summary>
    /// <exception cref="InvalidDataException">There is no model, or it has something this cannot read.</exception>
    public static SqlProjectSchema Load(Stream dacpac)
    {
        using var archive = new ZipArchive(dacpac, ZipArchiveMode.Read, leaveOpen: true);
        var entry = archive.GetEntry("model.xml") ?? throw new InvalidDataException("The DACPAC has no model.xml.");
        using var stream = entry.Open();
        return Read(XDocument.Load(stream));
    }

    /// <summary>Reads a <c>model.xml</c>.</summary>
    /// <exception cref="InvalidDataException">It has something this cannot read.</exception>
    public static SqlProjectSchema Read(XDocument model)
    {
        var elements = (model.Root?.Element(s_dac + "Model")
            ?? throw new InvalidDataException("The DACPAC's model.xml has no Model element.")).Elements(s_dac + "Element").ToList();

        // A project's collation is case-insensitive unless the model says otherwise.
        var names = model.Root.Attribute("CollationCaseSensitive")?.Value is "True" ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var tables = new Dictionary<string, TableBuilder>(names);
        var aliasTypes = elements.Where(element => ElementType(element) is "SqlUserDefinedDataType").ToDictionary(element => ObjectKey(Name(element)), names);

        foreach (var element in elements)
        {
            var type = ElementType(element);

            // A file table's columns are fixed, and a context can map them as any others.
            if (type is "SqlTable" or "SqlFileTable" or "SqlView")
            {
                var table = ReadTable(element, isView: type == "SqlView", names, aliasTypes);
                tables.Add(table.Name, table);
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
                        keyed.PrimaryKey = [.. RelatedElements(element, "ColumnSpecifications")
                            .Select(specification => ColumnName(References(specification, "Column").Single()))];
                    }

                    break;
                case "SqlForeignKeyConstraint":
                    DefiningTable(element, tables, declared)?.ForeignKeys.Add(new(
                        [.. References(element, "Columns").Select(ColumnName)],
                        ObjectKey(References(element, "ForeignTable").Single()),
                        [.. References(element, "ForeignColumns").Select(ColumnName)],
                        Property(element, "OnDeleteAction") switch
                        {
                            "1" => ReferentialAction.Cascade,
                            "2" => ReferentialAction.SetNull,
                            "3" => ReferentialAction.SetDefault,
                            _ => ReferentialAction.NoAction,
                        }));
                    break;
                case "SqlDefaultConstraint":
                    DefiningTable(element, tables, declared)?.Update(
                        ColumnName(References(element, "ForColumn").Single()),
                        column => column with { HasDefault = true });
                    break;
                case "SqlCheckConstraint":
                    foreach (var required in NotNullCheckColumns(Property(element, "CheckExpressionScript") ?? string.Empty))
                    {
                        DefiningTable(element, tables, declared)?.Update(
                            required,
                            column => column with { HasNotNullCheck = true });
                    }

                    break;
            }
        }

        return new(tables.ToDictionary(pair => pair.Key, pair => pair.Value.Build(), names), names);
    }

    /// <summary>Splits a name such as <c>[dbo].[orders].[id]</c> into its parts, without their brackets.</summary>
    /// <exception cref="InvalidDataException">It is not a name of bracketed parts.</exception>
    internal static IReadOnlyList<string> ParseName(string name)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        var i = 0;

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

            table.Columns.Add(name, ElementType(column) switch
            {
                "SqlSimpleColumn" => new SqlColumnSchema(
                    name,
                    ReadType(column, aliasTypes),
                    IsNullable: Property(column, "IsNullable") != "False",
                    IsIdentity: Property(column, "IsIdentity") == "True",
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
        var specifier = RelatedElements(column, "TypeSpecifier").SingleOrDefault()
            ?? throw new InvalidDataException($"The column {Name(column)} has no type.");

        XElement TypeOf(XElement element) => Relationship(element, "Type").Elements(s_dac + "References").SingleOrDefault()
            ?? throw new InvalidDataException($"The column {Name(column)} has no type reference.");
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
            Property(specifier, "IsMax") == "True",
            IntProperty(specifier, "Precision"),
            IntProperty(specifier, "Scale") ?? 0);
    }

    // The table that a constraint is on, or null when it is on something else, such as the table that a function returns,
    // which no context maps.
    private static TableBuilder? DefiningTable(XElement constraint, Dictionary<string, TableBuilder> tables, HashSet<string> declared)
    {
        var reference = References(constraint, "DefiningTable").Single();
        var name = ObjectKey(reference);

        return tables.TryGetValue(name, out var table)
            ? table
            : declared.Contains(reference)
            ? null
            : throw new InvalidDataException($"The constraint {Name(constraint)} is defined on {name}, which the model does not declare.");
    }

    private static string ElementType(XElement element) => element.Attribute("Type")?.Value ?? string.Empty;

    private static string Name(XElement element) => element.Attribute("Name")?.Value ?? string.Empty;

    private static string ObjectKey(string name) => string.Join('.', ParseName(name).Take(2));

    private static string ColumnName(string name) => ParseName(name)[^1];

    private static string? Property(XElement element, string name)
    {
        var property = element.Elements(s_dac + "Property").FirstOrDefault(p => p.Attribute("Name")?.Value == name);

        return property?.Attribute("Value")?.Value ?? property?.Element(s_dac + "Value")?.Value;
    }

    private static int? IntProperty(XElement element, string name)
    {
        return Property(element, name) is { } value
            ? int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)
            : null;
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

    /// <summary>The columns in which a check rejects NULL: those with a NOT NULL test that every row must pass.</summary>
    /// <remarks>
    /// In <c>status is not null and status between 0 and 5</c>, the first test is false for NULL, so the whole check
    /// is. An OR could let NULL through, so what it joins requires nothing. A test within parentheses counts as one
    /// outside them does, and one within a CASE requires nothing. The AND of a BETWEEN also splits the text, but leaves
    /// parts that are not tests.
    /// </remarks>
    internal static IEnumerable<string> NotNullCheckColumns(string expression)
    {
        expression = StripEnclosingParentheses(expression.Trim());

        var conjuncts = new List<string>();
        var depth = 0;
        var start = 0;

        foreach (var token in Token().EnumerateMatches(expression))
        {
            var text = expression.AsSpan(token.Index, token.Length);

            if (text is "(" || IsKeyword(text, "case"))
            {
                depth++;
            }
            else if (text is ")" || IsKeyword(text, "end"))
            {
                depth--;
            }
            else if (depth == 0 && IsKeyword(text, "or"))
            {
                return [];
            }
            else if (depth == 0 && IsKeyword(text, "and"))
            {
                conjuncts.Add(expression[start..token.Index]);
                start = token.Index + token.Length;
            }
        }

        conjuncts.Add(expression[start..]);

        return conjuncts.Count > 1
            ? conjuncts.SelectMany(NotNullCheckColumns)
            : NotNullCheck().Match(expression) is { Success: true } match ? [Unquote(match.Groups["column"].Value)] : [];
    }

    private static string Unquote(string name) => name[0] switch
    {
        '[' => name[1..^1].Replace("]]", "]", StringComparison.Ordinal),
        '"' => name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal),
        _ => name,
    };

    private static bool IsKeyword(ReadOnlySpan<char> text, string keyword) => text.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    private static string StripEnclosingParentheses(string expression)
    {
        while (expression.Length > 1 && expression[0] == '(' && ClosingParenthesis(expression) == expression.Length - 1)
        {
            expression = expression[1..^1].Trim();
        }

        return expression;

        static int ClosingParenthesis(string expression)
        {
            var depth = 0;

            foreach (var token in Token().EnumerateMatches(expression))
            {
                depth += expression[token.Index] switch { '(' => 1, ')' => -1, _ => 0 };

                if (depth == 0)
                {
                    return token.Index;
                }
            }

            return -1;
        }
    }

    // A literal, a quoted name, a word or a parenthesis, so that nothing in a literal or a name is taken for another.
    [GeneratedRegex(@"'(?:[^']|'')*'|\[(?:[^\]]|\]\])*\]|""(?:[^""]|"""")*""|[\p{L}_@#$][\p{L}\p{N}_@#$]*|[()]", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    // The conjunct is the test, as `[col] IS NOT NULL` or `(col is not null)`.
    [GeneratedRegex(@"^\(*\s*(?:(?<column>\[(?:[^\]]|\]\])+\]|""(?:[^""]|"""")+"")\s*|(?<column>[^\[\]""'\s()]+)\s+)is\s+not\s+null\s*\)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotNullCheck();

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
