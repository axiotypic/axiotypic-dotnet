// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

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
