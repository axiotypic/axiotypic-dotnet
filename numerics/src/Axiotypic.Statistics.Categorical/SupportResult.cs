// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The cells that can have a positive fitted count, or the reason why they are not known.</summary>
/// <remarks>Cancellation throws before a result is returned.</remarks>
public closed class SupportResult
{
    private SupportResult(int pivots) => Pivots = pivots;

    /// <summary>Gets the number of pivots that the search made. Zero if the zero margins settled every cell.</summary>
    public int Pivots { get; }

#pragma warning disable CA1034 // Keep the three closed cases scoped to SupportResult for C# and F# pattern matching.
    /// <summary>A proof for every possible cell.</summary>
    /// <remarks>
    /// The maximum likelihood estimate has finite parameters if and only if <see cref="ForcedZeros"/> is empty.
    /// </remarks>
    public sealed class Found : SupportResult
    {
        private readonly CellSupport[] _cells;
        private readonly BigInteger[] _witness;
        private readonly int[] _forcedZeros;

        internal Found(CellSupport[] cells, BigInteger[] witness, BigInteger scale, MarginWeight[] exclusion, int pivots)
            : base(pivots)
        {
            _cells = cells;
            _witness = witness;
            WitnessScale = scale;
            // A read-only wrapper would expose the array through ICollection.SyncRoot.
            Exclusion = ImmutableCollectionsMarshal.AsImmutableArray(exclusion);
            _forcedZeros = [.. Enumerable.Range(0, cells.Length).Where(cell => cells[cell] == CellSupport.ForcedZero)];
        }

        /// <summary>Gets the finding for each cell in full table order. None is unresolved.</summary>
        public ReadOnlySpan<CellSupport> Cells => _cells;

        /// <summary>Gets the positions of the possible cells whose fitted count is zero.</summary>
        public ReadOnlySpan<int> ForcedZeros => _forcedZeros;

        /// <summary>Gets a table that proves which cells can be positive, multiplied by <see cref="WitnessScale"/>.</summary>
        /// <remarks>
        /// It has a positive number in every supported cell and zero in every other cell. Each of its margin totals is
        /// <see cref="WitnessScale"/> times the given one. It is not an estimate.
        /// </remarks>
        public ReadOnlySpan<BigInteger> Witness => _witness;

        /// <summary>Gets the positive number that divides <see cref="Witness"/>.</summary>
        public BigInteger WitnessScale { get; }

        /// <summary>Gets the weights that prove every forced zero. Empty if there is none.</summary>
        /// <remarks>
        /// The weighted sum of the totals is zero. The same weights give each forced zero a positive sum and every supported
        /// cell zero. A positive number in a forced zero would therefore make the weighted sum positive. To check this, skip
        /// each cell that is <see cref="CellSupport.Inactive"/> in <see cref="Cells"/>. It is always zero, so its sum can be
        /// anything.
        /// </remarks>
        public IReadOnlyList<MarginWeight> Exclusion { get; }
    }

    /// <summary>A proof that no table of nonnegative numbers has these margins.</summary>
    /// <remarks>Only margins without their table can have this result.</remarks>
    public sealed class Infeasible : SupportResult
    {
        internal Infeasible(MarginWeight[] contradiction, int pivots) : base(pivots) =>
            Contradiction = ImmutableCollectionsMarshal.AsImmutableArray(contradiction);

        /// <summary>Gets the weights that prove the contradiction.</summary>
        /// <remarks>
        /// The weighted sum of the totals is negative. The same weights give no possible cell a negative sum, so every table
        /// of nonnegative numbers would make it zero or more. To check this, skip each cell that the given support or the
        /// support of a margin excludes. It is always zero, so its sum can be negative.
        /// </remarks>
        public IReadOnlyList<MarginWeight> Contradiction { get; }
    }

    /// <summary>A search that left at least one question open. It is not evidence for or against a forced zero.</summary>
    public sealed class Indeterminate : SupportResult
    {
        private readonly CellSupport[] _cells;

        internal Indeterminate(SupportError error, CellSupport[] cells, int pivots, long? limit = null, long? requested = null)
            : base(pivots) => (Error, _cells, Limit, Requested) = (error, cells, limit, requested);

        /// <summary>Gets the reason that stopped the search.</summary>
        public SupportError Error { get; }

        /// <summary>Gets what the search proved before it stopped, in full table order.</summary>
        /// <remarks>
        /// Empty for <see cref="SupportError.CellLimit"/> and <see cref="SupportError.WorkspaceLimit"/>, which stop the
        /// search before it starts.
        /// </remarks>
        public ReadOnlySpan<CellSupport> Cells => _cells;

        /// <summary>Gets the limit that stopped the search, or null if none did.</summary>
        public long? Limit { get; }

        /// <summary>Gets the amount that exceeded the limit, or null if no limit stopped the search.</summary>
        /// <remarks>
        /// This is the number of possible cells, the estimated bytes, or the first equation or pivot beyond the limit. For
        /// equations and pivots, the search does not know how many more it would need.
        /// </remarks>
        public long? Requested { get; }
    }
#pragma warning restore CA1034
}
