// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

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
