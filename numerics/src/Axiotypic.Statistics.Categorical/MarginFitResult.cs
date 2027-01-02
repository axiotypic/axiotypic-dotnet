// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fitted counts from margins or a structured failure. Cancellation throws before a result is returned.</summary>
public closed class MarginFitResult
{
    private MarginFitResult() { }

#pragma warning disable CA1034 // Keep the closed cases scoped to MarginFitResult for C# and F# pattern matching.
    /// <summary>A finite fit with a positive count in every possible cell.</summary>
    public sealed class Regular : MarginFitResult
    {
        internal Regular(MarginFit fit) => Fit = fit;

        /// <summary>Gets the fit.</summary>
        public MarginFit Fit { get; }
    }

    /// <summary>A fit with a count of zero in at least one possible cell, and the proof that it must be zero.</summary>
    /// <remarks>Only a request with <see cref="BoundaryHandling.Extend"/> can have this result.</remarks>
    public sealed class Extended : MarginFitResult
    {
        internal Extended(ExtendedMarginFit fit) => Fit = fit;

        /// <summary>Gets the boundary fit.</summary>
        public ExtendedMarginFit Fit { get; }
    }

    /// <summary>A rejected request. It has no fitted counts.</summary>
    public sealed class Failure : MarginFitResult
    {
        internal Failure(MarginFitError error, MarginProblem problem, IpfOptions options, long? bytes,
            MarginConflict? conflict = null, int? margin = null, int? cell = null, SweepDiagnostics? diagnostics = null,
            SupportResult? support = null)
        {
            Error = error;
            Problem = problem;
            Options = options;
            EstimatedWorkspaceBytes = bytes;
            Conflict = conflict;
            Margin = margin;
            Cell = cell;
            Diagnostics = diagnostics;
            Support = support;
        }

        /// <summary>Gets the reason that stopped the fit.</summary>
        public MarginFitError Error { get; }

        /// <summary>Gets the original request.</summary>
        public MarginProblem Problem { get; }

        /// <summary>Gets the requested controls and limits.</summary>
        public IpfOptions Options { get; }

        /// <summary>Gets the estimated bytes, or null if a required array cannot be indexed.</summary>
        public long? EstimatedWorkspaceBytes { get; }

        /// <summary>Gets the first total on which two margins disagree, for <see cref="MarginFitError.IncompatibleMargins"/>.
        /// </summary>
        public MarginConflict? Conflict { get; }

        /// <summary>Gets the position in <see cref="MarginProblem.Margins"/> of the first impossible or empty total.</summary>
        public int? Margin { get; }

        /// <summary>Gets the position of that total within its margin.</summary>
        /// <remarks><see cref="Modeling.Tables.CountTable.GetCoordinates"/> of the margin gives its levels.</remarks>
        public int? Cell { get; }

        /// <summary>Gets the errors after each sweep, for <see cref="MarginFitError.NotConverged"/>.</summary>
        public SweepDiagnostics? Diagnostics { get; }

        /// <summary>Gets the result of the search for forced zeros, or null if there was none.</summary>
        /// <remarks>
        /// For <see cref="MarginFitError.ContradictoryMargins"/> this has the proof of the contradiction, and for
        /// <see cref="MarginFitError.SupportIndeterminate"/> the limit that stopped the search. If the sweeps failed later, it
        /// has the proof for every cell, which stays valid.
        /// </remarks>
        public SupportResult? Support { get; }
    }
#pragma warning restore CA1034
}
