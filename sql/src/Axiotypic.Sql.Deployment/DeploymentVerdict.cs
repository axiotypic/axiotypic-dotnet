// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// What a run found. Each run also writes it to <c>verdict.json</c> in its output directory, with camel-case names,
/// where a publish reads the verdict of the report that was reviewed.
/// </summary>
public sealed record DeploymentVerdict
{
    internal const string FileName = "verdict.json";

    private static readonly string s_libraryVersion =
        typeof(DeploymentVerdict).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    /// <summary>The version of this document's shape.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>The run: <c>report</c>, <c>publish</c> or <c>upgrade-check</c>.</summary>
    public required string Command { get; init; }

    /// <summary>The version of the library that made the verdict.</summary>
    public string LibraryVersion { get; init; } = s_libraryVersion;

    /// <summary>What the run concluded.</summary>
    public required DeploymentOutcome Outcome { get; init; }

    /// <summary>The database's id, which a release bundle and the throwaway database's name use.</summary>
    public required string Database { get; init; }

    /// <summary>The environment.</summary>
    public required string Environment { get; init; }

    /// <summary>The server and database the run read or wrote.</summary>
    public required VerdictTarget Target { get; init; }

    /// <summary>sqlpackage's version, or <see langword="null"/> when the run stopped before it was read.</summary>
    public string? SqlpackageVersion { get; init; }

    /// <summary>Each gate reached, in order.</summary>
    public IReadOnlyList<GateResult> Gates { get; init; } = [];

    /// <summary>Why the run failed, and how to recover from a publish that stopped part-way.</summary>
    public string? Failure { get; init; }

    /// <summary>The files the run wrote, by what they are. Paths are relative to the verdict.</summary>
    public IReadOnlyDictionary<string, string> Artifacts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The release that was checked, when the run was given one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReleaseSection? Release { get; init; }

    /// <summary>What a publish would do to the database.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReportSection? Report { get; init; }

    /// <summary>
    /// How far a publish got, and what it recorded. <see langword="null"/> for another command, and for a publish that
    /// stopped early, such as while it checked the release. Such a publish has not changed the database.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublishSection? Publish { get; init; }

    /// <summary>How an upgrade was checked, stage by stage.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UpgradeCheckSection? UpgradeCheck { get; init; }

    /// <summary>The verdict as JSON, as in <c>verdict.json</c>.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, DeploymentJsonContext.Default.DeploymentVerdict);

    internal Task WriteAsync(string directory)
    {
        _ = Directory.CreateDirectory(directory);
        return File.WriteAllTextAsync(Path.Combine(directory, FileName), ToJson());
    }

    internal static DeploymentOutcome OutcomeOf(IEnumerable<GateResult> gates) =>
        gates.Any(gate => gate.Outcome is GateOutcome.Refused) ? DeploymentOutcome.Refused : DeploymentOutcome.Permitted;
}

[JsonSourceGenerationOptions(
    AllowDuplicateProperties = false,
    RespectNullableAnnotations = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(DeploymentVerdict))]
[JsonSerializable(typeof(DatabaseStatus))]
internal sealed partial class DeploymentJsonContext : JsonSerializerContext;
