// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>An exact test, or the reason why there is none.</summary>
/// <remarks>Cancellation throws before a result is returned.</remarks>
public closed class ExactResult
{
    private ExactResult(TableSearch search) => (VisitedStates, TableCount) = (search.States, search.TableCount);

    /// <summary>Gets the number of states that the search visited. <see cref="EnumerationBudget.MaxStates"/> defines them.</summary>
    public long VisitedStates { get; }

    /// <summary>Gets the number of tables that the search found.</summary>
    public long TableCount { get; }

#pragma warning disable CA1034 // Keep the two closed cases scoped to ExactResult for C# and F# pattern matching.
    /// <summary>A test that used every table.</summary>
    public sealed class Complete : ExactResult
    {
        internal Complete(TableSearch search, ConditionalTest test) : base(search) => Test = test;

        /// <summary>Gets the p-value and what it rests on.</summary>
        public ConditionalTest Test { get; }
    }

    /// <summary>A search that did not visit every table, so there is no p-value.</summary>
    public sealed class Failure : ExactResult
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
