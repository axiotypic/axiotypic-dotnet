// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Summaries of selected quantities from one or more sets of draws.</summary>
public static class SummaryExtensions
{
    /// <summary>Summarizes the quantities in sequence order, with central 90% intervals.</summary>
    /// <exception cref="ArgumentNullException">The sequence is null.</exception>
    /// <exception cref="ArgumentException">A quantity is null.</exception>
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities) =>
        quantities.Summary(new SummaryOptions());

    /// <summary>Summarizes the quantities in sequence order, with central intervals.</summary>
    /// <exception cref="ArgumentNullException">The sequence is null.</exception>
    /// <exception cref="ArgumentException">A quantity is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities, double level) =>
        quantities.Summary(new SummaryOptions(level));

    /// <summary>Summarizes each quantity with its own draw weights and chain order.</summary>
    /// <remarks>The table keeps the order and repetitions of the sequence. It does not retain the draws.</remarks>
    /// <exception cref="ArgumentNullException">The sequence or the options are null.</exception>
    /// <exception cref="ArgumentException">A quantity is null.</exception>
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities, SummaryOptions options)
    {
        ArgumentNullException.ThrowIfNull(quantities);
        ArgumentNullException.ThrowIfNull(options);
        return new SummaryTable(Rows(), options);

        IEnumerable<ElementSummary> Rows()
        {
            DrawSet? source = null;
            RankWorkspace? workspace = null;
            foreach (var quantity in quantities)
            {
                if (quantity is null)
                {
                    throw new ArgumentException("A quantity is null.", nameof(quantities));
                }

                // A new source can have different chain lengths or weights.
                if (source != quantity.Source)
                {
                    source = quantity.Source;
                    workspace = quantity.Variable.CreateRankWorkspace();
                }

                yield return quantity.Variable.Summary(quantity.Element, options.Level, workspace, options.Interval);
            }
        }
    }
}
