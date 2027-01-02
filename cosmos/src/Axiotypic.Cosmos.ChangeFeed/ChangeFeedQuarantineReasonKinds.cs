// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// The reasons for a quarantine that a processor gives to <see cref="IChangeFeedMetrics.RecordQuarantined"/>.
/// </summary>
/// <remarks>
/// The default metrics publish each value unchanged as the <c>reason</c> tag, so these values do not change. A later
/// version can add others.
/// </remarks>
public static class ChangeFeedQuarantineReasonKinds
{
    /// <summary>
    /// Processing the item failed with <see cref="ChangeFeedItemFailureKind.Permanent"/>. The value is
    /// <c>permanent</c>.
    /// </summary>
    public const string Permanent = "permanent";

    /// <summary>
    /// The document has no usable <c>id</c>, so there was no attempt to process it. The value is <c>malformed</c>.
    /// </summary>
    public const string Malformed = "malformed";
}
