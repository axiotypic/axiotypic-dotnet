// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>How the chance of a yes depends on ability.</summary>
/// <remarks>
/// In both models the log odds of a yes are <c>discrimination * (ability - difficulty)</c>. They differ in whether items can
/// have a discrimination of their own. Sources disagree about which to use, so <see cref="ItemResponseModel.Fit"/> has no
/// default.
/// </remarks>
public enum ItemModel
{
    /// <summary>All items share one discrimination, so that they differ only in difficulty.</summary>
    Rasch = 0,

    /// <summary>Each item has its own discrimination and difficulty. This model is often called the 2PL.</summary>
    TwoParameter = 1,
}
