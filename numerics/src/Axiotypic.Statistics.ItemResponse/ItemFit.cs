// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Items fitted to the answers of many people.</summary>
/// <remarks>
/// The scale of ability comes from these people. Their abilities have a mean of 0 and a standard deviation of 1.
/// </remarks>
public sealed class ItemFit : IContentSource
{
    private readonly ImmutableArray<FittedItem> _items;
    private readonly ImmutableArray<AbilityGroup> _groups;
    private readonly ImmutableArray<UnresolvedItem> _unresolved;
    private readonly Lazy<ItemBank> _bank;

    internal ItemFit(ItemModel model, AbilityShape shape, ImmutableArray<FittedItem> items, ImmutableArray<AbilityGroup> groups,
        ImmutableArray<UnresolvedItem> unresolved, AbilityPrior prior, double logLikelihood, int personCount, int nodeCount,
        int linkedSetCount)
    {
        Model = model;
        Shape = shape;
        _items = items;
        _groups = groups;
        _unresolved = unresolved;
        HasErrors = GivesErrors(shape, groups.Length);
        LogLikelihood = logLikelihood;
        PersonCount = personCount;
        NodeCount = nodeCount;
        LinkedSetCount = linkedSetCount;
        _bank = new(() => ItemBank.FromDifficulty(items.Select(item => item.Name), items.Select(item => item.Discrimination),
            items.Select(item => item.Difficulty)).WithPrior(prior));
    }

    /// <summary>Gets the model.</summary>
    public ItemModel Model { get; }

    /// <summary>
    /// Gets the shape of the spread of ability. The prior of <see cref="Bank"/> holds the curve itself.
    /// </summary>
    public AbilityShape Shape { get; }

    /// <summary>Gets the items that have values, in the order of the answers.</summary>
    public IReadOnlyList<FittedItem> Items => _items;

    /// <summary>
    /// Gets the groups of people with their curves of ability, in the order in which their people first appear. It is empty
    /// for a fit without groups.
    /// </summary>
    public IReadOnlyList<AbilityGroup> Groups => _groups;

    /// <summary>
    /// Gets whether <see cref="Items"/> have standard errors. A fit with more than one group or an estimated shape has none,
    /// because no simulation has shown yet that its intervals would hold the true values as often as they should.
    /// </summary>
    public bool HasErrors { get; }

    /// <summary>Gets whether a fit gives standard errors.</summary>
    internal static bool GivesErrors(AbilityShape shape, int groups) => shape == AbilityShape.Normal && groups < 2;

    /// <summary>
    /// Gets the items that the answers could not place, in the order of the answers. They have no values, and they had no
    /// effect on the other items.
    /// </summary>
    public IReadOnlyList<UnresolvedItem> Unresolved => _unresolved;

    /// <summary>Gets the items that have values, ready to score answers with.</summary>
    /// <remarks>
    /// The prior of the bank is the spread of ability over everyone in the fit. With groups, it mixes their curves, so that
    /// two people with the same answers get the same score. To score with the curve of one group instead, pass it to
    /// <see cref="ItemBank.WithPrior"/>.
    /// </remarks>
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
    /// it. With groups, it assumes this about the people of each group.
    /// </remarks>
    public int LinkedSetCount { get; }

    /// <summary>
    /// Gets what a file from <see cref="Save"/> keeps from the answers, which is always <see cref="SavedTrainingData.None"/>.
    /// </summary>
    /// <remarks>
    /// The file has no names of people and no list of their answers. That does not make it anonymous. It has the names of the
    /// items and the groups, the counts of answers and the mean of each group. If only one person answered an item, the counts
    /// show what that person said.
    /// </remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Reads one saved fit to the end of a stream, and leaves the stream open.</summary>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <returns>The fit, with the values and errors of the saved one.</returns>
    /// <exception cref="FormatException">
    /// The file is damaged, has an unknown format or version, or exceeds a limit.
    /// </exception>
    public static ItemFit Load(Stream source, SavedFileLimits? limits = null) =>
        ItemFitFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Writes this fit to a stream as one complete file, and leaves the stream open.</summary>
    /// <remarks>
    /// The file holds everything that this object shows. If a program only scores people, give it the smaller file of
    /// <see cref="Bank"/> instead.
    /// </remarks>
    /// <param name="destination">Receives nothing if the fit cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">
    /// The name of an item or a group is not valid Unicode, or the file exceeds a limit.
    /// </exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        ItemFitFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Checks whether the curve of each item describes the answers to it.</summary>
    /// <remarks>
    /// <para>
    /// The model says that the chance of a yes rises with ability along an S-shaped curve. An item that some people guess does
    /// not follow it, because even people with little ability have a fair chance of a yes. In a Rasch fit the check also finds
    /// an item that is steeper or flatter than the others.
    /// </para>
    /// <para>
    /// The test asks whether the curve would follow the answers better if the log odds of a yes also depended on the square of
    /// ability. In a Rasch fit it adds a discrimination of the item's own. It works if people answered different items.
    /// </para>
    /// <para>
    /// Pass the same answers and groups as to the fit. This method compares the number of answers to each item, the number of yes
    /// answers and the likelihood with those of the fit. They cannot show every change. In a Rasch fit where everyone answered the
    /// same items, the likelihood depends only on the total score of each person and the yes answers to each item. Answers that
    /// moved between people without a change in those totals pass, and can change the result.
    /// </para>
    /// <para>The result does not depend on the number of threads.</para>
    /// </remarks>
    /// <param name="responses">The answers that were fitted. A fit does not keep them.</param>
    /// <param name="groups">
    /// The group of each person, by the name of the person. It is needed if the fit has more than one group.
    /// </param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The checks, with one for each of <see cref="Items"/>.</returns>
    /// <exception cref="ArgumentException">
    /// The items, their counts, the groups or the likelihood show that these are not the answers and groups that were fitted.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of threads is neither positive nor −1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public ItemChecks CheckItems(ItemResponses responses, IReadOnlyDictionary<string, string>? groups = null,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default) =>
        ItemCurveCheck.Run(this, FittedAnswers.Create(this, responses, groups, maxDegreeOfParallelism, cancellationToken),
            maxDegreeOfParallelism, cancellationToken);

    /// <summary>Checks whether the answers to each pair of items are more alike than ability explains.</summary>
    /// <remarks>
    /// <para>
    /// The model says that two answers of a person have nothing in common except the ability of that person. Two questions about
    /// one picture break that rule, and so do two items with almost the same words. The scores then count the same evidence
    /// twice, so their errors are too small.
    /// </para>
    /// <para>
    /// The number of pairs grows with the square of the number of items, so chance alone gives many small p-values. Look at
    /// <see cref="ItemPairChecks.TestedCount"/>, and adjust the p-values for the number of tests. The check works if people
    /// answered different items. A pair that few people answered together has no p-value.
    /// </para>
    /// <para>
    /// Pass the same answers and groups as to the fit. <see cref="CheckItems"/> says which changes this can find.
    /// </para>
    /// <para>The result does not depend on the number of threads.</para>
    /// </remarks>
    /// <param name="responses">The answers that were fitted. A fit does not keep them.</param>
    /// <param name="groups">
    /// The group of each person, by the name of the person. It is needed if the fit has more than one group.
    /// </param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The checks, with one for each pair of <see cref="Items"/>.</returns>
    /// <exception cref="ArgumentException">
    /// The items, their counts, the groups or the likelihood show that these are not the answers and groups that were fitted.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of threads is neither positive nor −1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public ItemPairChecks CheckPairs(ItemResponses responses, IReadOnlyDictionary<string, string>? groups = null,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default) =>
        ItemPairTest.Run(this, FittedAnswers.Create(this, responses, groups, maxDegreeOfParallelism, cancellationToken),
            maxDegreeOfParallelism, cancellationToken);

    /// <summary>Checks whether the abilities of the people follow the normal curve that the fit assumed.</summary>
    /// <remarks>
    /// <para>
    /// The fit uses a normal curve to say how many people have which ability. If the people come from two populations that are far
    /// apart, or most of them are near one end, the curve is wrong. Then the scores and the values of the items are off, and
    /// <see cref="CheckItems"/> can find fault with good items.
    /// </para>
    /// <para>
    /// A wrong curve changes how often each total score comes up, and that is what the answers show. The test does not use the total
    /// scores themselves, so it works if people answered different items. It asks whether a curve that two numbers bend would
    /// describe the answers better. These are the two numbers of <see cref="AbilityShape.Estimated"/>.
    /// </para>
    /// <para>
    /// In a fit with groups, each group has a normal curve of its own, and each one is checked. Pass the same answers and groups as
    /// to the fit. <see cref="CheckItems"/> says which changes this can find.
    /// </para>
    /// <para>
    /// The method also fits the answers again with an estimated shape, so it can take longer than the first fit. The result does
    /// not depend on the number of threads.
    /// </para>
    /// </remarks>
    /// <param name="responses">The answers that were fitted. A fit does not keep them.</param>
    /// <param name="groups">
    /// The group of each person, by the name of the person. It is needed if the fit has more than one group.
    /// </param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The checks, with one for each of <see cref="Groups"/>, or a single one for a fit without groups.</returns>
    /// <exception cref="InvalidOperationException">The fit estimated the shape, so it assumed no normal curve.</exception>
    /// <exception cref="ArgumentException">
    /// The items, their counts, the groups or the likelihood show that these are not the answers and groups that were fitted.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of threads is neither positive nor −1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public AbilityChecks CheckAbility(ItemResponses responses, IReadOnlyDictionary<string, string>? groups = null,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(responses);

        return AbilityShapeCheck.Run(this, responses, groups, maxDegreeOfParallelism, cancellationToken);
    }

    /// <summary>Checks whether each item is harder for one of two groups of equally able people.</summary>
    /// <remarks>
    /// <para>
    /// The method fits the answers again with values of the item's own in each group, and compares the two fits. In both fits each
    /// group has its own mean and standard deviation of ability, so a difference in ability alone does not look like a faulty item.
    /// </para>
    /// <para>
    /// Only the other items can say how far apart the groups are. By default the check of an item takes all the others to work in
    /// the same way in both groups. If several of them do not, the groups seem to be in the wrong place, and the check can blame
    /// good items. Then name the items that you trust in <paramref name="linkingItems"/>. Every other item gets values of its
    /// own in each group, and the trusted ones are not checked. <see cref="ItemGroupChecks.UnresolvedLinks"/> lists the ones that
    /// the check could not use.
    /// </para>
    /// <para>
    /// A difference does not show that an item is unfair. Someone has to read the item to decide that.
    /// </para>
    /// <para>
    /// Pass the same answers and groups as to the fit. <see cref="CheckItems"/> says which changes this can find.
    /// </para>
    /// <para>
    /// There is a fit for each item, so a long test takes much longer than one fit. Each thread needs memory for a fit of its own.
    /// The result does not depend on the number of threads.
    /// </para>
    /// </remarks>
    /// <param name="responses">The answers that were fitted. A fit does not keep them.</param>
    /// <param name="groups">The group of each person, by the name of the person.</param>
    /// <param name="linkingItems">
    /// The names of the items that work in the same way in both groups, or null to use all the other items for each check.
    /// </param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The checks, with one for each of <see cref="Items"/> that is not a linking item.</returns>
    /// <exception cref="InvalidOperationException">The fit does not have two groups.</exception>
    /// <exception cref="ArgumentException">
    /// The items, their counts, the groups or the likelihood show that these are not the answers and groups that were fitted.
    /// Or the list of linking items is empty, or has a name that is null or not in <see cref="Items"/>. Or the fit with values of
    /// their own for each group has more items than a fit can hold, which can happen with more than 11,000 items.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of threads is neither positive nor −1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public ItemGroupChecks CheckGroups(ItemResponses responses, IReadOnlyDictionary<string, string> groups,
        IEnumerable<string>? linkingItems = null, int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(responses);
        ArgumentNullException.ThrowIfNull(groups);
        if (_groups.Length != 2)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"This check compares two groups, and the fit has {_groups.Length}. Pass the group of each person to the fit."));
        }

        string[]? names = linkingItems is null ? null : [.. linkingItems];
        if (names is [])
        {
            throw new ArgumentException(
                "Name at least one linking item, or pass null to use all the other items for each check.", nameof(linkingItems));
        }

        var known = _items.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var name in names ?? [])
        {
            if (name is null || !known.Contains(name))
            {
                throw new ArgumentException(name is null ? "The name of a linking item is null."
                    : $"The fit has no item {MessageText.Describe(name)}.", nameof(linkingItems));
            }
        }

        var answers = FittedAnswers.Create(this, responses, groups, maxDegreeOfParallelism, cancellationToken);
        bool[]? isLink = names is null ? null : [.. answers.Names.Select(names.ToHashSet(StringComparer.Ordinal).Contains)];
        return ItemGroupTest.Run(this, answers, isLink, maxDegreeOfParallelism, cancellationToken);
    }

    /// <summary>Makes a table with a row for each of <see cref="Items"/>.</summary>
    /// <returns>
    /// A frame with the columns <c>item</c>, <c>discrimination</c>, <c>discriminationError</c>, <c>difficulty</c>,
    /// <c>difficultyError</c>, <c>answers</c> and <c>yes</c>. The errors are NaN if <see cref="HasErrors"/> is
    /// <see langword="false"/>.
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

    /// <summary>Shows a table of the items with any errors, what the fit set aside, and a table of any groups.</summary>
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
            notes.Add(options.Text($"No person links the {LinkedSetCount} sets of items. The fit assumes that the people {(_groups.Length > 1 ? "of a group " : "")}who answered each set have the same mean and spread of ability."));
        }

        if (!HasErrors)
        {
            notes.Add(Shape == AbilityShape.Estimated
                ? "The fit estimated the shape of ability. It gives no standard errors."
                : "A fit with groups gives no standard errors.");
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

        List<ContentColumn<FittedItem>> columns =
        [
            new("Item", item => item.Name),
            new("Discrimination", item => item.Discrimination),
            new("Error", item => item.DiscriminationError),
            new("Difficulty", item => item.Difficulty),
            new("Error", item => item.DifficultyError),
            new("Answers", item => item.AnswerCount),
        ];
        if (!HasErrors)
        {
            columns.RemoveAt(4);
            columns.RemoveAt(2);
        }

        var content = RichContent.Create(new TableBlock(
            TableBlock.Create(options, rows.Select(row => _items[row]), [.. columns]))
        {
            Notes = [.. notes],
            OmittedRows = omitted,
        });
        if (_groups.IsEmpty)
        {
            return content;
        }

        var (shown, omittedGroups) = ShownRows.Choose(_groups.Length, options);
        return content.Add(new TableBlock(TableBlock.Create(options, shown.Select(row => _groups[row]),
            new ContentColumn<AbilityGroup>("Group", group => group.Name),
            new ContentColumn<AbilityGroup>("People", group => group.PersonCount),
            new ContentColumn<AbilityGroup>("Mean ability", group => group.Mean),
            new ContentColumn<AbilityGroup>("Standard deviation", group => group.StandardDeviation)))
        {
            OmittedRows = omittedGroups,
        });
    }

    /// <summary>Writes the items as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
