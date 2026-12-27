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
