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
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities, SummaryOptions options) =>
        quantities.Summary(options, CancellationToken.None);

    /// <summary>Summarizes the quantities with central 90% intervals, checking for cancellation.</summary>
    /// <exception cref="ArgumentNullException">The sequence is null.</exception>
    /// <exception cref="ArgumentException">A quantity is null.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities,
        CancellationToken cancellationToken) => quantities.Summary(new SummaryOptions(), cancellationToken);

    /// <summary>Summarizes the quantities with central intervals, checking for cancellation.</summary>
    /// <exception cref="ArgumentNullException">The sequence is null.</exception>
    /// <exception cref="ArgumentException">A quantity is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities, double level,
        CancellationToken cancellationToken) => quantities.Summary(new SummaryOptions(level), cancellationToken);

    /// <summary>Summarizes each quantity in sequence order with its own draw weights and chain order.</summary>
    /// <remarks>
    /// Reads the sequence once and keeps repetitions. Checks before requesting the next quantity and within each
    /// calculation. An iterator call or a sort in progress can finish. Cancellation returns no partial table.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The sequence or the options are null.</exception>
    /// <exception cref="ArgumentException">A quantity is null.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static SummaryTable Summary(this IEnumerable<ElementDraws> quantities, SummaryOptions options,
        CancellationToken cancellationToken) =>
        quantities.SummaryCore(options, new SummaryCancellation(cancellationToken));

    internal static SummaryTable SummaryCore(this IEnumerable<ElementDraws> quantities, SummaryOptions options,
        SummaryCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(quantities);
        ArgumentNullException.ThrowIfNull(options);
        cancellation.Start(SummaryPhase.Setup);
        var hasOneChain = new List<bool>();
        var table = new SummaryTable(Rows(), options, OneChainFlags(hasOneChain));
        cancellation.Check();
        return table;

        // Capture only the flags. A closure shared with Rows would keep every source draw set alive.
        static Predicate<int> OneChainFlags(List<bool> flags) => row => flags[row];

        IEnumerable<ElementSummary> Rows()
        {
            DrawSet? source = null;
            RankWorkspace? workspace = null;
            cancellation.Check();
            using var items = quantities.GetEnumerator();
            while (true)
            {
                // Both advancing the iterator and computing the previous row can request a stop.
                cancellation.Check();
                if (!items.MoveNext())
                {
                    yield break;
                }

                cancellation.Check();
                var quantity = items.Current;
                if (quantity is null)
                {
                    throw new ArgumentException("A quantity is null.", nameof(quantities));
                }

                // A new source can have different chain lengths or weights.
                if (source != quantity.Source)
                {
                    cancellation.Check();
                    source = quantity.Source;
                    workspace = quantity.Variable.CreateRankWorkspace();
                }

                hasOneChain.Add(source.Chains == 1);
                yield return quantity.Variable.Summary(quantity.Element, options.Level, workspace, options.Interval,
                    cancellation);
            }
        }
    }
}
