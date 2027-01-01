// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics;

/// <summary>The share of simulated studies that met a goal, with an interval for its random error.</summary>
/// <remarks>
/// A simulation runs a limited number of studies, so its rate differs a little from the rate of the plan itself. The interval
/// from <see cref="Lower"/> to <see cref="Upper"/> says by how much it could differ.
/// </remarks>
public readonly record struct SimulatedRate : IContentSource
{
    internal SimulatedRate(int met, int missing, int studies, double level)
    {
        StudentTInference.ValidateLevel(level);
        (Met, Missing, Studies, Level) = (met, missing, studies, level);
        (Lower, Upper) = studies == 0
            ? (double.NaN, double.NaN)
            : (ProportionInterval.Wilson(met, studies, level).Lower, ProportionInterval.Wilson(met + missing, studies, level).Upper);
    }

    /// <summary>Gets the number of studies that met the goal.</summary>
    public int Met { get; }

    /// <summary>
    /// Gets the number of studies that could have met the goal but have no result, because they failed or the run was canceled.
    /// </summary>
    public int Missing { get; }

    /// <summary>Gets the number of studies that the rate is about, with the missing ones.</summary>
    public int Studies { get; }

    /// <summary>Gets the confidence level of the interval.</summary>
    public double Level { get; }

    /// <summary>Gets the share of studies that met the goal. It is NaN if any study is missing, or if there are no studies.</summary>
    /// <remarks>
    /// Studies can fail for a reason that has to do with the goal. An analysis that fails on hard data sets is one example. A
    /// rate over the other studies could then mislead, so use <see cref="LowestRate"/> and <see cref="HighestRate"/>.
    /// </remarks>
    public double Rate => Missing == 0 ? LowestRate : double.NaN;

    /// <summary>Gets the rate if none of the missing studies met the goal.</summary>
    public double LowestRate => (double)Met / Studies;

    /// <summary>Gets the rate if all of the missing studies met the goal.</summary>
    public double HighestRate => ((double)Met + Missing) / Studies;

    /// <summary>Gets the lower end of the interval.</summary>
    /// <remarks>
    /// This is the Wilson interval of <see cref="ProportionInterval"/>. If studies are missing, it runs from the lower end for
    /// <see cref="LowestRate"/> to the upper end for <see cref="HighestRate"/>. It then allows for everything that the missing
    /// studies could have found.
    /// </remarks>
    public double Lower { get; }

    /// <summary>Gets the upper end of the interval.</summary>
    /// <remarks><inheritdoc cref="Lower" path="/remarks"/></remarks>
    public double Upper { get; }

    /// <summary>Describes the rate and its interval in percent, such as <c>62.5% (55.6 to 68.9)</c>.</summary>
    /// <param name="options">The culture of the numbers.</param>
    /// <returns>One line of text, which fits in the cell of a table.</returns>
    /// <remarks>
    /// <para>
    /// If studies are missing, the text gives <see cref="LowestRate"/> and <see cref="HighestRate"/> instead of one rate, such as
    /// <c>62.0-62.5% (55.1 to 68.9)</c>. If there are no studies, it is a hyphen.
    /// </para>
    /// <para>
    /// Every number has one decimal. The text does not give <see cref="Level"/>, <see cref="Studies"/> or <see cref="Missing"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (lowest, highest, lower, upper) = (100 * LowestRate, 100 * HighestRate, 100 * Lower, 100 * Upper);
        return RichContent.Create(new ParagraphBlock(Studies == 0 ? "-"
            : Missing == 0 ? options.Text($"{lowest:F1}% ({lower:F1} to {upper:F1})")
            : options.Text($"{lowest:F1}-{highest:F1}% ({lower:F1} to {upper:F1})")));
    }

    /// <summary>Writes the text from <see cref="ToContent"/> in the invariant culture.</summary>
    /// <returns>One line of text, such as <c>62.5% (55.6 to 68.9)</c>, without a line break at the end.</returns>
    public override string ToString() => TextContentWriter.Render(this).TrimEnd('\n');
}
