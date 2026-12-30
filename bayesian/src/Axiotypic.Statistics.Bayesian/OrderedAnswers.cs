// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One answer per row from a list that has an order, such as never, sometimes and often.</summary>
/// <remarks>
/// The model stores each answer as its position in the list, where 0 is the lowest. The positions give the order. They
/// do not say that two steps have the same size. <see cref="Model.Simulate"/> returns positions, and
/// <c>Labels[position]</c> gives the answer back.
/// </remarks>
public sealed class OrderedAnswers
{
    private readonly int[] _positions;

    /// <summary>Finds the position of each answer.</summary>
    /// <param name="labels">
    /// Every possible answer once, from the lowest to the highest. Include an answer that nobody gave. The constructor
    /// copies the list.
    /// </param>
    /// <param name="answers">The answer of each row. The comparison is exact, so <c>Often</c> and <c>often</c> differ.</param>
    /// <exception cref="ArgumentNullException">The list of labels is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are fewer than two labels, or one is blank or repeated. There are no rows, or an answer is missing or is not
    /// in the list.
    /// </exception>
    public OrderedAnswers(IReadOnlyList<string> labels, ReadOnlySpan<string> answers)
    {
        var copy = CopyLabels(labels, nameof(labels));
        if (answers.IsEmpty)
        {
            throw new ArgumentException("Supply at least one answer.", nameof(answers));
        }

        var known = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
        for (var i = 0; i < copy.Length; i++)
        {
            known.Add(copy[i], i);
        }

        _positions = new int[answers.Length];
        for (var row = 0; row < answers.Length; row++)
        {
            if (answers[row] is not { } answer)
            {
                throw new ArgumentException($"The answer at row {row} is missing.", nameof(answers));
            }

            if (!known.TryGetValue(answer, out _positions[row]))
            {
                throw new ArgumentException(
                    $"The answer '{PlanText.Escape(answer)}' at row {row} is not one of the labels.", nameof(answers));
            }
        }

        Labels = Array.AsReadOnly(copy);
    }

    /// <summary>Gets every possible answer, from the lowest to the highest.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Count => _positions.Length;

    /// <summary>Gets the position of the answer of each row in <see cref="Labels"/>.</summary>
    public ReadOnlySpan<int> Positions => _positions;

    internal static string[] CopyLabels(IReadOnlyList<string> labels, string parameter)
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
}
