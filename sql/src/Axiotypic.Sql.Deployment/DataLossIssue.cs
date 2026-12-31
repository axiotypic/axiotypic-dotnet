// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>A change that can lose data.</summary>
public sealed record DataLossIssue
{
    /// <summary>How it can lose data.</summary>
    public required DataLossKind Classification { get; init; }

    /// <summary>Whether the data-loss allowance covers it.</summary>
    [JsonPropertyName("authorizable")]
    public required bool CanBeAuthorized { get; init; }

    /// <summary>Whether it drops a column whose retirement the DACPAC declares.</summary>
    public required bool DeclaredRetirement { get; init; }

    /// <summary>The change in words.</summary>
    public required string Text { get; init; }

    /// <summary>The table.</summary>
    public string? Table { get; init; }

    /// <summary>The column.</summary>
    public string? Column { get; init; }

    /// <summary>The column's type now.</summary>
    public string? CurrentType { get; init; }

    /// <summary>The column's type afterward.</summary>
    public string? NewType { get; init; }
}
