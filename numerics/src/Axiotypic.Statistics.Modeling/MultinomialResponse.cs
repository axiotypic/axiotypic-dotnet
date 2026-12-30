// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Counts of mutually exclusive categories, with one observation per row.</summary>
/// <remarks>
/// <para>
/// Each trial contributes to exactly one category. For example, a row with counts 3, 4 and 3
/// records ten trials. The category order must be the same in every row. A row of zeros
/// represents zero trials.
/// </para>
/// Use <see cref="Response.Multinomial"/> to copy a table. A <see cref="RegressionSpec"/> requires a single
/// response value per row, so it cannot take this table.
/// </remarks>
public sealed class MultinomialResponse
{
    private readonly int[] _counts;
    private readonly int[] _trials;

    internal MultinomialResponse(ReadOnlySpan<int[]> counts)
    {
        if (counts.IsEmpty || counts[0] is not { Length: >= 2 })
        {
            throw new ArgumentException("Supply at least one row and two categories.", nameof(counts));
        }

        CategoryCount = counts[0].Length;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i]?.Length != CategoryCount)
            {
                throw new ArgumentException($"Expected {CategoryCount} counts at row {i}.", nameof(counts));
            }
        }

        _counts = new int[checked(counts.Length * CategoryCount)];
        _trials = new int[counts.Length];
        for (var i = 0; i < counts.Length; i++)
        {
            var row = counts[i];
            var total = 0;
            for (var j = 0; j < CategoryCount; j++)
            {
                var count = row[j];
                if (count < 0 || count > int.MaxValue - total)
                {
                    throw new ArgumentException(
                        $"Expected nonnegative counts with a total of at most {int.MaxValue} at row {i}.", nameof(counts));
                }

                _counts[(i * CategoryCount) + j] = count;
                total += count;
            }

            _trials[i] = total;
        }
    }

    /// <summary>Keeps these arrays without a copy. The caller must have checked them and must not change them.</summary>
    internal MultinomialResponse(int[] counts, int[] trials, int categoryCount) =>
        (_counts, _trials, CategoryCount) = (counts, trials, categoryCount);

    /// <summary>Gets the number of observations, including rows with no trials.</summary>
    public int Count => _trials.Length;
    /// <summary>Gets the number of categories in each row.</summary>
    public int CategoryCount { get; }
    /// <summary>Gets the counts in row order. Row i starts at i times <see cref="CategoryCount"/>.</summary>
    public ReadOnlySpan<int> Counts => _counts;
    /// <summary>Gets the sum of the counts in each row.</summary>
    public ReadOnlySpan<int> Trials => _trials;
}
