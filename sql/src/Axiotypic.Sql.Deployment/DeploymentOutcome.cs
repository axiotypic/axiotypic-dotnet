// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
