// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Why a check of an item in two groups leaves out the p-value or the difference in difficulty.</summary>
/// <remarks>No reason shows that the item is faulty. Good items can get most of them too, above all with few people.</remarks>
public enum ItemGroupBlankReason
{
    /// <summary>
    /// In at least one group, fewer than five people said yes, or fewer than five said no. More answers from that group can help.
    /// </summary>
    TooFewAnswers = 0,

    /// <summary>
    /// Without the item, the groups share no other item. So nothing else can say how far apart they are, and these answers cannot
    /// check the item.
    /// </summary>
    OnlyLink = 1,

    /// <summary>
    /// The fit with values of the item's own in each group has no result. More answers can help. Also look at the item, because
    /// the answers of one group may split too sharply by ability.
    /// </summary>
    NoSeparateFit = 2,

    /// <summary>
    /// The fit with the same values in both groups has no result. This can happen if the groups differ a lot on the item and there
    /// are few links. Look at the item, and name more links.
    /// </summary>
    NoSharedFit = 3,

    /// <summary>
    /// The links that the caller named could not be fitted together with the other items, so no item has a p-value. Name more
    /// links, or other ones. <see cref="ItemGroupChecks.UnresolvedLinks"/> can say which link is the problem.
    /// </summary>
    NoLinkFit = 4,

    /// <summary>
    /// More ability does not make a yes more likely in one of the groups, so the item has no difficulty there. The check has a
    /// p-value, but cannot compare the difficulties. Look at the item, and check whether the answers were coded the wrong way round.
    /// </summary>
    NoDifficulty = 5,
}
