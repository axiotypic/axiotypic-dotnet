// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Why there is no fit.</summary>
public enum ItemFitError
{
    /// <summary>
    /// Too few items were left after the fit set some aside. A Rasch fit needs two, and a two-parameter fit needs three.
    /// </summary>
    TooFewItems = 0,

    /// <summary>
    /// People who say yes to one item are no more likely to say yes to another, so the answers do not show a shared ability.
    /// </summary>
    NoSharedAbility = 1,

    /// <summary>
    /// Different values fit the answers about equally well, and that does not come from a single item. In a Rasch fit this
    /// happens if each person answered one item. It also happens if everyone who says yes to an item says yes to every easier
    /// one, because the shared discrimination then has no limit.
    /// </summary>
    FlatLikelihood = 2,

    /// <summary>The fit stopped before the values settled.</summary>
    NotConverged = 3,

    /// <summary>
    /// The items do not link all the groups. Two groups are linked if both answered an item, or if a chain of such pairs joins
    /// them. The answers cannot say how able the people of one group are beside those of a group without a link to it. This
    /// also happens if the fit set aside the last item that they share.
    /// </summary>
    UnlinkedGroup = 4,

    /// <summary>
    /// The answers do not settle the mean or the spread of ability in a group. This happens if everyone in a group gives the
    /// same answers, or if the items that it shares with the others say too little. A small group or a short test can also
    /// make a group look as if all its people had the same ability.
    /// </summary>
    UnresolvedGroup = 5,

    /// <summary>
    /// The answers do not settle the shape of ability. Use <see cref="AbilityShape.Normal"/>, or ask more items.
    /// </summary>
    UnresolvedShape = 6,
}
