// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Content;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

/// <summary>
/// A summary of a sample, as <c>Describe</c> computes it.
/// </summary>
/// <remarks>
/// The standard deviation, skewness and kurtosis are the sample forms. Each is NaN when the sample is too small
/// for it: below two, three and four values. All three are NaN when a value is infinite, and the skewness and kurtosis
/// also when every value is the same. If a value is missing, every statistic except <see cref="Count"/> is NaN.
/// </remarks>
/// <typeparam name="T">The type of the statistics.</typeparam>
public readonly record struct DescriptiveStatistics<T> : IContentSource
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Gets the number of values, missing values included.</summary>
    public required int Count { get; init; }

    /// <summary>Gets the arithmetic mean.</summary>
    public required T Mean { get; init; }

    /// <summary>Gets the square root of the sample variance, whose divisor is <c>Count - 1</c>.</summary>
    public required T StandardDeviation { get; init; }

    /// <summary>Gets the smallest value.</summary>
    public required T Minimum { get; init; }

    /// <summary>Gets the quantile at 0.25.</summary>
    public required T LowerQuartile { get; init; }

    /// <summary>Gets the quantile at 0.5.</summary>
    public required T Median { get; init; }

    /// <summary>Gets the quantile at 0.75.</summary>
    public required T UpperQuartile { get; init; }

    /// <summary>Gets the largest value.</summary>
    public required T Maximum { get; init; }

    /// <summary>Gets the sample skewness.</summary>
    public required T Skewness { get; init; }

    /// <summary>Gets the sample excess kurtosis. The population value is zero for a normal distribution.</summary>
    public required T Kurtosis { get; init; }

    /// <summary>Describes the summary as a table with a row for each statistic.</summary>
    /// <param name="options">The culture, the formatters and the most digits to show.</param>
    /// <returns>The table. It has every row, whatever limit the options set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        (string Name, object Value)[] rows =
        [
            ("Count", Count),
            ("Mean", DataContent.Number(Mean)),
            ("Standard deviation", DataContent.Number(StandardDeviation)),
            ("Minimum", DataContent.Number(Minimum)),
            ("Lower quartile", DataContent.Number(LowerQuartile)),
            ("Median", DataContent.Number(Median)),
            ("Upper quartile", DataContent.Number(UpperQuartile)),
            ("Maximum", DataContent.Number(Maximum)),
            ("Skewness", DataContent.Number(Skewness)),
            ("Excess kurtosis", DataContent.Number(Kurtosis)),
        ];
        return RichContent.Create(TableBlock.Create(
            options,
            rows,
            new("Statistic", row => row.Name),
            new("Value", row => row.Value) { Alignment = CellAlignment.End }));
    }

    /// <summary>
    /// Returns a table with a line for each statistic, in the invariant culture. It rounds each to 6 significant digits. For more
    /// digits or another culture, use <see cref="TextContentWriter.Render"/>.
    /// </summary>
    public override string ToString() => TextContentWriter.Render(this);
}
