// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The items fitted to the answers, or the reason why there is no fit.</summary>
/// <remarks>Match the two cases to handle a failure, or call <see cref="GetFitOrThrow"/> if one is unexpected.</remarks>
public closed class ItemFitResult
{
    private ItemFitResult() { }

    /// <summary>Returns the fit, or throws an exception that gives the reason for the failure.</summary>
    /// <exception cref="InvalidOperationException">There is no fit.</exception>
    public ItemFit GetFitOrThrow() => this switch
    {
        Fitted fitted => fitted.Fit,
        Failure failure => throw new InvalidOperationException(failure.Reason)
    };

#pragma warning disable CA1034 // Keep the two closed cases scoped to ItemFitResult, as in TableFitResult.
    /// <summary>A fit that worked. It can still have set some items aside.</summary>
    public sealed class Fitted : ItemFitResult
    {
        internal Fitted(ItemFit fit) => Fit = fit;

        /// <summary>Gets the fit.</summary>
        public ItemFit Fit { get; }
    }

    /// <summary>Answers that gave no fit. There are no values for any item.</summary>
    public sealed class Failure : ItemFitResult
    {
        private readonly ImmutableArray<UnresolvedItem> _unresolved;

        internal Failure(ItemFitError error, ItemModel model, ImmutableArray<UnresolvedItem> unresolved, string? group = null) =>
            (Error, Model, _unresolved, Group) = (error, model, unresolved, group);

        /// <summary>Gets the reason.</summary>
        public ItemFitError Error { get; }

        /// <summary>Gets the model.</summary>
        public ItemModel Model { get; }

        /// <summary>
        /// Gets the name of the group behind <see cref="ItemFitError.UnlinkedGroup"/> or
        /// <see cref="ItemFitError.UnresolvedGroup"/>. It is <see langword="null"/> for the other reasons, and also if each
        /// unlinked group shares items with some of the others, because then no single group is behind it.
        /// </summary>
        public string? Group { get; }

        /// <summary>Gets the items that the fit set aside before it failed, in the order of the answers.</summary>
        public IReadOnlyList<UnresolvedItem> Unresolved => _unresolved;

        internal string Reason => "There is no fit. " + Error switch
        {
            ItemFitError.TooFewItems => FormattableString.Invariant(
                $"The fit set aside {_unresolved.Length} of the items, and fewer than {ItemResponseModel.GetFewestItems(Model)} are left.") +
                (_unresolved.IsEmpty ? "" : $" The first is {MessageText.Describe(_unresolved[0].Name)}: {_unresolved[0].ReasonText}."),
            ItemFitError.NoSharedAbility =>
                "People who say yes to one item are no more likely to say yes to another.",
            ItemFitError.FlatLikelihood => "Different values fit the answers about equally well.",
            ItemFitError.UnlinkedGroup => (Group is null
                ? "The groups form separate sets, and no item links one set to another"
                : $"The group {MessageText.Describe(Group)} shares no item with the others") + (_unresolved.IsEmpty ? "." : FormattableString.Invariant(
                    $", after the fit set aside {_unresolved.Length} of the items.")),
            ItemFitError.UnresolvedGroup =>
                $"The answers do not settle the mean or the spread of ability in the group {MessageText.Describe(Group)}.",
            ItemFitError.UnresolvedShape =>
                "The answers do not settle the shape of ability. Use a normal curve, or ask more items.",
            _ => "It stopped before the values settled."
        };
    }
#pragma warning restore CA1034
}
