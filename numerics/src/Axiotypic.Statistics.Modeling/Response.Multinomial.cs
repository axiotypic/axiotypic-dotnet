// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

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
