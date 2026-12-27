// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>What a run concluded.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DeploymentOutcome>))]
public enum DeploymentOutcome
{
    /// <summary>The run could not reach a conclusion. <see cref="DeploymentVerdict.Failure"/> says why.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,

    /// <summary>A gate refused the deployment.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused,

    /// <summary>Every gate passed. For a publish, the release was also applied and recorded.</summary>
    [JsonStringEnumMemberName("permitted")]
    Permitted,
}

/// <summary>What a gate concluded.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GateOutcome>))]
public enum GateOutcome
{
    /// <summary>The gate stops the deployment.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused,

    /// <summary>The gate lets the deployment go on.</summary>
    [JsonStringEnumMemberName("passed")]
    Passed,
}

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

/// <summary>The server and database a run read or wrote.</summary>
/// <param name="Server">The server.</param>
/// <param name="DatabaseName">The database's name on the server.</param>
public sealed record VerdictTarget(string Server, string DatabaseName);

/// <summary>What one gate found.</summary>
/// <param name="Name">
/// The gate: <c>bundle</c>, <c>release</c>, <c>collation</c>, <c>destructive</c>, <c>dataLoss</c>,
/// <c>refactorLog</c>, <c>stepJournal</c> or <c>reviewedScript</c>.
/// </param>
/// <param name="Outcome">Whether it lets the deployment go on.</param>
/// <param name="Message">What it found. Empty when it found nothing.</param>
public sealed record GateResult(string Name, GateOutcome Outcome, string Message)
{
    internal static GateResult Pass(string name, string message = "") => new(name, GateOutcome.Passed, message);

    internal static GateResult Refuse(string name, string message) => new(name, GateOutcome.Refused, message);
}

/// <summary>A DACPAC file.</summary>
/// <param name="File">Its file name.</param>
/// <param name="Sha256">Its SHA-256, in lower-case hex.</param>
/// <param name="Version">The version the build gave it, or <see langword="null"/> when it was not read.</param>
public sealed record DacpacSummary(string File, string Sha256, string? Version);

/// <summary>What a publish would do to a database, and the request it was read under.</summary>
public sealed record ReportSection
{
    /// <summary>
    /// Whether sqlpackage wrote the script and report in one run. When its script would span two files, it is
    /// written again as one, whose section comments differ.
    /// </summary>
    public required bool UsesDeployScriptPath { get; init; }

    /// <summary>The DACPAC.</summary>
    public required DacpacSummary Dacpac { get; init; }

    /// <summary>The profile's name.</summary>
    public required string Profile { get; init; }

    /// <summary>The SHA-256 of the profile's text, with LF line endings.</summary>
    public required string ProfileSha256 { get; init; }

    /// <summary>The <c>/p:</c> and <c>/v:</c> arguments that sqlpackage took beside the profile.</summary>
    public required IReadOnlyList<string> PropertyOverrides { get; init; }

    /// <summary>Whether the request allowed drops and table rebuilds.</summary>
    public required bool AllowDestructive { get; init; }

    /// <summary>Whether the request allowed changes that can lose data.</summary>
    public required bool AllowDataLoss { get; init; }

    /// <summary>The operations in sqlpackage's report.</summary>
    public required IReadOnlyList<ReportOperation> Operations { get; init; }

    /// <summary>The alerts in sqlpackage's report.</summary>
    public required IReadOnlyList<ReportAlert> Alerts { get; init; }

    /// <summary>Each change that can lose data.</summary>
    public required IReadOnlyList<DataLossIssue> DataLoss { get; init; }

    /// <summary>The database's default collation against the model's.</summary>
    public required CollationCheck Collation { get; init; }
}

/// <summary>An operation in a deploy report.</summary>
/// <param name="Name">The operation, as sqlpackage names it.</param>
/// <param name="Destructive">Whether it needs the destructive allowance.</param>
/// <param name="Items">The objects it acts on.</param>
public sealed record ReportOperation(string Name, bool Destructive, IReadOnlyList<ReportItem> Items);

/// <summary>What becomes of an object that a plan drops.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DropDisposition>))]
public enum DropDisposition
{
    /// <summary>It is gone.</summary>
    [JsonStringEnumMemberName("removal")]
    Removal,

    /// <summary>The plan creates it again.</summary>
    [JsonStringEnumMemberName("recreated")]
    Recreated,

    /// <summary>The plan rebuilds its table, which creates it again.</summary>
    [JsonStringEnumMemberName("rebuilt")]
    Rebuilt,
}

/// <summary>An object that an operation acts on.</summary>
/// <param name="Value">Its name, as <c>[schema].[object]</c>.</param>
/// <param name="Type">Its model type, such as <c>SqlTable</c>.</param>
/// <param name="Disposition">What becomes of it, when the operation is a drop.</param>
public sealed record ReportItem(string Value, string? Type, DropDisposition? Disposition = null);

/// <summary>An alert in a deploy report.</summary>
/// <param name="Name">The alert, as sqlpackage names it.</param>
/// <param name="Issues">What it warns of.</param>
public sealed record ReportAlert(string Name, IReadOnlyList<string> Issues);

/// <summary>How a change can lose data. It decides whether the data-loss allowance covers the change.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DataLossKind>))]
public enum DataLossKind
{
    /// <summary>A warning the library does not know. Never allowed.</summary>
    Unclassified,

    /// <summary>A dropped column. Allowed only when the DACPAC declares the column's retirement.</summary>
    ColumnDrop,

    /// <summary>
    /// A new type that cannot hold every value of the old one. It needs the allowance, because SQL Server refuses some
    /// values and rounds or cuts others without an error.
    /// </summary>
    TypeChange,

    /// <summary>
    /// A new type in a collation that is not UTF-8. Never allowed, because characters that its code page lacks
    /// become question marks.
    /// </summary>
    NonUtf8TypeChange,

    /// <summary>A new collation with a code page that is not UTF-8. Never allowed, for the same reason.</summary>
    NonUtf8CollationChange,

    /// <summary>A nullable column made NOT NULL. Allowed, because SQL Server refuses the change over a NULL.</summary>
    NullabilityChange,

    /// <summary>A dropped table. Never allowed.</summary>
    ObjectDrop,
}

/// <summary>A change that can lose data.</summary>
public sealed record DataLossIssue
{
    /// <summary>How it can lose data.</summary>
    public required DataLossKind Classification { get; init; }

    /// <summary>Whether the data-loss allowance covers it.</summary>
    public required bool Authorizable { get; init; }

    /// <summary>Whether it drops a column whose retirement the DACPAC declares.</summary>
    public required bool DeclaredRetirement { get; init; }

    /// <summary>The change in words.</summary>
    public required string Text { get; init; }

    /// <summary>The table.</summary>
    public string? Table { get; init; }

    /// <summary>The column.</summary>
    public string? Column { get; init; }

    /// <summary>The column's type now.</summary>
    public string? CurrentType { get; init; }

    /// <summary>The column's type afterward.</summary>
    public string? NewType { get; init; }
}

/// <summary>A database's default collation against its model's.</summary>
/// <param name="Database">The database's.</param>
/// <param name="Model">The model's.</param>
/// <param name="Columns">When they differ, the columns that would silently take the database's.</param>
/// <param name="Error">Why the script could not be read for such columns.</param>
public sealed record CollationCheck(string Database, string Model, IReadOnlyList<DefaultCollationColumn> Columns, string? Error);

/// <summary>A character column that a script writes without a collation.</summary>
/// <param name="Object">The table or table type.</param>
/// <param name="Column">The column.</param>
/// <param name="DataType">The type the script gives it.</param>
/// <param name="Kind">The kind of statement.</param>
/// <param name="Line">The script line.</param>
public sealed record DefaultCollationColumn(string Object, string Column, string DataType, string Kind, int Line);

[JsonSourceGenerationOptions(
    AllowDuplicateProperties = false,
    RespectNullableAnnotations = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(DeploymentVerdict))]
[JsonSerializable(typeof(DatabaseStatus))]
internal sealed partial class DeploymentJsonContext : JsonSerializerContext;
