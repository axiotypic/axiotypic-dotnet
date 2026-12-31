// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One answer per row from a list of labels with no ranking.</summary>
/// <remarks>
/// The first label is the reference for <see cref="Categorical"/>. A simulated answer is a zero-based position.
/// Use <c>Labels[position]</c> to recover its text.
/// </remarks>
public sealed class UnorderedAnswers
{
    private readonly int[] _positions;

    /// <summary>Copies the labels and records the position of each answer.</summary>
    /// <param name="labels">All possible answers once, including any that nobody gave. Put the reference first.</param>
    /// <param name="answers">One label per row. The comparison is exact and case-sensitive.</param>
    /// <exception cref="ArgumentNullException">The label list is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are fewer than two labels, a label is blank or repeated, there are no rows or an answer has no matching label.
    /// </exception>
    public UnorderedAnswers(IReadOnlyList<string> labels, ReadOnlySpan<string> answers)
    {
        LabelArray = AnswerLabels.Copy(labels, nameof(labels));
        Labels = Array.AsReadOnly(LabelArray);
        _positions = AnswerLabels.Positions(LabelArray, answers);
    }

    internal string[] LabelArray { get; }

    /// <summary>Gets the possible answers in the supplied order, starting with the reference.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Count => _positions.Length;

    /// <summary>Gets the zero-based position of each row's answer in <see cref="Labels"/>.</summary>
    public ReadOnlySpan<int> Positions => _positions;
}
