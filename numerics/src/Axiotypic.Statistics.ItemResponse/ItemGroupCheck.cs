// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Whether an item works in the same way in two groups of people.</summary>
/// <remarks>
/// <para>
/// Each difference is the value in the second group minus the value in the first. It compares people of equal ability, so a
/// difference in ability between the groups plays no part. <see cref="ItemGroupChecks"/> names the groups.
/// </para>
/// <para>
/// Look at the sizes first, and then at the p-value. With thousands of people a difference can be too small to matter and still
/// have a tiny p-value. The sizes and the p-value are NaN if the answers cannot tell. <see cref="BlankReason"/> says why. Good
/// items can have no p-value too.
/// </para>
/// </remarks>
public sealed class ItemGroupCheck
{
    private readonly string _firstGroup;
    private readonly string _secondGroup;

    internal ItemGroupCheck(string name, string firstGroup, string secondGroup, int firstAnswerCount, int secondAnswerCount,
        ItemGroupTest.Evidence evidence)
    {
        Name = name;
        _firstGroup = firstGroup;
        _secondGroup = secondGroup;
        FirstAnswerCount = firstAnswerCount;
        SecondAnswerCount = secondAnswerCount;
        DifficultyDifference = evidence.Difficulty;
        DifficultyDifferenceError = evidence.DifficultyError;
        DiscriminationDifference = evidence.Discrimination;
        DiscriminationDifferenceError = evidence.DiscriminationError;
        ChanceDifference = evidence.Chance;
        PValue = evidence.PValue;
        BlankReason = evidence.BlankReason;
    }

    /// <summary>Gets the name of the item.</summary>
    public string Name { get; }

    /// <summary>Gets the number of people of the first group who answered the item.</summary>
    public int FirstAnswerCount { get; }

    /// <summary>Gets the number of people of the second group who answered the item.</summary>
    public int SecondAnswerCount { get; }

    /// <summary>Gets the difference in difficulty. It is above 0 if the item is harder for the second group.</summary>
    /// <remarks>
    /// The unit is the standard deviation of ability over everyone, as in <see cref="FittedItem.Difficulty"/>. It is NaN if the
    /// item has no usable difficulty in one of the groups. <see cref="ItemGroupBlankReason.NoDifficulty"/> says when that happens.
    /// </remarks>
    public double DifficultyDifference { get; }

    /// <summary>Gets the standard error of <see cref="DifficultyDifference"/>.</summary>
    public double DifficultyDifferenceError { get; }

    /// <summary>
    /// Gets the difference in discrimination. It is always 0 in a Rasch fit, where both groups have the same discrimination.
    /// </summary>
    public double DiscriminationDifference { get; }

    /// <summary>Gets the standard error of <see cref="DiscriminationDifference"/>. It is 0 in a Rasch fit.</summary>
    public double DiscriminationDifferenceError { get; }

    /// <summary>
    /// Gets the average difference in the chance of a yes. It is below 0 if a yes is less likely in the second group.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A value of −0.1 means that a yes is 10 percentage points less likely for people of the second group than for equally able
    /// people of the first. The average is over the abilities of everyone who answered the item.
    /// </para>
    /// <para>
    /// If the item favors one group at low ability and the other at high ability, the two parts cancel. Then look at
    /// <see cref="DiscriminationDifference"/>.
    /// </para>
    /// </remarks>
    public double ChanceDifference { get; }

    /// <summary>
    /// Gets how often chance alone would give a difference at least this clear if the item worked in the same way in both groups.
    /// </summary>
    /// <remarks>In a two-parameter fit it covers both the difficulty and the discrimination.</remarks>
    public double PValue { get; }

    /// <summary>
    /// Gets why <see cref="PValue"/> or <see cref="DifficultyDifference"/> is NaN. It is null if both are numbers.
    /// </summary>
    /// <remarks>
    /// With <see cref="ItemGroupBlankReason.NoDifficulty"/> only the difference in difficulty and its error are NaN. With any other
    /// reason the p-value and all the sizes are.
    /// </remarks>
    public ItemGroupBlankReason? BlankReason { get; }

    /// <summary>The reason as the end of a sentence, or null if there is none.</summary>
    internal string? ReasonText => BlankReason switch
    {
        null => null,
        ItemGroupBlankReason.TooFewAnswers => "a group gave fewer than five yes or fewer than five no answers",
        ItemGroupBlankReason.OnlyLink => "the groups share no other item",
        ItemGroupBlankReason.NoSeparateFit => "the fit with values of its own in each group has no result",
        ItemGroupBlankReason.NoSharedFit => "the fit with the same values in both groups has no result",
        ItemGroupBlankReason.NoLinkFit => "the links could not be fitted together with the other items",
        _ => "the chance of a yes in one of the groups falls with ability, is almost flat or gives a difficulty more than 1,000 from 0",
    };

    /// <summary>Writes the name, the differences that the p-value covers and the p-value in the invariant culture.</summary>
    /// <remarks>
    /// These are the difference in difficulty and, in a two-parameter fit, the difference in discrimination. If the p-value or the
    /// difference in difficulty is NaN, the text says why.
    /// </remarks>
    public override string ToString()
    {
        if (double.IsNaN(PValue))
        {
            return $"{Name}: no p-value, because {ReasonText}";
        }

        var size = BlankReason is ItemGroupBlankReason.NoDifficulty
            ? $"no difficulty to compare, because {ReasonText}"
            : FormattableString.Invariant(
                $"harder for {(DifficultyDifference < 0 ? _firstGroup : _secondGroup)} by {Math.Abs(DifficultyDifference):F2}");

        // Only a Rasch fit gives exactly 0, because both groups then have the same discrimination.
        if (DiscriminationDifference != 0)
        {
            var flatter = DiscriminationDifference < 0 ? _secondGroup : _firstGroup;
            size += FormattableString.Invariant($", discrimination lower for {flatter} by {Math.Abs(DiscriminationDifference):F2}");
        }

        return FormattableString.Invariant($"{Name}: {size}, with a p-value of {PValue:G2}");
    }
}
