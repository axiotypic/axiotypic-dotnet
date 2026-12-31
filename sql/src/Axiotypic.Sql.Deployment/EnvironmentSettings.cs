// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>An environment's sqlpackage profiles.</summary>
public sealed record EnvironmentSettings
{
    /// <summary>The <c>.publish.xml</c> file to report and publish under, or <see langword="null"/> for the built-in one.</summary>
    public string? PublishProfile { get; init; }

    /// <summary>
    /// The <c>.publish.xml</c> file the upgrade check compares the upgraded database under, or
    /// <see langword="null"/> for the built-in one. It is never published with.
    /// </summary>
    [JsonPropertyName("reportProfile")]
    public string? UpgradeComparisonProfile { get; init; }
}
