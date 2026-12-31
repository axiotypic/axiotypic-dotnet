// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Everything a deployment takes from the project rather than from one request: names, profiles, formats and how
/// to run sqlpackage. The defaults suit a new project.
/// </summary>
/// <remarks>
/// These settings keep the collections you supply. <see cref="SqlDeployer"/> and <see cref="SqlProjectFiles"/>
/// copy them at construction. They compare environment names ordinally, including case, and match validation
/// function names without regard to case.
/// </remarks>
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
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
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
                pair => pair.Value with { PublishProfile = Rooted(pair.Value.PublishProfile), UpgradeComparisonProfile = Rooted(pair.Value.UpgradeComparisonProfile) },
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

    // Copy before validation. In particular, clearing a caller's dictionary must never open up every environment.
    internal SqlDeploymentSettings ValidatedCopy()
    {
        Require(Environments is not null, "environments is null.");
        Require(Bundle?.Formats is not null, "the bundle settings need a list of formats.");
        Require(SqlPackage?.Arguments is not null && SqlPackage.Properties is not null, "sqlpackage needs argument and property lists.");
        Require(UpgradeCheck?.IgnoredColumns is not null && UpgradeCheck.ValidationFunctions is not null,
            "the upgrade check needs ignored columns and validation functions.");
        var copy = this with
        {
            Environments = Environments.ToDictionary(StringComparer.Ordinal),
            Bundle = Bundle with { Formats = [.. Bundle.Formats.Select(CopyFormat)] },
            SqlPackage = SqlPackage with { Arguments = [.. SqlPackage.Arguments], Properties = [.. SqlPackage.Properties] },
            UpgradeCheck = UpgradeCheck with
            {
                IgnoredColumns = [.. UpgradeCheck.IgnoredColumns],
                // Keep all spellings. Seeding combines the values of functions that match ignoring case.
                ValidationFunctions = UpgradeCheck.ValidationFunctions.ToDictionary(pair => pair.Key, pair => CopyValues(pair.Value), StringComparer.Ordinal),
            },
        };
        copy.Validate();
        return copy;

        static BundleFormat CopyFormat(BundleFormat format)
        {
            Require(format?.AdditionalDatabaseMembers is not null, "each bundle format needs a list of additional database members.");
            return format with { AdditionalDatabaseMembers = [.. format.AdditionalDatabaseMembers] };
        }

        static IReadOnlyList<string> CopyValues(IReadOnlyList<string> values)
        {
            Require(values is not null, "each validation function needs a list of values.");
            return [.. values];
        }
    }

    private void Validate()
    {
        Require(Journal is { Schema: not null, ReleaseTable: not null, StepTable: not null }, "the journal needs a schema and two table names.");
        Require(Bundle.TagPrefix is not null, "the bundle tag prefix is null.");
        Require(Steps is { Directory: not null, Rules: not null, DefaultComment: not null, FileHeader: not null }
            && Steps is { PreStepRules: not null, HashComment: not null, ColumnRetirementMarker: not null }, "the step settings contain a null value.");
        Require(UpgradeCheck.DatabaseSuffix is not null && UpgradeCheck.ServerLock is not null, "the upgrade check needs a database suffix and server lock.");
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

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(SqlDeploymentSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
