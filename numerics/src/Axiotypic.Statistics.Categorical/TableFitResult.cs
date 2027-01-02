// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A table estimate or a structured failure. Cancellation throws before a result is returned.</summary>
/// <remarks>Match the three cases to use a boundary fit or to handle a failure, or call <see cref="GetRegularFitOrThrow"/> if
/// anything but a regular fit is unexpected.</remarks>
public closed class TableFitResult
{
    private TableFitResult() { }

    /// <summary>Returns the fit of a <see cref="Regular"/> result, or throws an exception that gives the reason why there is none.
    /// </summary>
    /// <remarks>
    /// An <see cref="Extended"/> result also throws, because the usual tests do not accept a boundary fit. The message only
    /// summarizes a failure. To read its details, keep the result and match <see cref="Failure"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The result is <see cref="Extended"/> or <see cref="Failure"/>.</exception>
    public TableFit GetRegularFitOrThrow() => this switch
    {
        Regular regular => regular.Fit,
        Extended extended => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"The model has only a boundary fit, which the usual tests do not accept. Forced zeros: " +
            $"{extended.Fit.Support.ForcedZeros.Length}. Match {nameof(TableFitResult)}.{nameof(Extended)} to use it.")),
        Failure failure => throw new InvalidOperationException(failure.Reason)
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

        internal string Reason => $"The model was not fitted ({Error}). " + Error switch
        {
            TableFitError.WorkspaceLimit => string.Create(CultureInfo.InvariantCulture, $"It needs " +
                $"{(EstimatedWorkspaceBytes is long bytes ? $"about {bytes} bytes" : "more than an array can hold")}. " +
                $"{nameof(LogLinearOptions.MaxWorkspaceBytes)} is {Options.MaxWorkspaceBytes}."),
            TableFitError.EmptySupport => Support is SupportResult.Found { ForcedZeros.IsEmpty: false }
                ? "Every active cell is a forced zero." : "The table has no active cell.",
            TableFitError.CountOverflow => string.Create(CultureInfo.InvariantCulture,
                $"The count in cell {Cell} is larger than {int.MaxValue}."),
            TableFitError.MissingData => Cell is int cell
                ? string.Create(CultureInfo.InvariantCulture, $"An input value for cell {cell} is missing.")
                : "An input value is missing.",
            // Only the check of the scores fails before there is a basis.
            TableFitError.RankDeficient => Basis is null ? "A product of two differences between scores rounds to zero."
                : "Too few independent columns are left, or not the right ones. The rank tolerance can be too large.",
            TableFitError.Separated => string.Create(CultureInfo.InvariantCulture,
                $"The likelihood has no finite maximum. Iterations: {Record?.Iterations}."),
            TableFitError.NotConverged => string.Create(CultureInfo.InvariantCulture,
                $"The solver did not converge. Iterations: {Record?.Iterations}."),
            TableFitError.InvalidSolution => Cell is int cell
                ? string.Create(CultureInfo.InvariantCulture, $"The fit gives cell {cell} a value outside the range of a double.")
                : string.Create(CultureInfo.InvariantCulture, $"The fitted counts failed the numerical checks. " +
                    $"The largest scaled difference from an observed margin is {MaximumScaledMarginError:G3}."),
            _ => SupportReason
        };

        private string SupportReason
        {
            get
            {
                var limit = SupportFailure?.Error switch
                {
                    SupportError.CellLimit => nameof(SupportOptions.MaxCells),
                    SupportError.ConstraintLimit => nameof(SupportOptions.MaxConstraints),
                    SupportError.PivotLimit => nameof(SupportOptions.MaxPivots),
                    SupportError.WorkspaceLimit => nameof(SupportOptions.MaxWorkspaceBytes),
                    _ => null
                };
                return limit is null ? "The proof of the forced zeros failed its check."
                    : string.Create(CultureInfo.InvariantCulture, $"The search for forced zeros did not finish. " +
                        $"It needs at least {SupportFailure!.Requested}. {limit} is {SupportFailure.Limit}.");
            }
        }
    }
#pragma warning restore CA1034
}
