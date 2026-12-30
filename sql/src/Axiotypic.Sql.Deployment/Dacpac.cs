// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace Axiotypic.Sql.Deployment;

/// <summary>A column of a table in a model.</summary>
internal sealed record DacpacColumn(string Name, bool Nullable, bool Generated);

/// <summary>The parts of a DACPAC that the gates read: its metadata, its model and its deployment scripts.</summary>
internal sealed class Dacpac
{
    private readonly XDocument _model;
    private readonly Lazy<StepDeclarations> _preSteps;
    private readonly Lazy<StepDeclarations> _postSteps;

    private Dacpac(string path, string sha256, string? version, XDocument model, string preDeployment, string postDeployment, string? refactorLog)
    {
        Path = path;
        Sha256 = sha256;
        Version = version;
        _model = model;
        PreDeployment = preDeployment;
        PostDeployment = postDeployment;
        RefactorLog = refactorLog;
        // The report, publish and journal checks share the declarations, never the parser's syntax trees.
        _preSteps = new(() => OnceOnlySteps.Analyze(PreDeployment, $"{FileName}'s predeploy.sql"));
        _postSteps = new(() => OnceOnlySteps.Analyze(PostDeployment, $"{FileName}'s postdeploy.sql"));
    }

    public string Path { get; }

    public string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>The file's SHA-256, in lower-case hex.</summary>
    public string Sha256 { get; }

    public string? Version { get; }

    public string PreDeployment { get; }

    public string PostDeployment { get; }

    public StepDeclarations PreSteps => _preSteps.Value;

    public StepDeclarations PostSteps => _postSteps.Value;

    /// <summary>The refactor log the build put in the DACPAC, or <see langword="null"/>.</summary>
    public string? RefactorLog { get; }

    public DacpacSummary Summary => new(FileName, Sha256, Version);

    private XNamespace Namespace => _model.Root!.Name.Namespace;

    /// <summary>
    /// Opens a DACPAC. Given a directory, it writes there the bytes that it read, and <see cref="Path"/> is that copy. So
    /// whatever later happens to the original, sqlpackage reads the file that <see cref="Sha256"/> identifies.
    /// </summary>
    public static async Task<Dacpac> OpenAsync(string path, CancellationToken cancellationToken, string? copyTo = null)
    {
        if (!File.Exists(path))
        {
            throw new SqlDeploymentException($"No DACPAC at {path}.");
        }

        if (copyTo is { })
        {
            var snapshot = System.IO.Path.Combine(Directory.CreateDirectory(copyTo).FullName, System.IO.Path.GetFileName(path));
            var source = File.OpenRead(path);
            await using (source.ConfigureAwait(false))
            {
                var destination = File.Create(snapshot);
                await using (destination.ConfigureAwait(false))
                {
                    await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                }
            }

            path = snapshot;
        }

        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
        {
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
            return Read(path, stream, hash);
        }
    }

    // A release checks the hash against its manifest before reading any part of the archive.
    internal static Dacpac Read(string path, Stream stream, string sha256)
    {
        stream.Position = 0;
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var metadata = DacpacParts.ReadXml(archive, "DacMetadata.xml");
            var version = metadata.Root?.Elements().FirstOrDefault(element => element.Name.LocalName == "Version")?.Value;

            return new Dacpac(
                path,
                sha256,
                version,
                DacpacParts.ReadXml(archive, "model.xml"),
                ReadEntry(archive, "predeploy.sql") ?? "",
                ReadEntry(archive, "postdeploy.sql") ?? "",
                ReadEntry(archive, "refactor.xml"));
        }
        catch (InvalidDataException exception)
        {
            throw new SqlDeploymentException($"{path} is not a DACPAC: {exception.Message}", exception);
        }
    }

    /// <summary>Whether the model declares a SQLCMD variable. sqlpackage refuses a <c>/v:</c> for one it does not.</summary>
    public bool DeclaresSqlCmdVariable(string name) =>
        _model.Root!.Descendants(Namespace + "CustomData")
            .Where(data => (string?)data.Attribute("Category") == "SqlCmdVariables")
            .SelectMany(data => data.Elements(Namespace + "Metadata"))
            .Any(metadata => (string?)metadata.Attribute("Name") == name);

    public string Collation() =>
        Elements("SqlDatabaseOptions").Select(element => Property(element, "Collation")).FirstOrDefault()
        ?? throw new SqlDeploymentException($"{Path} declares no database collation.");

    /// <summary>
    /// The model's alias types, as <c>[schema].[name]</c>, each with the type it stands for. A name compares
    /// without case, as the types of a project with a case-insensitive collation do.
    /// </summary>
    public IReadOnlyDictionary<string, SqlColumnType> AliasTypes() =>
        Elements("SqlUserDefinedDataType")
            .Select(element => (Element: element, Name: (string?)element.Attribute("Name"), Type: References(element, "Type").FirstOrDefault()))
            .Where(alias => alias.Name is { } && alias.Type is { })
            .DistinctBy(alias => alias.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                alias => alias.Name!,
                alias => SqlColumnType.FromFacets(
                    SqlModelName.SplitParts(alias.Type!)[^1],
                    Property(alias.Element, "IsMax") == "True" ? SqlColumnType.Max : Number(alias.Element, "Length"),
                    Number(alias.Element, "Precision"),
                    // The model writes no scale of 0, nor one that the project leaves out. A publish creates both with 0.
                    Number(alias.Element, "Scale") ?? 0),
                StringComparer.OrdinalIgnoreCase);

    /// <summary>Every element with a name, by its type and name.</summary>
    public HashSet<(string Type, string Name)> NamedElements() =>
        _model.Root!.Descendants(Namespace + "Element")
            .Where(element => element.Attribute("Type") is { } && element.Attribute("Name") is { })
            .Select(element => ((string)element.Attribute("Type")!, (string)element.Attribute("Name")!))
            .ToHashSet();

    /// <summary>
    /// The columns of a table named as <c>[schema].[table]</c>, or <see langword="null"/> when the model has none
    /// of that name.
    /// </summary>
    public IReadOnlyList<DacpacColumn>? Columns(string table) =>
        Elements("SqlTable").FirstOrDefault(element => (string?)element.Attribute("Name") == table) is not { } found
            ? null
            : [.. found.Elements(Namespace + "Relationship")
                .Where(relationship => (string?)relationship.Attribute("Name") == "Columns")
                .SelectMany(relationship => relationship.Elements(Namespace + "Entry").Elements(Namespace + "Element"))
                .Select(ReadColumn)];

    private DacpacColumn ReadColumn(XElement column)
    {
        var name = SqlModelName.SplitParts((string?)column.Attribute("Name") ?? "")[^1];
        try
        {
            var nullable = DacpacParts.Flag(Property(column, "IsNullable"), "IsNullable", defaultValue: true);
            var generated = DacpacParts.Flag(Property(column, "IsIdentity"), "IsIdentity")
                || (string?)column.Attribute("Type") == "SqlComputedColumn"
                || Property(column, "GeneratedAlwaysType") is not (null or "0")
                || References(column, "TypeSpecifier").Any(type =>
                    type.Equals("[timestamp]", StringComparison.OrdinalIgnoreCase) || type.Equals("[rowversion]", StringComparison.OrdinalIgnoreCase));
            return new DacpacColumn(name, nullable, generated);
        }
        catch (InvalidDataException exception)
        {
            throw new SqlDeploymentException($"Invalid column {name} in {FileName}. {exception.Message}", exception);
        }
    }

    /// <summary>Whether the model declares a default for a column named as <c>[schema].[table].[column]</c>.</summary>
    public bool HasDefault(string column) =>
        Elements("SqlDefaultConstraint").Any(element => References(element, "ForColumn").Contains(column, StringComparer.Ordinal));

    /// <summary>
    /// The table or view that each named constraint and index belongs to. The key is the name and type that a
    /// deploy report gives it.
    /// </summary>
    public Dictionary<(string Name, string Type), string> TableBoundObjects()
    {
        var owners = new Dictionary<(string, string), string>();
        foreach (var element in _model.Root!.Descendants(Namespace + "Element"))
        {
            if ((string?)element.Attribute("Name") is { } name &&
                References(element, "DefiningTable").Concat(References(element, "IndexedObject")).FirstOrDefault() is { } table)
            {
                owners[(name, (string?)element.Attribute("Type") ?? "")] = table;
            }
        }

        return owners;
    }

    /// <summary>Every CHECK constraint's expression, with the table it is on.</summary>
    public IEnumerable<(string Table, string Expression)> CheckExpressions() =>
        Elements("SqlCheckConstraint")
            .Select(element => (
                Table: References(element, "DefiningTable").FirstOrDefault(),
                Expression: element.Elements(Namespace + "Property")
                    .Where(property => (string?)property.Attribute("Name") == "CheckExpressionScript")
                    .Select(property => property.Element(Namespace + "Value")?.Value)
                    .FirstOrDefault()))
            .Where(check => check.Table is { } && check.Expression is { })
            .Select(check => (check.Table!, check.Expression!));

    /// <summary>
    /// Every named CHECK and foreign key constraint with its definition as the model writes it. Two models define
    /// a constraint alike when the texts are equal.
    /// </summary>
    public Dictionary<(string Name, string Type), string> ConstraintDefinitions() =>
        _model.Root!.Descendants(Namespace + "Element")
            .Where(element => (string?)element.Attribute("Type") is "SqlCheckConstraint" or "SqlForeignKeyConstraint" && element.Attribute("Name") is { })
            .ToDictionary(
                element => ((string)element.Attribute("Name")!, (string)element.Attribute("Type")!),
                element => string.Concat(element.Elements()
                    .Where(child => child.Name.LocalName is "Property" or "Relationship")
                    .Select(child => child.ToString(SaveOptions.DisableFormatting))));

    private IEnumerable<XElement> Elements(string type) =>
        _model.Root!.Descendants(Namespace + "Element").Where(element => (string?)element.Attribute("Type") == type);

    private string? Property(XElement element, string name) =>
        element.Elements(Namespace + "Property")
            .Where(property => (string?)property.Attribute("Name") == name)
            .Select(property => (string?)property.Attribute("Value") ?? property.Element(Namespace + "Value")?.Value)
            .FirstOrDefault();

    private int? Number(XElement element, string property) =>
        int.TryParse(Property(element, property), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private IEnumerable<string> References(XElement element, string relationship) =>
        element.Elements(Namespace + "Relationship")
            .Where(candidate => (string?)candidate.Attribute("Name") == relationship)
            .SelectMany(candidate => candidate.Descendants(Namespace + "References"))
            .Select(reference => (string?)reference.Attribute("Name"))
            .OfType<string>();

    // StreamReader takes off a byte-order mark, which the XML parser would otherwise read as text.
    private static string? ReadEntry(ZipArchive archive, string name)
    {
        using var stream = DacpacParts.Open(archive, name);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
