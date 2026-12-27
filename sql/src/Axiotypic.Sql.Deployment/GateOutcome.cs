// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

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
