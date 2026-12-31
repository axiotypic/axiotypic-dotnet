// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// A position identifies a label in both ordered and unordered responses.
internal static class AnswerLabels
{
    internal static int[] Positions(string[] labels, ReadOnlySpan<string> answers)
    {
        if (answers.IsEmpty)
        {
            throw new ArgumentException("Supply at least one answer.", nameof(answers));
        }

        var known = new Dictionary<string, int>(labels.Length, StringComparer.Ordinal);
        for (var i = 0; i < labels.Length; i++)
        {
            known.Add(labels[i], i);
        }

        var positions = new int[answers.Length];
        for (var row = 0; row < answers.Length; row++)
        {
            if (answers[row] is not { } answer)
            {
                throw new ArgumentException($"The answer at row {row} is missing.", nameof(answers));
            }

            if (!known.TryGetValue(answer, out positions[row]))
            {
                throw new ArgumentException(
                    $"The answer '{PlanText.Escape(answer)}' at row {row} is not one of the labels.", nameof(answers));
            }
        }

        return positions;
    }

    internal static string[] Copy(IReadOnlyList<string> labels, string parameter)
    {
        ArgumentNullException.ThrowIfNull(labels, parameter);
        string[] copy = [.. labels];
        if (copy.Length < 2)
        {
            throw new ArgumentException("Supply at least two labels.", parameter);
        }

        var seen = new HashSet<string>(copy.Length, StringComparer.Ordinal);
        for (var i = 0; i < copy.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(copy[i]))
            {
                throw new ArgumentException($"The label at position {i} is missing.", parameter);
            }

            if (!seen.Add(copy[i]))
            {
                throw new ArgumentException($"The label '{PlanText.Escape(copy[i])}' is repeated.", parameter);
            }
        }

        return copy;
    }

    /// <summary>
    /// Returns why the positions of two responses do not mean the same answers, or null. A count or a response from another
    /// source has no labels, so there is nothing to compare.
    /// </summary>
    internal static string? Mismatch(string[]? first, string[]? second) =>
        first is null || second is null || first.AsSpan().SequenceEqual(second) ? null
            : $"The labels of the answers differ. One has {Show(first)} and the other has {Show(second)}.";

    internal static string Show(IReadOnlyList<string> labels) =>
        string.Join(", ", labels.Select(label => $"'{PlanText.Escape(label)}'"));
}
