// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>An operation in a deploy report.</summary>
/// <param name="Name">The operation, as sqlpackage names it.</param>
/// <param name="IsDestructive">Whether it needs the destructive allowance.</param>
/// <param name="Items">The objects it acts on.</param>
public sealed record ReportOperation(
    string Name,
    [property: JsonPropertyName("destructive")] bool IsDestructive,
    IReadOnlyList<ReportItem> Items);
