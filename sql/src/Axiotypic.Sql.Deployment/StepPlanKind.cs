// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>What an upgrade check does with a once-only step.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StepPlanKind>))]
public enum StepPlanKind
{
    /// <summary>The release adds it. Its fixtures run before and after the publish, and it must run once.</summary>
    [JsonStringEnumMemberName("new")]
    New,

    /// <summary>The database was installed with it. Its fixtures do not run, but it must be journaled once.</summary>
    [JsonStringEnumMemberName("carried")]
    Carried,

    /// <summary>It was journaled before the publish, so it must not run again.</summary>
    [JsonStringEnumMemberName("journaled")]
    Journaled,
}
