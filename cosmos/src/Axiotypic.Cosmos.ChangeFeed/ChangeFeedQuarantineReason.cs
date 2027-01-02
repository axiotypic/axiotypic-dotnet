// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Why a processor quarantined an item, as it reports to <see cref="IChangeFeedMetrics.RecordQuarantined"/>.
/// </summary>
/// <remarks>
/// The default metrics publish the values as the tags <c>permanent</c> and <c>malformed</c>. A later version can add
/// a value.
/// </remarks>
public enum ChangeFeedQuarantineReason
{
    /// <summary>
    /// Processing the item failed with <see cref="ChangeFeedItemFailureKind.Permanent"/>.
    /// </summary>
    Permanent,

    /// <summary>
    /// The document has no usable <c>id</c>, so there was no attempt to process it.
    /// </summary>
    Malformed,
}
