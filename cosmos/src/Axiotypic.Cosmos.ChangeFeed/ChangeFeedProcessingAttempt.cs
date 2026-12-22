// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// One failed attempt to process an item, kept on its quarantine record.
/// </summary>
public sealed class ChangeFeedProcessingAttempt
{
    /// <summary>
    /// Gets the attempt number, starting at 1.
    /// </summary>
    [JsonPropertyName("attempt")]
    public required int Attempt { get; init; }

    /// <summary>
    /// Gets when the attempt failed.
    /// </summary>
    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    /// <summary>
    /// Gets how the failure was classified.
    /// </summary>
    [JsonPropertyName("kind")]
    public required ChangeFeedItemFailureKind Kind { get; init; }

    /// <summary>
    /// Gets the full name of the exception's type.
    /// </summary>
    [JsonPropertyName("error_type")]
    public required string ErrorType { get; init; }

    /// <summary>
    /// Gets the exception's message, up to 1,024 characters.
    /// </summary>
    [JsonPropertyName("error")]
    public required string Error { get; init; }
}
