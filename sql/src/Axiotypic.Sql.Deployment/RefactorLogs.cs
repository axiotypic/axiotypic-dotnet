// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>One operation of a refactor log. Its key is a GUID in upper case.</summary>
internal sealed record RefactorLogOperation(string Name, string Key, string ElementName, string ElementType, string? NewName, string? NewSchema);

/// <summary>
/// The refactor log check. A <c>.refactorlog</c> file makes a publish rename an object rather than create a new one
/// and leave or drop the old. Each way of getting it wrong is silent. A wrong root namespace builds into an empty
/// log. The build never reads a file that the project does not name. A publish discards an operation whose element
/// type or name matches nothing.
/// </summary>
internal static class RefactorLogs
{
    private const string DacNamespace = "http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02";
    private const string Rename = "Rename Refactor";
    private const string MoveSchema = "Move Schema";

    // The two operations that a publish applies, with the properties each needs.
    private static readonly Dictionary<string, string[]> s_requiredProperties = new(StringComparer.Ordinal)
    {
        [Rename] = ["ElementName", "ElementType", "NewName"],
        [MoveSchema] = ["ElementName", "ElementType", "NewSchema"],
    };

    // sqlpackage ignores a property it does not know, so anything else is refused.
    private static readonly string[] s_properties =
        ["ElementName", "ElementType", "ParentElementName", "ParentElementType", "NewName", "OriginalSchema", "NewSchema", "IsNewSchemaExternal"];

    // The catalog views that hold what is outside any schema, by the element types that a model gives it.
    private static readonly Dictionary<string, string> s_catalogs = new(StringComparer.Ordinal)
    {
        ["SqlSchema"] = "schemas",
        ["SqlRole"] = "database_principals",
        ["SqlApplicationRole"] = "database_principals",
        ["SqlUser"] = "database_principals",
        ["SqlFilegroup"] = "data_spaces",
        ["SqlPartitionScheme"] = "data_spaces",
        ["SqlPartitionFunction"] = "partition_functions",
    };

    private enum Shape
    {
        // A *.refactorlog file, whose root element declares the namespace.
        Source,

        // A DACPAC's refactor.xml, whose root has no namespace and whose operations each declare it.
        Built,
    }

    /// <summary>
    /// The <c>refactorLog</c> gate: whether each operation in the DACPAC that this database has not applied will
    /// rename what it says. An operation passes when the model has the element under its final name, or when the
    /// database has nothing under its old one. That is not enough for an element outside any schema, such as a role.
    /// A publish records its rename without making it, and creates nothing in its place.
    /// </summary>
    public static async Task<GateResult> GateAsync(Dacpac dacpac, SqlServerTarget target, CancellationToken cancellationToken)
    {
        const string Gate = "refactorLog";
        if (dacpac.RefactorLog is not { } log)
        {
            return GateResult.Pass(Gate);
        }

        List<RefactorLogOperation> operations;
        try
        {
            operations = Parse(log, Shape.Built);
        }
        catch (FormatException exception)
        {
            return GateResult.Refuse(Gate, $"The refactor log in {dacpac.FileName} {exception.Message}");
        }

        var doubtful = Resolve(operations, dacpac.NamedElements())
            .Where(item => !item.Resolved || ParseName(item.Operation.ElementName, "ElementName").Length is 1)
            .ToList();
        if (doubtful.Count is 0)
        {
            return GateResult.Pass(Gate);
        }

        var ineffective = new List<string>();
        var unsupported = new List<string>();
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var applied = await ReadAppliedKeysAsync(connection, cancellationToken).ConfigureAwait(false);
            foreach (var (operation, finalName, resolved) in doubtful.Where(item => !applied.Contains(Guid.Parse(item.Operation.Key))))
            {
                string? current = null;
                foreach (var name in NamesBefore(operations, operation, applied))
                {
                    current ??= await ExistsAsync(connection, operation.ElementType, name, cancellationToken).ConfigureAwait(false) ? SqlModelName.Format(name) : null;
                }

                if (current is null)
                {
                    continue;
                }

                if (!resolved)
                {
                    ineffective.Add($"{operation.Name} of {operation.ElementType} {operation.ElementName} (key {operation.Key}): the model has no {operation.ElementType} called {finalName}");
                }
                else if (s_catalogs.ContainsKey(operation.ElementType) &&
                    !await ExistsAsync(connection, operation.ElementType, ParseName(finalName, "NewName"), cancellationToken).ConfigureAwait(false))
                {
                    unsupported.Add($"{operation.ElementType} {current} to {finalName} (key {operation.Key})");
                }
            }
        }

        var problems = new List<string>();
        if (ineffective.Count > 0)
        {
            problems.Add(
                $"The refactor log records changes that a publish would silently ignore, so each object would be created again beside the old one or dropped: {string.Join("; ", ineffective)}. " +
                "Correct each operation's element type and name. Delete an operation whose element the model no longer has.");
        }

        if (unsupported.Count > 0)
        {
            problems.Add(
                $"The refactor log renames what is outside any schema, which a publish records as done without renaming or creating anything: {string.Join("; ", unsupported)}. " +
                "Rename each in the database first, or delete its operation so that the publish creates the new one beside the old.");
        }

        return problems.Count is 0 ? GateResult.Pass(Gate) : GateResult.Refuse(Gate, string.Join(" ", problems));
    }

    // The keys of the operations that the database has applied.
    private static async Task<HashSet<Guid>> ReadAppliedKeysAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            if object_id(N'dbo.__RefactorLog', N'U') is not null
                exec sp_executesql N'select OperationKey from dbo.__RefactorLog;';
            """;
        var keys = new HashSet<Guid>();
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                _ = keys.Add(reader.GetGuid(0));
            }
        }

        return keys;
    }

    // Whether the database has an element of this name. One whose kind cannot be looked up by name counts as present, so
    // that its operation is refused.
    private static async Task<bool> ExistsAsync(SqlConnection connection, string elementType, string[] name, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            select case
                when @count = 1 and @catalog = 'schemas' and schema_id(@name) is null then 0
                when @count = 1 and @catalog = 'database_principals' and database_principal_id(@name) is null then 0
                when @count = 1 and @catalog = 'data_spaces' and not exists (select 1 from sys.data_spaces where name = @name) then 0
                when @count = 1 and @catalog = 'partition_functions' and not exists (select 1 from sys.partition_functions where name = @name) then 0
                when @count = 2 and object_id(@full) is null and type_id(@full) is null then 0
                when @count = 3 and col_length(@parent, @name) is null
                    and not exists (select 1 from sys.indexes where object_id = object_id(@parent) and name = @name) then 0
                else 1 end;
            """;
        _ = command.Parameters.Add("@count", SqlDbType.Int).Value = name.Length;
        _ = command.Parameters.Add("@catalog", SqlDbType.VarChar, 128).Value = s_catalogs.GetValueOrDefault(elementType, "");
        _ = command.Parameters.Add("@name", SqlDbType.NVarChar, 128).Value = name[^1];
        _ = command.Parameters.Add("@full", SqlDbType.NVarChar, 800).Value = SqlModelName.Format(name);
        _ = command.Parameters.Add("@parent", SqlDbType.NVarChar, 800).Value = SqlModelName.Format(name.SkipLast(1));
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is 1;
    }

    // The names that the database can have the operation's element under: the operation's own, and each it had before an
    // earlier operation that the database has not applied either.
    private static List<string[]> NamesBefore(List<RefactorLogOperation> operations, RefactorLogOperation operation, HashSet<Guid> applied)
    {
        var name = ParseName(operation.ElementName, "ElementName");
        List<string[]> names = [name];
        foreach (var earlier in Enumerable.Reverse(operations.TakeWhile(other => other != operation)).Where(other => !applied.Contains(Guid.Parse(other.Key))))
        {
            var after = NameAfter(earlier);
            if (IsWithin(name, after))
            {
                name = [.. ParseName(earlier.ElementName, "ElementName"), .. name.Skip(after.Length)];
                names.Add(name);
            }
        }

        return names;
    }

    // Whether a name is the element's own or that of something in it.
    private static bool IsWithin(string[] name, string[] element) => name.AsSpan().StartsWith(element);

    /// <summary>
    /// The name that each table has in the <paramref name="previous"/> release, by its name in
    /// <paramref name="candidate"/>. As a publish does, this applies in order each operation that the previous release
    /// does not record, and passes over one whose table is not there. So a name that one table gave up and another took
    /// leads to the right one.
    /// </summary>
    public static IReadOnlyDictionary<string, string> PreviousTableNames(Dacpac previous, Dacpac candidate)
    {
        var names = previous.NamedElements().Where(element => element.Type is "SqlTable").ToDictionary(element => element.Name, element => element.Name, StringComparer.Ordinal);
        if (candidate.RefactorLog is not { } log)
        {
            return names;
        }

        var applied = RecordedKeys(previous);
        foreach (var operation in Parse(log, Shape.Built).Where(operation => operation.ElementType is "SqlTable" && !applied.Contains(Guid.Parse(operation.Key))))
        {
            if (names.Remove(SqlModelName.Format(ParseName(operation.ElementName, "ElementName")), out var name))
            {
                names[SqlModelName.Format(NameAfter(operation))] = name;
            }
        }

        return names;
    }

    // The keys alone, because an earlier release cannot be corrected for anything else that its log gets wrong.
    private static HashSet<Guid> RecordedKeys(Dacpac dacpac) =>
        dacpac.RefactorLog is not { } log ? []
        : [.. XDocument.Parse(log).Root!.Elements()
            .Select(operation => Guid.TryParse((string?)operation.Attribute("Key"), out var key) ? key : Guid.Empty)];

    /// <summary>
    /// How a project's refactor log is wired into it, whether it parses, and whether it reached
    /// <paramref name="dacpac"/> intact when one is given.
    /// </summary>
    public static void CheckProject(string projectFile, Dacpac? dacpac, List<SqlProjectProblem> problems)
    {
        var projectDirectory = Path.GetDirectoryName(projectFile)!;
        var files = FindFiles(projectDirectory);
        var project = Path.GetFileName(projectFile);
        if (MsBuildProject.ReadItems(projectFile, "RefactorLog") is not { } includes)
        {
            problems.Add(new SqlProjectProblem(project, "is not well-formed XML."));
            return;
        }

        // A build takes one refactor log, and a log keeps its whole history, so there is never a need for two.
        if (files.Count > 1)
        {
            problems.Add(new SqlProjectProblem(project, $"has {files.Count} *.refactorlog files ({string.Join(", ", files)}). A project has one, which keeps every operation."));
        }

        if (includes.Count > 1)
        {
            problems.Add(new SqlProjectProblem(project, $"declares {includes.Count} <RefactorLog> items ({string.Join(", ", includes)}). A build reads only one."));
        }

        foreach (var file in files.Where(file => !includes.Contains(file, StringComparer.OrdinalIgnoreCase)))
        {
            problems.Add(new SqlProjectProblem(file, $"is not in {project}, so the build ignores it and each rename in it creates a new object. Add <RefactorLog Include=\"{file}\" />."));
        }

        foreach (var include in includes.Where(include => !files.Contains(include, StringComparer.OrdinalIgnoreCase)))
        {
            problems.Add(new SqlProjectProblem(include, $"is a <RefactorLog> item in {project}, but there is no such file."));
        }

        List<RefactorLogOperation>? committed = null;
        foreach (var file in files)
        {
            try
            {
                committed = Parse(File.ReadAllText(Path.Combine(projectDirectory, file)), Shape.Source);
            }
            catch (FormatException exception)
            {
                problems.Add(new SqlProjectProblem(file, exception.Message));
                return;
            }
        }

        if (dacpac is null || files.Count > 1)
        {
            return;
        }

        List<RefactorLogOperation> built;
        try
        {
            built = dacpac.RefactorLog is { } log ? Parse(log, Shape.Built) : [];
        }
        catch (FormatException exception)
        {
            problems.Add(new SqlProjectProblem(dacpac.FileName, $"has a refactor log that {exception.Message}"));
            return;
        }

        var committedKeys = string.Join(", ", (committed ?? []).Select(operation => operation.Key));
        var builtKeys = string.Join(", ", built.Select(operation => operation.Key));
        if (!string.Equals(committedKeys, builtKeys, StringComparison.Ordinal))
        {
            problems.Add(new SqlProjectProblem(dacpac.FileName, $"records the refactor operations [{builtKeys}], but the project's file records [{committedKeys}]. Build the project again."));
            return;
        }

        foreach (var (operation, now) in built.Select(Describe).Zip((committed ?? []).Select(Describe)).Where(pair => pair.First != pair.Second))
        {
            problems.Add(new SqlProjectProblem(dacpac.FileName, $"records {operation}, but the project's file has {now}. Build the project again."));
        }
    }

    // What an operation does, whichever way its names are written.
    private static string Describe(RefactorLogOperation operation) =>
        $"{operation.Name} {operation.Key} of {operation.ElementType} {SqlModelName.Format(ParseName(operation.ElementName, "ElementName"))} to {SqlModelName.Format(NameAfter(operation))}";

    // The *.refactorlog files beneath a project directory, project-relative, outside its build output.
    private static List<string> FindFiles(string projectDirectory)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0 };
        return
        [
            .. Directory.EnumerateFiles(projectDirectory, "*.refactorlog", options)
                .Select(path => Path.GetRelativePath(projectDirectory, path).Replace('\\', '/'))
                .Where(path => !path.Split('/').SkipLast(1).Any(segment => segment.Equals("bin", StringComparison.OrdinalIgnoreCase) || segment.Equals("obj", StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// The operations a refactor log records, in order. Anything that sqlpackage would accept without applying fails
    /// with a <see cref="FormatException"/>, whose message completes a sentence that starts with the file's name.
    /// </summary>
    private static List<RefactorLogOperation> Parse(string xml, Shape shape)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml);
        }
        catch (XmlException exception)
        {
            throw new FormatException($"is not well-formed XML: {exception.Message}", exception);
        }

        var root = document.Root!;
        if (root.Name.LocalName != "Operations")
        {
            throw new FormatException($"has <{root.Name.LocalName}> as its root element, not <Operations>.");
        }

        if (shape is Shape.Source && root.Name.NamespaceName != DacNamespace)
        {
            var declared = root.Name.NamespaceName.Length > 0 ? $"'{root.Name.NamespaceName}'" : "no namespace";
            throw new FormatException(
                $"declares {declared} on its root <Operations> element rather than '{DacNamespace}'. The build turns this into an " +
                "empty log without a warning, and each rename in it creates a new object.");
        }

        var operations = new List<RefactorLogOperation>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        foreach (var node in root.Elements())
        {
            position++;
            if (node.Name.LocalName != "Operation" || node.Name.NamespaceName != DacNamespace)
            {
                throw new FormatException($"child {position} of <Operations> is <{node.Name.LocalName}>; only <Operation> elements are recognized.");
            }

            var name = (string?)node.Attribute("Name");
            if (string.IsNullOrEmpty(name))
            {
                throw new FormatException($"operation {position} has no Name attribute, so nothing decides what it does.");
            }

            if (!s_requiredProperties.TryGetValue(name, out var required))
            {
                throw new FormatException(
                    $"operation {position} has Name='{name}'. A publish applies only '{Rename}' and '{MoveSchema}'.");
            }

            var key = (string?)node.Attribute("Key");
            if (!Guid.TryParse(key, out var parsedKey))
            {
                throw new FormatException($"operation {position} ({name}) has Key='{key}', which is not a GUID. The database records each key it has applied.");
            }

            key = parsedKey.ToString("D").ToUpperInvariant();
            if (!keys.Add(key))
            {
                throw new FormatException($"operation {position} ({name}) repeats Key {key}. Once one is applied, the other never is.");
            }

            var properties = ReadProperties(node, position, name);
            if (required.FirstOrDefault(property => !properties.ContainsKey(property)) is { } missing)
            {
                throw new FormatException($"operation {position} ({name}) is missing the {missing} property, which a publish needs.");
            }

            var elementName = properties["ElementName"];
            var elementParts = ParseName(elementName, $"operation {position} ({name}) has ElementName");

            // OriginalSchema repeats ElementName's own schema, so a difference is an editing slip.
            if (properties.TryGetValue("OriginalSchema", out var originalSchema))
            {
                var original = ParseSingleName(originalSchema, $"operation {position} ({name}) has OriginalSchema");
                if (elementParts[0] != original)
                {
                    throw new FormatException($"operation {position} ({name}) has OriginalSchema '{original}' but an ElementName in schema '{elementParts[0]}'.");
                }
            }

            if (properties.TryGetValue("IsNewSchemaExternal", out var external) && !bool.TryParse(external, out _))
            {
                throw new FormatException($"operation {position} ({name}) has IsNewSchemaExternal='{external}', which is not True or False.");
            }

            // Replaying the operation needs the name it gives, so it must be one identifier.
            var newName = properties.GetValueOrDefault("NewName");
            var newSchema = properties.GetValueOrDefault("NewSchema");
            _ = name is Rename
                ? ParseSingleName(newName!, $"operation {position} ({name}) has NewName")
                : ParseSingleName(newSchema!, $"operation {position} ({name}) has NewSchema");

            operations.Add(new RefactorLogOperation(name, key, elementName, properties["ElementType"], newName, newSchema));
        }

        return operations;
    }

    private static Dictionary<string, string> ReadProperties(XElement operation, int position, string name)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        var propertyPosition = 0;
        foreach (var child in operation.Elements())
        {
            propertyPosition++;
            if (child.Name.LocalName != "Property" || child.Name.NamespaceName != DacNamespace)
            {
                throw new FormatException($"operation {position} ({name}) contains <{child.Name.LocalName}>; only <Property> elements are recognized.");
            }

            var propertyName = (string?)child.Attribute("Name");
            if (propertyName is null || !s_properties.Contains(propertyName, StringComparer.Ordinal))
            {
                throw new FormatException(
                    $"operation {position} ({name}) declares property {propertyPosition} as Name='{propertyName}', which is not one of {string.Join(", ", s_properties)}. " +
                    "A publish ignores a property it does not know.");
            }

            if (properties.ContainsKey(propertyName))
            {
                throw new FormatException($"operation {position} ({name}) declares {propertyName} twice.");
            }

            var value = (string?)child.Attribute("Value");
            if (string.IsNullOrEmpty(value))
            {
                throw new FormatException($"operation {position} ({name}) declares {propertyName} with no Value.");
            }

            properties[propertyName] = value;
        }

        return properties;
    }

    /// <summary>
    /// For each operation, the name its element has once every later one has been applied, and whether the model has
    /// an element of its type by that name. An operation names its element as it was at the time, while the model is
    /// what is left after all of them. So each is carried through any later operation on the element or its parent.
    /// </summary>
    private static IEnumerable<(RefactorLogOperation Operation, string FinalName, bool Resolved)> Resolve(
        List<RefactorLogOperation> operations, HashSet<(string Type, string Name)> elements)
    {
        for (var index = 0; index < operations.Count; index++)
        {
            var parts = NameAfter(operations[index]);
            foreach (var later in operations.Skip(index + 1))
            {
                var before = ParseName(later.ElementName, "ElementName");
                if (IsWithin(parts, before))
                {
                    NameAfter(later).CopyTo(parts, 0);
                }
            }

            var finalName = SqlModelName.Format(parts);
            yield return (operations[index], finalName, elements.Contains((operations[index].ElementType, finalName)));
        }
    }

    // The operation's element name once the operation has been applied.
    private static string[] NameAfter(RefactorLogOperation operation)
    {
        var parts = ParseName(operation.ElementName, "ElementName");
        if (operation.Name is Rename)
        {
            parts[^1] = ParseSingleName(operation.NewName!, "NewName");
        }
        else
        {
            parts[0] = ParseSingleName(operation.NewSchema!, "NewSchema");
        }

        return parts;
    }

    /// <summary>
    /// The parts of a SQL element name. Brackets are optional per part, since a hand-authored
    /// NewName is routinely written bare; inside brackets <c>]]</c> is a literal <c>]</c>.
    /// </summary>
    private static string[] ParseName(string name, string description) => SqlModelName.SplitStrictParts(name, description);

    private static string ParseSingleName(string name, string description)
    {
        var parts = ParseName(name, description);
        return parts.Length is 1 ? parts[0] : throw new FormatException($"{description} '{name}', a multi-part name where a single identifier is expected.");
    }
}
