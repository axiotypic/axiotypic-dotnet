// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Whether the answers of one person follow the difficulty of the items.</summary>
/// <remarks>
/// A small p-value does not say why the answers are unusual, and does not show that the person cheated or did not try. Look at
/// the answers.
/// </remarks>
public sealed class PersonCheck
{
    internal PersonCheck(string name, int answerCount, double agreement, double pValue)
    {
        Name = name;
        AnswerCount = answerCount;
        Agreement = agreement;
        PValue = pValue;
    }

    /// <summary>Gets the name of the person.</summary>
    public string Name { get; }

    /// <summary>Gets the number of items that the person answered.</summary>
    public int AnswerCount { get; }

    /// <summary>
    /// Gets how strongly the answers follow the difficulty of the items, as a share of what the model expects. It is NaN if the
    /// answers cannot tell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is about 1 on average if the model is right. It is about 0 if the answers have nothing to do with the items, as with a
    /// coin toss, and below 0 if the person mostly fails the easy items and passes the hard ones. It can be above 1.
    /// </para>
    /// <para>
    /// It is the slope of a line through the answers against the log odds of a yes, over the slope that the model expects. The log
    /// odds are those at the score from <see cref="ScoreMethod.WeightedLikelihood"/>. One person gives few answers, so it is far
    /// from 1 by chance in a short test. It is NaN if every answer is the same, or if the items have the same difficulty.
    /// </para>
    /// </remarks>
    public double Agreement { get; }

    /// <summary>
    /// Gets how often chance alone would give answers that follow the difficulty of the items no better than these if the model were
    /// right. It is NaN if the answers cannot tell.
    /// </summary>
    /// <remarks>
    /// Only answers that follow the items too little give a small value. Answers that follow them too well give a value near 1. It
    /// is NaN if the person answered fewer than two items, or items that all have the same difficulty.
    /// </remarks>
    public double PValue { get; }

    /// <summary>Writes the name, the agreement and the p-value in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Name}: an agreement of {Agreement:F2}, with a p-value of {PValue:G2}");
}
