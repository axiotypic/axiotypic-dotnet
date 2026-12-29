// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>How a table came to hold a row, or why it did not.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SeedOutcome>))]
public enum SeedOutcome
{
    /// <summary>The check left the table empty. A step fixture can still supply rows.</summary>
    [JsonStringEnumMemberName("unseeded")]
    Unseeded,

    /// <summary>It held rows already.</summary>
    [JsonStringEnumMemberName("populated")]
    Populated,

    /// <summary>The check inserted a row, and one in each parent table that needed it.</summary>
    [JsonStringEnumMemberName("seeded")]
    Seeded,
}
