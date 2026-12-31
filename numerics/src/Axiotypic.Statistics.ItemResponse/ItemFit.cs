// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Items fitted to the answers of many people.</summary>
/// <remarks>
/// The scale of ability comes from these people. Their abilities have a mean of 0 and a standard deviation of 1.
/// </remarks>
public sealed class ItemFit : IContentSource
{
    private readonly ImmutableArray<FittedItem> _items;
    private readonly ImmutableArray<UnresolvedItem> _unresolved;
    private readonly Lazy<ItemBank> _bank;

    internal ItemFit(ItemModel model, ImmutableArray<FittedItem> items, ImmutableArray<UnresolvedItem> unresolved,
        double logLikelihood, int personCount, int nodeCount, int linkedSetCount)
    {
        Model = model;
        _items = items;
        _unresolved = unresolved;
        LogLikelihood = logLikelihood;
        PersonCount = personCount;
        NodeCount = nodeCount;
        LinkedSetCount = linkedSetCount;
        _bank = new(() => ItemBank.FromDifficulty(items.Select(item => item.Name), items.Select(item => item.Discrimination),
            items.Select(item => item.Difficulty)));
    }

    /// <summary>Gets the model.</summary>
    public ItemModel Model { get; }

    /// <summary>Gets the items that have values, in the order of the answers.</summary>
    public IReadOnlyList<FittedItem> Items => _items;

    /// <summary>
    /// Gets the items that the answers could not place, in the order of the answers. They have no values, and they had no
    /// effect on the other items.
    /// </summary>
    public IReadOnlyList<UnresolvedItem> Unresolved => _unresolved;

    /// <summary>Gets the items that have values, ready to score answers with.</summary>
    public ItemBank Bank => _bank.Value;

    /// <summary>Gets the natural logarithm of the likelihood of the answers to <see cref="Items"/>.</summary>
    public double LogLikelihood { get; }

    /// <summary>Gets the number of people who answered at least one of <see cref="Items"/>.</summary>
    public int PersonCount { get; }

    /// <summary>
    /// Gets the number of abilities that the fit added over. It starts with 61 and adds more for a long test, where the answers
    /// of a person leave only a narrow range of abilities.
    /// </summary>
    public int NodeCount { get; }

    /// <summary>Gets the number of sets of items that no person links.</summary>
    /// <remarks>
    /// An answer to two items by one person links them, and links can form chains. With one set, the answers themselves place
    /// all the items on one scale. With more, the difficulties in different sets can be compared only if the people who
    /// answered each set have the same mean and spread of ability. The fit assumes that they do, and the answers cannot check
    /// it.
    /// </remarks>
    public int LinkedSetCount { get; }

    /// <summary>Makes a table with a row for each of <see cref="Items"/>.</summary>
    /// <returns>
    /// A frame with the columns <c>item</c>, <c>discrimination</c>, <c>discriminationError</c>, <c>difficulty</c>,
    /// <c>difficultyError</c>, <c>answers</c> and <c>yes</c>.
    /// </returns>
    public ReadOnlyDataFrame ToDataFrame() => ReadOnlyDataFrame.Create(
    [
        ReadOnlySeries.Create(_items.Select(item => item.Name).ToArray(), name: "item"),
        ReadOnlySeries.Create(_items.Select(item => item.Discrimination).ToArray(), name: "discrimination"),
        ReadOnlySeries.Create(_items.Select(item => item.DiscriminationError).ToArray(), name: "discriminationError"),
        ReadOnlySeries.Create(_items.Select(item => item.Difficulty).ToArray(), name: "difficulty"),
        ReadOnlySeries.Create(_items.Select(item => item.DifficultyError).ToArray(), name: "difficultyError"),
        ReadOnlySeries.Create(_items.Select(item => item.AnswerCount).ToArray(), name: "answers"),
        ReadOnlySeries.Create(_items.Select(item => item.YesCount).ToArray(), name: "yes"),
    ]);

    /// <summary>Shows a table of the items with their errors, and what the fit set aside.</summary>
    /// <remarks>
    /// <see cref="ContentOptions.MaxRows"/> limits the items shown, and leaves out items from the middle.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        const int MostNames = 5;
        var (rows, omitted) = ShownRows.Choose(_items.Length, options);
        List<RichText> notes =
        [
            options.Text($"{(Model == ItemModel.Rasch ? "Rasch" : "Two-parameter")} fit to {PersonCount} people. The log likelihood is {LogLikelihood:F4}."),
        ];
        if (LinkedSetCount > 1)
        {
            notes.Add(options.Text($"No person links the {LinkedSetCount} sets of items. The fit assumes that the people who answered each set have the same mean and spread of ability."));
        }

        if (!_unresolved.IsEmpty)
        {
            notes.Add(options.Text($"Items set aside: {_unresolved.Length}."));
            notes.AddRange(_unresolved.Take(MostNames).Select(item => (RichText)(item + ".")));
            if (_unresolved.Length > MostNames)
            {
                notes.Add($"{nameof(Unresolved)} lists the others.");
            }
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Select(row => _items[row]),
            new ContentColumn<FittedItem>("Item", item => item.Name),
            new ContentColumn<FittedItem>("Discrimination", item => item.Discrimination),
            new ContentColumn<FittedItem>("Error", item => item.DiscriminationError),
            new ContentColumn<FittedItem>("Difficulty", item => item.Difficulty),
            new ContentColumn<FittedItem>("Error", item => item.DifficultyError),
            new ContentColumn<FittedItem>("Answers", item => item.AnswerCount)))
        {
            Notes = [.. notes],
            Omitted = omitted,
        });
    }

    /// <summary>Writes the items as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
