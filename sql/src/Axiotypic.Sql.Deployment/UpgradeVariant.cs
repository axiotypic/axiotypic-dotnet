// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>What an upgrade check starts from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpgradeVariant>))]
public enum UpgradeVariant
{
    /// <summary>An empty database, because no release carried it before.</summary>
    [JsonStringEnumMemberName("new")]
    New,

    /// <summary>The release before.</summary>
    [JsonStringEnumMemberName("upgrade")]
    Upgrade,
}
