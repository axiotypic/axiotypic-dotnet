// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

public closed partial class Response
{
    /// <summary>Copies a table of counts, one row per observation and one column per category.</summary>
    /// <param name="counts">One or more rows in the same category order. A row can consist entirely of zeros.</param>
    /// <returns>The counts and the number of trials in each row.</returns>
    /// <exception cref="ArgumentException">
    /// The table is empty, a row is null, the rows differ in length, there are fewer than two categories,
    /// a count is negative or a row total exceeds <see cref="int.MaxValue"/>.
    /// </exception>
    public static MultinomialResponse Multinomial(ReadOnlySpan<int[]> counts) => new(counts);
}

/// <summary>Counts of mutually exclusive categories, with one observation per row.</summary>
/// <remarks>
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

    /// <summary>Gets the number of observations, including rows with no trials.</summary>
    public int Count => _trials.Length;
    /// <summary>Gets the number of categories in each row.</summary>
    public int CategoryCount { get; }
    /// <summary>Gets the counts in row order. Row i starts at i times <see cref="CategoryCount"/>.</summary>
    public ReadOnlySpan<int> Counts => _counts;
    /// <summary>Gets the sum of the counts in each row.</summary>
    public ReadOnlySpan<int> Trials => _trials;
}
