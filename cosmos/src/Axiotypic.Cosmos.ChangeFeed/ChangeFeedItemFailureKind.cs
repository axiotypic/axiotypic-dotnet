// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Whether processing an item that failed can be expected to succeed on a later attempt.
/// </summary>
/// <remarks>
/// Quarantine records store the values as <c>transient</c> and <c>permanent</c>.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<ChangeFeedItemFailureKind>))]
public enum ChangeFeedItemFailureKind
{
    /// <summary>
    /// The failure may clear, for example when a database is unavailable or timing out. The item is
    /// attempted again after a random delay. When it has no attempts left, the batch fails and the feed
    /// delivers it again. Nothing is quarantined.
    /// </summary>
    [JsonStringEnumMemberName("transient")]
    Transient,

    /// <summary>
    /// The failure will recur however often the item is delivered, for example because the document is
    /// malformed or has an unknown type or version. The item is quarantined before the batch is
    /// checkpointed and then skipped, so that it cannot block the feed.
    /// </summary>
    [JsonStringEnumMemberName("permanent")]
    Permanent,
}
