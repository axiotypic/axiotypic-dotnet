// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// A release bundle's manifest: the release, the release before it, and a DACPAC with its SHA-256 for each database.
/// It sits beside the DACPACs it names.
/// </summary>
/// <remarks>
/// A manifest is held to its format before anything uses it. A member that is missing, unknown or badly formed fails
/// the read, as does a format the settings do not name.
/// </remarks>
public sealed partial record BundleManifest
{
    private static readonly string[] s_members = ["format", "repository", "version", "tag", "commit", "previous_tag", "previous_commit", "databases"];
    private static readonly string[] s_databaseMembers = ["id", "project", "file", "sha256", "added_steps"];
    private static readonly string[] s_stepMembers = ["id", "side", "script_hash"];

    /// <summary>The format, which the settings name.</summary>
    public required string Format { get; init; }

    /// <summary>The repository that made the release, such as <c>owner/name</c>. Releases are ordered only within one.</summary>
    public required string Repository { get; init; }

    /// <summary>The release's version: two to four numbers and an optional prerelease label.</summary>
    public required string Version { get; init; }

    /// <summary>The release's tag: the settings' prefix, then the version.</summary>
    public required string Tag { get; init; }

    /// <summary>The commit every DACPAC was built from.</summary>
    public required string Commit { get; init; }

    /// <summary>The tag of the release before this one, or <see langword="null"/>.</summary>
    public string? PreviousTag { get; init; }

    /// <summary>The commit of the release before this one, or <see langword="null"/>.</summary>
    public string? PreviousCommit { get; init; }

    /// <summary>The databases the release carries.</summary>
    public required IReadOnlyList<BundleDatabase> Databases { get; init; }

    /// <summary>Reads the manifest in a directory.</summary>
    /// <param name="directory">The bundle's directory.</param>
    /// <param name="settings">The bundle settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="SqlDeploymentException">The directory has no manifest, or it is not one of a known format.</exception>
    public static async Task<BundleManifest> ReadAsync(string directory, BundleSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        var path = Path.Combine(directory, settings.ManifestFile);
        return File.Exists(path)
            ? Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), path, settings)
            : throw new SqlDeploymentException($"No {settings.ManifestFile} in {directory}, so it is not a release bundle.");
    }

    /// <summary>
    /// Describes the DACPACs in a directory as a release. Each must be named for its database's id, as in
    /// <c>orders.dacpac</c>.
    /// </summary>
    /// <param name="directory">The directory that holds the DACPACs.</param>
    /// <param name="settings">The bundle settings. The manifest takes the last format they name.</param>
    /// <param name="repository">The repository that made the release.</param>
    /// <param name="version">The release's version.</param>
    /// <param name="commit">The commit the DACPACs were built from.</param>
    /// <param name="projects">The path of each database's SQL project in the repository, by the database's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="SqlDeploymentException">A DACPAC is missing or cannot be read, or a value is badly formed.</exception>
    public static async Task<BundleManifest> CreateAsync(
        string directory, BundleSettings settings, string repository, string version, string commit, IReadOnlyDictionary<string, string> projects,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(projects);
        settings.Validate();
        var databases = new List<BundleDatabase>();
        foreach (var (id, project) in projects.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            CheckId(id);
            var dacpac = await Dacpac.OpenAsync(Path.Combine(directory, $"{id}.dacpac"), cancellationToken).ConfigureAwait(false);
            databases.Add(new BundleDatabase { Id = id, Project = project.Replace('\\', '/'), File = dacpac.FileName, Sha256 = dacpac.Sha256 });
        }

        var manifest = new BundleManifest
        {
            Format = settings.Formats[^1].Name,
            Repository = repository,
            Version = version,
            Tag = settings.TagPrefix + version,
            Commit = commit,
            Databases = databases,
        };
        // What is written must be what can be read.
        return Parse(Encoding.UTF8.GetString(manifest.ToJson(settings)), "The new manifest", settings);
    }

    /// <summary>
    /// Writes the manifest to a directory. The same manifest always gives the same bytes.
    /// </summary>
    /// <param name="directory">The bundle's directory.</param>
    /// <param name="settings">The bundle settings.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="SqlDeploymentException">The settings or manifest are invalid, or the format has additional members.</exception>
    public async Task WriteAsync(string directory, BundleSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        var bytes = ToJson(settings);
        _ = Parse(Encoding.UTF8.GetString(bytes), "The manifest", settings);
        await File.WriteAllBytesAsync(Path.Combine(directory, settings.ManifestFile), bytes, cancellationToken).ConfigureAwait(false);
    }

    internal static void CheckId(string database)
    {
        if (!IdPattern().IsMatch(database))
        {
            throw new SqlDeploymentException($"'{database}' is not a database id. Use at most 100 letters, digits, '.', '_' and '-', and start and end with a letter or digit.");
        }
    }

    internal BundleDatabase? Find(string id) => Databases.FirstOrDefault(database => database.Id == id);

    internal static BundleManifest Parse(string text, string where, BundleSettings settings)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            throw new SqlDeploymentException($"{where} is not JSON: {exception.Message}", exception);
        }

        using (document)
        {
            var problems = new List<string>();
            var manifest = Read(document.RootElement, settings, problems);
            return problems.Count is 0 && manifest is { }
                ? manifest
                : throw new SqlDeploymentException(
                    $"{where} is not a release bundle's manifest:" + string.Concat(problems.Select(problem => Environment.NewLine + "  " + problem)));
        }
    }

    // Indented with LF line endings and a final newline, whatever the platform.
    private byte[] ToJson(BundleSettings settings)
    {
        var format = settings.Formats.FirstOrDefault(candidate => candidate.Name == Format)
            ?? throw new SqlDeploymentException($"The settings name no bundle format '{Format}'.");
        if (format.AdditionalDatabaseMembers.Count > 0)
        {
            throw new SqlDeploymentException($"{Format} has members this library does not write: {string.Join(", ", format.AdditionalDatabaseMembers)}.");
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", Format);
            writer.WriteString("repository", Repository);
            writer.WriteString("version", Version);
            writer.WriteString("tag", Tag);
            writer.WriteString("commit", Commit);
            writer.WriteString("previous_tag", PreviousTag);
            writer.WriteString("previous_commit", PreviousCommit);
            writer.WriteStartArray("databases");
            foreach (var database in Databases.OrderBy(database => database.Id, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("id", database.Id);
                writer.WriteString("project", database.Project);
                writer.WriteString("file", database.File);
                writer.WriteString("sha256", database.Sha256);
                writer.WriteStartArray("added_steps");
                foreach (var step in database.AddedSteps)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", step.Id);
                    writer.WriteString("side", step.Side.Name());
                    writer.WriteString("script_hash", step.ScriptHash);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    private static BundleManifest? Read(JsonElement root, BundleSettings settings, List<string> problems)
    {
        if (root.ValueKind is not JsonValueKind.Object)
        {
            problems.Add("it is not a JSON object");
            return null;
        }

        var name = RequiredString(root, "format", null, problems);
        if (settings.Formats.FirstOrDefault(candidate => candidate.Name == name) is not { } format)
        {
            problems.Add($"'format' is '{name}', not {string.Join(" or ", settings.Formats.Select(candidate => candidate.Name))}");
            return null;
        }

        RefuseUnknown(root, s_members, "", problems);
        var repository = RequiredString(root, "repository", RepositoryPattern(), problems);
        var version = RequiredString(root, "version", VersionPattern(), problems);
        var tag = RequiredString(root, "tag", null, problems);
        // A longer tag would be truncated by the journal's varchar(256) parameter after the publish landed.
        if (tag is { Length: > 256 } || tag?.Any(character => !char.IsAscii(character)) is true)
        {
            problems.Add("'tag' must fit the release journal's 256 ASCII characters");
        }

        if (tag is { } && version is { } && tag != settings.TagPrefix + version)
        {
            problems.Add($"'tag' is '{tag}', not {settings.TagPrefix}{version}, the tag of its version");
        }

        var commit = RequiredString(root, "commit", CommitPattern(), problems);
        var previousTag = NullableString(root, "previous_tag", null, problems);
        if (previousTag is { } && ReleaseVersion.TryParseTag(previousTag, settings.TagPrefix) is null)
        {
            problems.Add($"'previous_tag' is '{previousTag}', which is not {settings.TagPrefix} and a version");
        }

        var previousCommit = NullableString(root, "previous_commit", CommitPattern(), problems);
        var databases = new List<BundleDatabase>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty("databases", out var list) || list.ValueKind is not JsonValueKind.Array)
        {
            problems.Add("'databases' must be an array");
        }
        else
        {
            var manifestFile = settings.ManifestFile.TrimEnd(' ', '.');
            foreach (var entry in list.EnumerateArray())
            {
                if (ReadDatabase(entry, format, problems) is { } database)
                {
                    // Two ids that differ only in case name one file on some systems.
                    if (!ids.Add(database.Id))
                    {
                        problems.Add($"'databases' lists '{database.Id}' twice");
                    }

                    if (manifestFile.Equals(database.File, StringComparison.OrdinalIgnoreCase))
                    {
                        problems.Add($"the manifest would overwrite {database.File}");
                    }

                    databases.Add(database);
                }
            }
        }

        return problems.Count is 0
            ? new BundleManifest
            {
                Format = format.Name,
                Repository = repository!,
                Version = version!,
                Tag = tag!,
                Commit = commit!,
                PreviousTag = previousTag,
                PreviousCommit = previousCommit,
                Databases = databases,
            }
            : null;
    }

    private static BundleDatabase? ReadDatabase(JsonElement entry, BundleFormat format, List<string> problems)
    {
        if (entry.ValueKind is not JsonValueKind.Object)
        {
            problems.Add("'databases' holds a non-object");
            return null;
        }

        var count = problems.Count;
        var id = RequiredString(entry, "id", IdPattern(), problems);
        var where = $"database '{id}' ";
        RefuseUnknown(entry, [.. s_databaseMembers, .. format.AdditionalDatabaseMembers], where, problems);
        foreach (var member in format.AdditionalDatabaseMembers)
        {
            _ = NullableString(entry, member, null, problems, where);
        }

        var project = RequiredString(entry, "project", ProjectPattern(), problems, where);
        var file = RequiredString(entry, "file", null, problems, where);
        if (id is { } && file is { } && file != id + ".dacpac")
        {
            problems.Add($"{where}names its file '{file}', not {id}.dacpac");
        }

        var sha256 = RequiredString(entry, "sha256", Sha256Pattern(), problems, where);
        var steps = new List<BundleStep>();
        if (!entry.TryGetProperty("added_steps", out var list) || list.ValueKind is not JsonValueKind.Array)
        {
            problems.Add($"{where}'added_steps' must be an array");
        }
        else
        {
            foreach (var step in list.EnumerateArray())
            {
                if (ReadStep(step, where + "step ", problems) is { } read)
                {
                    steps.Add(read);
                }
            }
        }

        return problems.Count == count
            ? new BundleDatabase { Id = id!, Project = project!, File = file!, Sha256 = sha256!, AddedSteps = steps }
            : null;
    }

    private static BundleStep? ReadStep(JsonElement step, string where, List<string> problems)
    {
        if (step.ValueKind is not JsonValueKind.Object)
        {
            problems.Add($"{where}is not an object");
            return null;
        }

        RefuseUnknown(step, s_stepMembers, where, problems);
        var id = RequiredString(step, "id", null, problems, where);
        if (id is { } && !OnceOnlySteps.IsValidId(id))
        {
            problems.Add($"{where}'{id}' is not {OnceOnlySteps.IdRule}");
        }

        var side = RequiredString(step, "side", null, problems, where);
        if (side is { } && side is not ("pre" or "post"))
        {
            problems.Add($"{where}'{id}' has side '{side}', not pre or post");
        }

        var hash = RequiredString(step, "script_hash", Sha256Pattern(), problems, where);
        return id is { } && side is "pre" or "post" && hash is { } ? new BundleStep(id!, side is "pre" ? StepSide.Pre : StepSide.Post, hash) : null;
    }

    private static string? RequiredString(JsonElement element, string name, Regex? pattern, List<string> problems, string where = "")
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is not JsonValueKind.String)
        {
            problems.Add($"{where}'{name}' must be a string");
            return null;
        }

        var text = value.GetString()!;
        if (pattern is { } && !pattern.IsMatch(text))
        {
            problems.Add($"{where}'{name}' is '{text}', which is badly formed");
            return null;
        }

        return text;
    }

    private static string? NullableString(JsonElement element, string name, Regex? pattern, List<string> problems, string where = "")
    {
        if (!element.TryGetProperty(name, out var value))
        {
            problems.Add($"{where}'{name}' is missing. It is null when there is none");
            return null;
        }

        return value.ValueKind is JsonValueKind.Null ? null : RequiredString(element, name, pattern, problems, where);
    }

    private static void RefuseUnknown(JsonElement element, IReadOnlyList<string> allowed, string where, List<string> problems)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                problems.Add($"{where}has '{property.Name}', which its format does not name");
            }
        }
    }

    [GeneratedRegex(@"\A[!-~]{1,140}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPattern();

    [GeneratedRegex(@"\A" + ReleaseVersion.Pattern + @"\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z", RegexOptions.CultureInvariant)]
    private static partial Regex CommitPattern();

    // The id names the DACPAC file and the throwaway database, so it holds no separator or quote.
    [GeneratedRegex(@"\A[A-Za-z0-9](?:[A-Za-z0-9._-]{0,98}[A-Za-z0-9])?\z", RegexOptions.CultureInvariant)]
    internal static partial Regex IdPattern();

    [GeneratedRegex(@"\A(?![/\\])(?!.*(?:^|/)\.\.(?:/|$))[^:\\]+\.sqlproj\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProjectPattern();

    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();
}

/// <summary>A database's entry in a bundle.</summary>
public sealed record BundleDatabase
{
    /// <summary>The database's id: letters, digits, <c>.</c>, <c>_</c> and <c>-</c>. It names the DACPAC.</summary>
    public required string Id { get; init; }

    /// <summary>The path of the SQL project in the repository, with forward slashes.</summary>
    public required string Project { get; init; }

    /// <summary>The DACPAC beside the manifest: the id, then <c>.dacpac</c>.</summary>
    public required string File { get; init; }

    /// <summary>The DACPAC's SHA-256, in lower-case hex.</summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// The once-only steps the release adds, for a reader's information. <see cref="BundleManifest.CreateAsync"/> leaves
    /// this empty. A publish reads the DACPAC's own.
    /// </summary>
    public IReadOnlyList<BundleStep> AddedSteps { get; init; } = [];
}

/// <summary>A once-only step that a release adds.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Side">When it runs.</param>
/// <param name="ScriptHash">The hash of its body, which its journal row records.</param>
public sealed record BundleStep(string Id, StepSide Side, string ScriptHash);
