// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Why a fit set an item aside.</summary>
public enum UnresolvedReason
{
    /// <summary>Fewer than five people said yes, or fewer than five said no.</summary>
    TooFewAnswers = 0,

    /// <summary>
    /// The fit became better and better as the discrimination grew past 100. This happens if only the ablest people said yes,
    /// or if only the least able said no.
    /// </summary>
    UnlimitedDiscrimination = 1,

    /// <summary>
    /// Different values fit the answers equally well. In a two-parameter fit this happens if the people who answered the item
    /// answered nothing else, or only one other item that no other answers link.
    /// </summary>
    FlatLikelihood = 2,

    /// <summary>
    /// A yes was not more likely from people with more ability. Check first whether the answers were coded the wrong way round.
    /// </summary>
    NoPositiveDiscrimination = 3,

    /// <summary>
    /// Only one of the two groups answered the item, so it cannot say how far apart they are. Only
    /// <see cref="ItemGroupChecks.UnresolvedLinks"/> gives this reason.
    /// </summary>
    OneGroup = 4,
}
