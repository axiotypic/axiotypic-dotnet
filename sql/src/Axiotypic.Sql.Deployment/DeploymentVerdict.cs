// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// What a run found. A publish reads the reviewed report's <c>verdict.json</c>. It returns its own verdict even
/// if it cannot save that file in the publish directory.
/// </summary>
public sealed record DeploymentVerdict
{
    internal const string FileName = "verdict.json";

    private static readonly string s_libraryVersion =
        typeof(DeploymentVerdict).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    /// <summary>The JSON contract for reading and writing a verdict, including the names used in saved reports.</summary>
    public static JsonTypeInfo<DeploymentVerdict> JsonTypeInfo => DeploymentJsonContext.Default.DeploymentVerdict;

    /// <summary>The version of this document's shape.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>The run: <c>report</c>, <c>publish</c> or <c>upgrade-check</c>.</summary>
    public required string Command { get; init; }

    /// <summary>The version of the library that made the verdict.</summary>
    public string LibraryVersion { get; init; } = s_libraryVersion;

    /// <summary>What the run concluded.</summary>
    public required DeploymentOutcome Outcome { get; init; }

    /// <summary>Whether the run was permitted. For a publish this means the release was applied and recorded.</summary>
    [JsonIgnore]
    public bool IsPermitted => Outcome is DeploymentOutcome.Permitted;

    /// <summary>The database's id, which a release bundle and the throwaway database's name use.</summary>
    [JsonPropertyName("database")]
    public required string DatabaseId { get; init; }

    /// <summary>The environment.</summary>
    public required string Environment { get; init; }

    /// <summary>The server and database the run read or wrote.</summary>
    public required VerdictTarget Target { get; init; }

    /// <summary>sqlpackage's version, or <see langword="null"/> when the run stopped before it was read.</summary>
    [JsonPropertyName("sqlpackageVersion")]
    public string? SqlPackageVersion { get; init; }

    /// <summary>Each gate reached, in order.</summary>
    public IReadOnlyList<GateResult> Gates { get; init; } = [];

    /// <summary>Why the run failed, and how to recover from a publish that stopped part-way.</summary>
    public string? Failure { get; init; }

    /// <summary>
    /// Why the publisher could not save this verdict, or <see langword="null"/> if no write error occurred.
    /// This is independent of <see cref="Outcome"/>. A recorded release stays recorded even if the file could not be saved.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? VerdictWriteError { get; init; }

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

    /// <summary>
    /// Returns each refusing gate's name and message, or the refusing upgrade stage when no gate refused.
    /// Returns an empty list for other outcomes. See <see cref="Failure"/> for a failed run.
    /// </summary>
    public IReadOnlyList<string> GetRefusalReasons()
    {
        if (Outcome is not DeploymentOutcome.Refused)
        {
            return [];
        }

        // A refused report stage repeats the gates' messages. Prefer the individual reasons in that case.
        var reasons = Gates.Where(gate => gate.Outcome is GateOutcome.Refused)
            .Select(gate => $"{gate.Name}: {gate.Message}").ToList();
        if (reasons.Count is 0 && UpgradeCheck is { } check)
        {
            reasons.AddRange(check.Stages.Where(stage => stage.Outcome is DeploymentOutcome.Refused)
                .Select(stage => $"{stage.Name}: {stage.Message}"));
        }

        return reasons.AsReadOnly();
    }

    /// <summary>Throws if the run was refused or failed. A verdict write error alone does not change the outcome.</summary>
    /// <exception cref="SqlDeploymentException">
    /// The run was refused or failed. <see cref="SqlDeploymentException.Verdict"/> holds this verdict.
    /// </exception>
    public void EnsurePermitted()
    {
        if (!IsPermitted)
        {
            var message = Outcome is DeploymentOutcome.Refused
                ? $"The {Command} was refused. {string.Join(" ", GetRefusalReasons())}"
                : $"The {Command} failed. {Failure}";
            throw new SqlDeploymentException(message.TrimEnd()) { Verdict = this };
        }
    }

    /// <summary>The verdict as JSON, as in <c>verdict.json</c>.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonTypeInfo);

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
