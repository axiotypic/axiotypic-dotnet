// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A table estimate or a structured failure. Cancellation throws before a result is returned.</summary>
/// <remarks>Match the cases to inspect a boundary fit or failure, or call <see cref="GetRegularFitOrThrow"/> when only an
/// ordinary fit is useful.</remarks>
public closed class TableFitResult
{
    private TableFitResult() { }

    /// <summary>Returns the ordinary table fit, or throws an exception that gives the reason there is none.</summary>
    /// <exception cref="InvalidOperationException">There is no ordinary table fit.</exception>
    public TableFit GetRegularFitOrThrow() => this switch
    {
        Regular regular => regular.Fit,
        Extended => throw new InvalidOperationException("A boundary fit has no ordinary table fit."),
        Failure failure => throw new InvalidOperationException(Selection.FailureMessage(failure))
    };

#pragma warning disable CA1034 // Keep the three closed cases scoped to TableFitResult for C# and F# pattern matching.
    /// <summary>A finite fit on the declared active cells.</summary>
    public sealed class Regular : TableFitResult
    {
        internal Regular(TableFit fit) => Fit = fit;

        /// <summary>Gets the ordinary table fit.</summary>
        public TableFit Fit { get; }
    }

    /// <summary>A fit with at least one fitted count of zero in a possible cell, and the proof that it must be zero.</summary>
    /// <remarks>Only a request with <see cref="BoundaryPolicy.Extend"/> can have this result.</remarks>
    public sealed class Extended : TableFitResult
    {
        internal Extended(ExtendedTableFit fit) => Fit = fit;

        /// <summary>Gets the boundary fit. It has no ordinary table fit inside, so the usual tests do not accept it.</summary>
        public ExtendedTableFit Fit { get; }
    }

    /// <summary>A rejected request. No estimates or inference are available.</summary>
    public sealed class Failure : TableFitResult
    {
        internal Failure(TableFitError error, LogLinearSpec spec, LogLinearOptions options, long? bytes,
            TableBasis? basis = null, FitRecord? record = null, FitResult<PoissonFit>? rejection = null,
            int? cell = null, double? marginError = null, SupportResult? support = null)
        {
            Error = error;
            Spec = spec;
            Options = options;
            EstimatedWorkspaceBytes = bytes;
            Basis = basis;
            Record = record;
            Rejection = rejection;
            Cell = cell;
            MaximumScaledMarginError = marginError;
            Support = support;
        }

        // Keeps the reason, but names the original request and adds what the search for forced zeros found.
        internal Failure(Failure source, LogLinearSpec spec, SupportResult support)
            : this(source.Error, spec, source.Options, source.EstimatedWorkspaceBytes, source.Basis, source.Record,
                source.Rejection, source.Cell, source.MaximumScaledMarginError, support)
        {
        }

        /// <summary>Gets the reason that stopped the fit.</summary>
        public TableFitError Error { get; }

        /// <summary>Gets the original experiment, including the active row to cell map.</summary>
        public LogLinearSpec Spec { get; }

        /// <summary>Gets the requested controls and limits.</summary>
        public LogLinearOptions Options { get; }

        /// <summary>Gets the estimated bytes, or null if a required array cannot be indexed.</summary>
        public long? EstimatedWorkspaceBytes { get; }

        /// <summary>Gets the selected columns and aliases if rank selection completed.</summary>
        /// <remarks>If <see cref="Support"/> has forced zeros, this is the basis without their rows.</remarks>
        public TableBasis? Basis { get; }

        /// <summary>Gets the recorded controls, status and iterations if the solver ran.</summary>
        public FitRecord? Record { get; }

        /// <summary>Gets the original rejection from Regression, if any. Map its rows through
        /// <see cref="TableDesign.RowToCell"/> of <see cref="Basis"/>.</summary>
        public FitResult<PoissonFit>? Rejection { get; }

        /// <summary>Gets the original cell index for a count, missing input or fitted value failure, or that of a cell whose log
        /// mean contradicts the proof of the forced zeros.</summary>
        public int? Cell { get; }

        /// <summary>Gets the largest scaled margin discrepancy if the margin check failed.</summary>
        public double? MaximumScaledMarginError { get; }

        /// <summary>Gets the result of the search for forced zeros, or null if there was none.</summary>
        /// <remarks>
        /// <see cref="BoundaryPolicy.Extend"/> starts a search if an active cell has a count of zero. For
        /// <see cref="TableFitError.SupportIndeterminate"/> this has the limit that stopped it. For a later failure it has
        /// the proof, which stays valid.
        /// </remarks>
        public SupportResult? Support { get; }

        /// <summary>Gets the search that stopped at a limit, or null if there was none or it finished.</summary>
        public SupportResult.Indeterminate? SupportFailure => Support as SupportResult.Indeterminate;
    }
#pragma warning restore CA1034
}
