// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>An item that a fit set aside because the answers could not place it.</summary>
/// <remarks>It has no values, it is not in the bank, and it had no effect on the other items.</remarks>
public sealed class UnresolvedItem
{
    internal UnresolvedItem(string name, UnresolvedReason reason, int answerCount, int yesCount)
    {
        Name = name;
        Reason = reason;
        AnswerCount = answerCount;
        YesCount = yesCount;
    }

    /// <summary>Gets the name of the item.</summary>
    public string Name { get; }

    /// <summary>Gets why the fit set it aside.</summary>
    public UnresolvedReason Reason { get; }

    /// <summary>Gets the number of people who answered the item.</summary>
    public int AnswerCount { get; }

    /// <summary>Gets the number of people who said yes.</summary>
    public int YesCount { get; }

    /// <summary>Writes the name and the reason.</summary>
    public override string ToString() => $"{Name}: {ReasonText}";

    internal string ReasonText => Reason switch
    {
        UnresolvedReason.TooFewAnswers => FormattableString.Invariant($"{YesCount} of {AnswerCount} people said yes"),
        UnresolvedReason.UnlimitedDiscrimination => "the discrimination has no limit",
        UnresolvedReason.FlatLikelihood => "different values fit equally well",
        UnresolvedReason.OneGroup => "only one group answered it",
        _ => "a yes is not more likely from people with more ability",
    };
}
