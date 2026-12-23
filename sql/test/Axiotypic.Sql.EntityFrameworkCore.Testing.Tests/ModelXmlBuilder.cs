// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing.Tests;

/// <summary>
/// Builds a DACPAC's <c>model.xml</c> as Microsoft.Build.Sql serializes it: constraints are top-level
/// elements, and a facet at its default value is omitted.
/// </summary>
internal sealed class ModelXmlBuilder
{
    private static readonly XNamespace s_dac = "http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02";

    private readonly List<XElement> _elements = [];
    private bool _caseSensitive = true;

    public ModelXmlBuilder CaseSensitive(bool value)
    {
        _caseSensitive = value;
        return this;
    }

    public ModelXmlBuilder Table(string name, params TestColumn[] columns) => WithColumns("SqlTable", name, columns);

    /// <summary>Adds a table created <c>as filetable</c>, whose columns SQL Server decides.</summary>
    public ModelXmlBuilder FileTable(string name, params TestColumn[] columns) => WithColumns("SqlFileTable", name, columns);

    /// <summary>Adds a function that returns a table variable. The constraints of that table name the function.</summary>
    public ModelXmlBuilder Function(string name, params TestColumn[] columns) => WithColumns("SqlMultiStatementTableValuedFunction", name, columns);

    public ModelXmlBuilder View(string name, params string[] columns)
    {
        _elements.Add(Element("SqlView", name,
            Property("QueryScript", "select 1"),
            Relationship("Columns", [.. columns.Select(column => Element("SqlComputedColumn", $"{name}.{column}"))])));

        return this;
    }

    /// <summary>Adds an alias type, whose facets are those of <paramref name="type"/>.</summary>
    public ModelXmlBuilder AliasType(string name, TestColumn type)
    {
        _elements.Add(Element("SqlUserDefinedDataType", name, [.. Facets(type), Relationship("Type", BuiltIn(type.Type))]));

        return this;
    }

    public ModelXmlBuilder PrimaryKey(string table, params string[] columns)
    {
        _elements.Add(Element("SqlPrimaryKeyConstraint", $"{table}_pk",
            Relationship("ColumnSpecifications", [.. columns.Select(column =>
                Element("SqlIndexedColumnSpecification", name: null, Relationship("Column", Reference($"{table}.{column}"))))]),
            Relationship("DefiningTable", Reference(table))));

        return this;
    }

    public ModelXmlBuilder ForeignKey(string table, string[] columns, string principal, string[] principalColumns, int? onDeleteAction = null)
    {
        _elements.Add(Element("SqlForeignKeyConstraint", $"{table}_fk_{string.Join('_', columns)}",
            onDeleteAction is { } action ? Property("OnDeleteAction", action.ToString(CultureInfo.InvariantCulture)) : null,
            Relationship("Columns", [.. columns.Select(column => Reference($"{table}.{column}"))]),
            Relationship("DefiningTable", Reference(table)),
            Relationship("ForeignColumns", [.. principalColumns.Select(column => Reference($"{principal}.{column}"))]),
            Relationship("ForeignTable", Reference(principal))));

        return this;
    }

    /// <summary>Adds a default constraint, unnamed as an inline default is.</summary>
    public ModelXmlBuilder Default(string table, string column)
    {
        _elements.Add(Element("SqlDefaultConstraint", name: null,
            ScriptProperty("DefaultExpressionScript", "0"),
            Relationship("DefiningTable", Reference(table)),
            Relationship("ForColumn", Reference($"{table}.{column}"))));

        return this;
    }

    public ModelXmlBuilder Check(string table, string expression)
    {
        _elements.Add(Element("SqlCheckConstraint", $"{table}_ck_{_elements.Count}",
            ScriptProperty("CheckExpressionScript", expression),
            Relationship("DefiningTable", Reference(table))));

        return this;
    }

    private ModelXmlBuilder WithColumns(string type, string name, TestColumn[] columns)
    {
        _elements.Add(Element(type, name,
            Relationship("Columns", [.. columns.Select(column => ColumnElement(name, column))]),
            Relationship("Schema", BuiltIn(name.Split('.')[0]))));

        return this;
    }

    public XDocument ToDocument()
    {
        return new XDocument(new XElement(s_dac + "DataSchemaModel",
            new XAttribute("FileFormatVersion", "1.2"),
            new XAttribute("SchemaVersion", "3.3"),
            new XAttribute("CollationCaseSensitive", _caseSensitive ? "True" : "False"),
            new XElement(s_dac + "Model", _elements)));
    }

    public SqlProjectSchema Read() => SqlProjectSchema.Read(ToDocument());

    /// <summary>Packages the model as a DACPAC, which is a zip archive holding <c>model.xml</c>.</summary>
    public MemoryStream ToDacpac()
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("model.xml").Open();
            ToDocument().Save(entry);
        }

        stream.Position = 0;

        return stream;
    }

    private static XElement Element(string type, string? name, params object?[] content)
    {
        var element = new XElement(s_dac + "Element", new XAttribute("Type", type));

        if (name is not null)
        {
            element.Add(new XAttribute("Name", Bracket(name)));
        }

        element.Add(content);

        return element;
    }

    private static XElement ColumnElement(string table, TestColumn column)
    {
        var name = $"{table}.{column.Name}";

        if (column.IsComputed)
        {
            return Element("SqlComputedColumn", name, ScriptProperty("ExpressionScript", "(1)"));
        }

        if (column.IsColumnSet)
        {
            return Element("SqlColumnSet", name,
                Relationship("TypeSpecifier", Element("SqlXmlTypeSpecifier", name: null, Relationship("Type", BuiltIn("xml")))));
        }

        var specifier = column.Dimension is { } dimension
            ? Element("SqlVectorTypeSpecifier", name: null,
                Property("Dimension", dimension.ToString(CultureInfo.InvariantCulture)),
                Relationship("Type", BuiltIn("vector")))
            : Element("SqlTypeSpecifier", name: null,
                [.. Facets(column), Relationship("Type", column.Type.Contains('.', StringComparison.Ordinal) && !column.Type.StartsWith("sys.", StringComparison.Ordinal) ? Reference(column.Type) : BuiltIn(column.Type))]);

        return Element("SqlSimpleColumn", name,
            column.IsNullable ? null : Property("IsNullable", "False"),
            column.IsIdentity ? Property("IsIdentity", "True") : null,
            column.IsGeneratedAlways ? Property("GeneratedAlwaysType", "1") : null,
            Relationship("TypeSpecifier", specifier));
    }

    private static IEnumerable<XElement?> Facets(TestColumn column) =>
    [
        column.Length is { } length ? Property("Length", length.ToString(CultureInfo.InvariantCulture)) : null,
        column.Scale is { } scale ? Property("Scale", scale.ToString(CultureInfo.InvariantCulture)) : null,
        column.Precision is { } precision ? Property("Precision", precision.ToString(CultureInfo.InvariantCulture)) : null,
        column.IsMax ? Property("IsMax", "True") : null,
    ];

    private static XElement Property(string name, string value)
    {
        return new XElement(s_dac + "Property", new XAttribute("Name", name), new XAttribute("Value", value));
    }

    private static XElement ScriptProperty(string name, string script)
    {
        return new XElement(s_dac + "Property", new XAttribute("Name", name), new XElement(s_dac + "Value", new XCData(script)));
    }

    private static XElement Relationship(string name, params XElement[] entries)
    {
        return new XElement(s_dac + "Relationship", new XAttribute("Name", name),
            entries.Select(entry => new XElement(s_dac + "Entry", entry)));
    }

    private static XElement Reference(string name)
    {
        return new XElement(s_dac + "References", new XAttribute("Name", Bracket(name)));
    }

    private static XElement BuiltIn(string name)
    {
        return new XElement(s_dac + "References", new XAttribute("ExternalSource", "BuiltIns"), new XAttribute("Name", Bracket(name)));
    }

    private static string Bracket(string name)
    {
        return string.Join('.', name.Split('.').Select(part => $"[{part.Replace("]", "]]", StringComparison.Ordinal)}]"));
    }
}

/// <summary>A column for <see cref="ModelXmlBuilder.Table"/>. Facets left null are omitted, as at their default.</summary>
internal sealed record TestColumn(string Name, string Type = "int")
{
    public int? Length { get; init; }

    public bool IsMax { get; init; }

    public int? Precision { get; init; }

    public int? Scale { get; init; }

    public int? Dimension { get; init; }

    public bool IsNullable { get; init; }

    public bool IsIdentity { get; init; }

    public bool IsGeneratedAlways { get; init; }

    public bool IsComputed { get; init; }

    public bool IsColumnSet { get; init; }
}
