// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>How far a publish got. It decides how to recover from a failure.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PublishPhase>))]
public enum PublishPhase
{
    /// <summary>Making its checks. The database has not been changed.</summary>
    [JsonStringEnumMemberName("checking")]
    Checking,

    /// <summary>Running sqlpackage. The database may hold part of the change.</summary>
    [JsonStringEnumMemberName("publishing")]
    Publishing,

    /// <summary>Published, and writing the journal's statement to a file.</summary>
    [JsonStringEnumMemberName("recording")]
    Recording,

    /// <summary>Published, and reading the database to confirm it.</summary>
    [JsonStringEnumMemberName("confirming")]
    Confirming,

    /// <summary>Published, but the database does not match the DACPAC.</summary>
    [JsonStringEnumMemberName("mismatched")]
    Mismatched,

    /// <summary>Confirmed, and adding the journal row.</summary>
    [JsonStringEnumMemberName("journaling")]
    Journaling,

    /// <summary>Confirmed and recorded.</summary>
    [JsonStringEnumMemberName("recorded")]
    Recorded,
}

/// <summary>What a publish did.</summary>
public sealed record PublishSection
{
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

    /// <summary>How far it got. In a failed verdict, this is where it stopped.</summary>
    public required PublishPhase Phase { get; init; }

    /// <summary>The reviewed script against the one that a publish would run now.</summary>
    public ScriptComparison? ReviewedScript { get; init; }

    /// <summary>The journal row, once it is written.</summary>
    public AppliedRelease? Applied { get; init; }
}
