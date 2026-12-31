// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Every table with the fixed sums and its probability, or the reason why there is no such list.</summary>
/// <remarks>Cancellation throws before a result is returned.</remarks>
public closed class EnumerationResult
{
    private EnumerationResult(TableSearch search) => (VisitedStates, TableCount) = (search.States, search.TableCount);

    /// <summary>Gets the number of states that the search visited. <see cref="EnumerationBudget.MaxStates"/> defines them.</summary>
    public long VisitedStates { get; }

    /// <summary>Gets the number of tables that the search found.</summary>
    public long TableCount { get; }

#pragma warning disable CA1034 // Keep the two closed cases scoped to EnumerationResult for C# and F# pattern matching.
    /// <summary>A search that found every table.</summary>
    public sealed class Complete : EnumerationResult
    {
        internal Complete(TableSearch search, ConditionalDistribution distribution) : base(search) => Distribution = distribution;

        /// <summary>Gets the tables and their probabilities.</summary>
        public ConditionalDistribution Distribution { get; }
    }

    /// <summary>A search with no answer. The tables that it found say nothing about the others.</summary>
    public sealed class Failure : EnumerationResult
    {
        internal Failure(TableSearch search) : base(search) =>
            (Error, Limit, Requested) = (search.Error!.Value, search.Limit, search.Requested);

        /// <summary>Gets the reason.</summary>
        public EnumerationError Error { get; }

        /// <summary>Gets the limit that stopped the search, or null if none did.</summary>
        public long? Limit { get; }

        /// <summary>Gets the first amount beyond the limit, or null if no limit stopped the search.</summary>
        /// <remarks>The search does not know how much more it would need.</remarks>
        public long? Requested { get; }
    }
#pragma warning restore CA1034
}
