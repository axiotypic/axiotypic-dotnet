// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Everything a deployment takes from the project rather than from one request: names, profiles, formats and how
/// to run sqlpackage. The defaults suit a new project.
/// </summary>
public sealed record SqlDeploymentSettings
{
    /// <summary>The journals a database keeps of its releases and once-only steps.</summary>
    public JournalSettings Journal { get; init; } = new();

    /// <summary>
    /// The environments that may be deployed to, by name, with each one's profiles. When it is empty, any
    /// environment name is accepted and uses the built-in profiles.
    /// </summary>
    public IReadOnlyDictionary<string, EnvironmentSettings> Environments { get; init; } =
        new Dictionary<string, EnvironmentSettings>(StringComparer.Ordinal);

    /// <summary>The release bundles that may be published.</summary>
    public BundleSettings Bundle { get; init; } = new();

    /// <summary>Once-only steps and column retirements.</summary>
    public StepSettings Steps { get; init; } = new();

    /// <summary>How to run sqlpackage.</summary>
    public SqlPackageSettings SqlPackage { get; init; } = new();

    /// <summary>The upgrade check and its throwaway databases.</summary>
    public UpgradeCheckSettings UpgradeCheck { get; init; } = new();

    /// <summary>
    /// Reads settings from a JSON file with camel-case member names. A member left out keeps its default, and an
    /// unknown or repeated one fails. Relative paths in the file are taken from the file's directory.
    /// </summary>
    /// <param name="path">The settings file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="SqlDeploymentException">The file is missing or is not valid settings.</exception>
    public static async Task<SqlDeploymentSettings> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new SqlDeploymentException($"No settings file at {full}.");
        }

        SqlDeploymentSettings settings;
        try
        {
            settings = JsonSerializer.Deserialize(
                await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false), SettingsJsonContext.Default.SqlDeploymentSettings)
                ?? throw new SqlDeploymentException($"{full} is null, not settings.");
        }
        catch (JsonException exception)
        {
            throw new SqlDeploymentException($"{full} is not valid settings: {exception.Message}", exception);
        }

        var directory = Path.GetDirectoryName(full)!;
        // A null member is refused as the file is read, but a null value in a dictionary is not.
        settings.RequireEnvironments();
        settings = settings with
        {
            Environments = settings.Environments.ToDictionary(
                pair => pair.Key,
                pair => pair.Value with { PublishProfile = Rooted(pair.Value.PublishProfile), ReportProfile = Rooted(pair.Value.ReportProfile) },
                StringComparer.Ordinal),
            SqlPackage = settings.SqlPackage with
            {
                // A name alone is looked up on the path.
                FileName = Path.GetFileName(settings.SqlPackage.FileName) == settings.SqlPackage.FileName ? settings.SqlPackage.FileName : Rooted(settings.SqlPackage.FileName)!,
                WorkingDirectory = Rooted(settings.SqlPackage.WorkingDirectory),
            },
        };
        settings.Validate();
        return settings;

        string? Rooted(string? relative) => relative is null ? null : Path.GetFullPath(relative, directory);
    }

    internal void Validate()
    {
        Journal.Validate();
        Bundle.Validate();
        Steps.Validate();
        SqlPackage.Validate();
        UpgradeCheck.Validate();
        RequireEnvironments();
    }

    private void RequireEnvironments()
    {
        foreach (var (name, environment) in Environments)
        {
            Require(!string.IsNullOrWhiteSpace(name), "an environment has no name.");
            Require(environment is { }, $"the environment '{name}' is null. Write {{}} for one that keeps every default.");
        }
    }

    internal static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new SqlDeploymentException($"Invalid settings: {message}");
        }
    }
}

/// <summary>
/// Where a database keeps its two journals: one row for each release published to it, and one for each once-only
/// step it has run. The SQL project declares both tables.
/// </summary>
public sealed partial record JournalSettings
{
    /// <summary>The schema that holds both tables.</summary>
    public string Schema { get; init; } = "deploy";

    /// <summary>The table with a row for each release applied.</summary>
    public string ReleaseTable { get; init; } = "applied_schema";

    /// <summary>The table with a row for each once-only step applied.</summary>
    public string StepTable { get; init; } = "applied_step";

    /// <summary>
    /// The repository that a release row naming none came from. When it is <see langword="null"/>, such a row
    /// counts as the publishing repository's own.
    /// </summary>
    public string? RepositoryForUnnamedRows { get; init; }

    // Bracketed, as a model names them, because a name can be a reserved word.
    internal string Releases => $"[{Schema}].[{ReleaseTable}]";

    internal string Steps => $"[{Schema}].[{StepTable}]";

    /// <summary>
    /// The SQL files that declare the journal, for a SQL project to compile: the schema and its two tables, keyed
    /// by a file name for each.
    /// </summary>
    /// <exception cref="SqlDeploymentException">A name is not a regular identifier.</exception>
    public IReadOnlyDictionary<string, string> CreateModelScripts()
    {
        Validate();
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [$"{Schema}.sql"] = $"create schema [{Schema}];\n",
            [$"{Schema}.{ReleaseTable}.sql"] = $"""
                create table {Releases}
                (
                    [id] bigint identity(1, 1) not null constraint [pk_{ReleaseTable}] primary key,
                    [commit_sha] varchar(64) not null,
                    [applied_at] datetimeoffset not null,
                    [run_url] nvarchar(256) null,
                    [repository] varchar(140) null,
                    [release_tag] varchar(256) null,
                    [dacpac_sha256] varchar(64) null
                );

                """.ReplaceLineEndings("\n"),
            [$"{Schema}.{StepTable}.sql"] = $"""
                create table {Steps}
                (
                    [step_id] varchar(128) not null constraint [pk_{StepTable}] primary key,
                    [side] varchar(4) not null constraint [ck_{StepTable}_side] check ([side] = 'post' or [side] = 'pre'),
                    [applied_at] datetimeoffset not null constraint [df_{StepTable}_applied_at] default (sysutcdatetime()),
                    [applied_by] nvarchar(128) not null constraint [df_{StepTable}_applied_by] default (original_login()),
                    [dacpac_version] varchar(64) not null,
                    [script_hash] char(64) not null
                );

                """.ReplaceLineEndings("\n"),
        };
    }

    internal void Validate()
    {
        foreach (var name in (string[])[Schema, ReleaseTable, StepTable])
        {
            SqlDeploymentSettings.Require(Identifier().IsMatch(name), $"the journal name '{name}' is not a regular identifier: letters, digits and _, not starting with a digit.");
        }

        SqlDeploymentSettings.Require(!string.Equals(ReleaseTable, StepTable, StringComparison.OrdinalIgnoreCase), "the two journals need different tables.");
    }

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,99}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}

/// <summary>An environment's sqlpackage profiles.</summary>
public sealed record EnvironmentSettings
{
    /// <summary>The <c>.publish.xml</c> file to report and publish under, or <see langword="null"/> for the built-in one.</summary>
    public string? PublishProfile { get; init; }

    /// <summary>
    /// The <c>.publish.xml</c> file the upgrade check compares the upgraded database under, or
    /// <see langword="null"/> for the built-in one. It is never published with.
    /// </summary>
    public string? ReportProfile { get; init; }
}

/// <summary>The release bundles that may be published.</summary>
public sealed record BundleSettings
{
    /// <summary>The manifest's file name in a bundle. It must differ from every DACPAC's name, ignoring case.</summary>
    public string ManifestFile { get; init; } = "schemas.json";

    /// <summary>The manifest formats that are read. The last is the one that is written.</summary>
    public IReadOnlyList<BundleFormat> Formats { get; init; } = [new BundleFormat { Name = "axiotypic-schema-bundle/1" }];

    /// <summary>What a release tag puts in front of its version.</summary>
    public string TagPrefix { get; init; } = "v";

    internal void Validate()
    {
        SqlDeploymentSettings.Require(
            !string.IsNullOrWhiteSpace(ManifestFile) && !ManifestFile.AsSpan().ContainsAny('/', '\\', ':') && !ManifestFile.AsSpan().TrimEnd(" .").IsEmpty,
            $"the manifest '{ManifestFile}' is not a file name.");
        SqlDeploymentSettings.Require(Formats.Count > 0, "no bundle format is named.");
        SqlDeploymentSettings.Require(
            Formats.All(format => !string.IsNullOrWhiteSpace(format?.Name)) && Formats.DistinctBy(format => format.Name, StringComparer.Ordinal).Count() == Formats.Count,
            "each bundle format needs a name of its own.");
        SqlDeploymentSettings.Require(
            Formats.All(format => !format.AdditionalDatabaseMembers.Any(string.IsNullOrWhiteSpace)),
            "each additional database member needs a name.");
        SqlDeploymentSettings.Require(!TagPrefix.Any(char.IsWhiteSpace), "a tag prefix holds no spaces.");
    }
}

/// <summary>A manifest format.</summary>
public sealed record BundleFormat
{
    /// <summary>The value of the manifest's <c>format</c> member.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Members that each database's entry has in this format beyond the standard ones. Each must be present, as a
    /// string or null. Their values are not used.
    /// </summary>
    public IReadOnlyList<string> AdditionalDatabaseMembers { get; init; } = [];
}

/// <summary>Once-only steps, and the comment that declares a column's retirement.</summary>
public sealed record StepSettings
{
    /// <summary>The directory beside the SQL project that holds <c>pre/</c> and <c>post/</c>.</summary>
    public string Directory { get; init; } = "deploy-steps";

    /// <summary>Comment lines that open each step file, such as a copyright notice. Empty for none.</summary>
    public string FileHeader { get; init; } = "";

    /// <summary>The header comment of a step whose author wrote none. <c>{id}</c> and <c>{side}</c> are replaced.</summary>
    public string DefaultComment { get; init; } = "Once-only step {id} ({side}).";

    /// <summary>Comment lines that follow each step's header and state the rules for its body.</summary>
    public string Rules { get; init; } =
        """
        --
        -- The body must do nothing to an empty database. It and its journal row commit together, so a step
        -- without a row has not happened. The body must not return, or end the transaction that it runs in.
        -- Delete a step only when every database has journaled it, and add its id to retired.txt.
        """;

    /// <summary>Comment lines added to the rules of a step that runs before the schema changes.</summary>
    public string PreStepRules { get; init; } =
        """
        --
        -- This step runs before the schema changes, so on a new database no table exists yet. A batch that
        -- names a missing table fails. Test with object_id, and run the statement through sp_executesql.
        """;

    /// <summary>The comment above the hash in each generated step file.</summary>
    public string HashComment { get; init; } = "-- Generated, like the rest of this wrapper. Do not edit it by hand.";

    /// <summary>
    /// The start of the pre-deployment comment line that declares a column's retirement. A JSON object with the
    /// members <c>column</c> and <c>step</c> follows it.
    /// </summary>
    public string ColumnRetirementMarker { get; init; } = "-- column-retirement:";

    internal void Validate()
    {
        var directory = MsBuildProject.NormalizeRelativePath(Directory);
        SqlDeploymentSettings.Require(Directory.Length > 0 && !Path.IsPathRooted(directory) && !directory.Contains("..", StringComparison.Ordinal), $"the step directory '{Directory}' is not beneath the project.");
        SqlDeploymentSettings.Require(Rules.Length > 0, "the step rules are empty, and they mark where a step's header comment ends.");
        foreach (var (name, text) in ((string, string)[])[(nameof(FileHeader), FileHeader), (nameof(Rules), Rules), (nameof(PreStepRules), PreStepRules), (nameof(HashComment), HashComment)])
        {
            SqlDeploymentSettings.Require(
                text.Length is 0 || text.ReplaceLineEndings("\n").Split('\n').All(line => line.StartsWith("--", StringComparison.Ordinal)),
                $"every line of the steps' {name} must be a -- comment.");
        }

        SqlDeploymentSettings.Require(ColumnRetirementMarker.StartsWith("--", StringComparison.Ordinal) && ColumnRetirementMarker.Length > 4, "the column retirement marker must be a -- comment.");
    }
}

/// <summary>How to run sqlpackage.</summary>
public sealed record SqlPackageSettings
{
    /// <summary>
    /// The program to start: a name to find on the path, or a full path. In a settings file, a relative path starts at
    /// the file's directory. The default finds sqlpackage on the path. To use the version in a .NET tool manifest, set it
    /// to <c>dotnet</c> and <see cref="Arguments"/> to <c>tool</c>, <c>run</c>, <c>sqlpackage</c>, <c>--</c>.
    /// </summary>
    public string FileName { get; init; } = "sqlpackage";

    /// <summary>The arguments that come before sqlpackage's own.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>The directory to start it in, or <see langword="null"/> for the current one.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// The <c>/p:</c> and <c>/v:</c> arguments every action takes. sqlpackage ignores array-valued properties such
    /// as <c>ExcludeObjectTypes</c> in a profile file, so they belong here.
    /// </summary>
    public IReadOnlyList<string> Properties { get; init; } = ["/p:ExcludeObjectTypes=Users;RoleMembership", "/p:CommandTimeout=300"];

    internal void Validate()
    {
        SqlDeploymentSettings.Require(!string.IsNullOrWhiteSpace(FileName), "no sqlpackage program is named.");
        // It is given the database's credentials, so the current directory must not decide what it is.
        SqlDeploymentSettings.Require(
            Path.GetFileName(FileName) == FileName || Path.IsPathFullyQualified(FileName),
            $"the sqlpackage program '{FileName}' is a relative path, which would start at the current directory. Give its full path, or a name to find on the path.");
        SqlDeploymentSettings.Require(Arguments.All(argument => argument is not null), "a sqlpackage argument is null.");
        foreach (var property in Properties)
        {
            SqlDeploymentSettings.Require(
                property is not null && (property.StartsWith("/p:", StringComparison.OrdinalIgnoreCase) || property.StartsWith("/v:", StringComparison.OrdinalIgnoreCase)),
                $"the sqlpackage property '{property}' is not a /p: or /v: argument.");
            if (!property.StartsWith("/p:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = property.AsSpan(3);
            var end = name.IndexOf('=');
            name = (end < 0 ? name : name[..end]).Trim();
            SqlDeploymentSettings.Require(
                !name.Equals("CreateNewDatabase", StringComparison.OrdinalIgnoreCase),
                "CreateNewDatabase would drop the database it publishes to.");
            SqlDeploymentSettings.Require(
                !name.Equals("BlockOnPossibleDataLoss", StringComparison.OrdinalIgnoreCase),
                "BlockOnPossibleDataLoss follows from each request's data-loss allowance, and sqlpackage refuses a property given twice.");
        }
    }
}

/// <summary>The upgrade check and its throwaway databases.</summary>
public sealed record UpgradeCheckSettings
{
    /// <summary>
    /// What a throwaway database's name ends with, after the database's id. <b>The check drops and recreates the
    /// database of that name.</b>
    /// </summary>
    public string DatabaseSuffix { get; init; } = "-upgrade-check";

    /// <summary>The name of the application lock that keeps two checks of one database apart. The database's name follows it.</summary>
    public string DatabaseLock { get; init; } = "axiotypic-sql-upgrade-check";

    /// <summary>
    /// The name of the mutex that keeps two installs on one server apart. A hash of the server's name follows it. With
    /// <c>Global\</c> in front it covers the whole machine, and without it only the current session. Each service and
    /// each Linux terminal has a session of its own. On Windows, a mutex of another account's may be closed to this one,
    /// which then keeps to its own session.
    /// </summary>
    public string ServerLock { get; init; } = MachineWide + "axiotypic-sql-install";

    internal const string MachineWide = @"Global\";

    /// <summary>
    /// Whether the check turns on the server's <c>contained database authentication</c> option when it is off. A
    /// partially contained database needs it.
    /// </summary>
    public bool EnableContainedAuthentication { get; init; }

    /// <summary>
    /// Columns a repeated publish may change, by name in any table, such as the time a seed last updated a row.
    /// </summary>
    public IReadOnlyList<string> IgnoredColumns { get; init; } = [];

    /// <summary>
    /// Values that satisfy the functions your check constraints call, by function name. The check uses them to
    /// generate a row for a table that needs one.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ValidationFunctions { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

    internal void Validate()
    {
        SqlDeploymentSettings.Require(DatabaseSuffix.Trim().Length >= 3, "the throwaway database suffix must be at least three characters, because the check drops a database whose name ends with it.");
        SqlDeploymentSettings.Require(!IgnoredColumns.Any(string.IsNullOrWhiteSpace), "each ignored column needs a name.");
        SqlDeploymentSettings.Require(
            ValidationFunctions.All(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Value is not null && pair.Value.All(value => value is not null)),
            "each validation function needs a name and a list of strings.");
        var serverLock = ServerLock.StartsWith(MachineWide, StringComparison.Ordinal) ? ServerLock[MachineWide.Length..] : ServerLock;
        SqlDeploymentSettings.Require(!string.IsNullOrWhiteSpace(DatabaseLock) && !string.IsNullOrWhiteSpace(serverLock), "both upgrade check locks need a name.");
        SqlDeploymentSettings.Require(serverLock.IndexOfAny(['\\', '/']) < 0, $"the server lock's name holds no slash, except for {MachineWide} at its start.");
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(SqlDeploymentSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
