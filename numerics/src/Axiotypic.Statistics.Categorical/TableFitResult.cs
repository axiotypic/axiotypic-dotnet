// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A table estimate or a structured failure. Cancellation throws before a result is returned.</summary>
public closed class TableFitResult
{
    private TableFitResult() { }

#pragma warning disable CA1034 // Keep the three closed cases scoped to TableFitResult for C# and F# pattern matching.
    /// <summary>A finite fit on the declared active cells.</summary>
    public sealed class Regular : TableFitResult
    {
        internal Regular(TableFit fit) => Fit = fit;

        /// <summary>Gets the ordinary table fit.</summary>
        public TableFit Fit { get; }
    }

    /// <summary>Reserved for a certified fit on a smaller face. The regular solver cannot produce this case.</summary>
    public sealed class Extended : TableFitResult
    {
        private Extended() { }
    }

    /// <summary>A rejected request. No estimates or inference are available.</summary>
    public sealed class Failure : TableFitResult
    {
        internal Failure(TableFitError error, LogLinearSpec spec, LogLinearOptions options, long? bytes,
            TableBasis? basis = null, FitRecord? record = null, FitResult<PoissonFit>? rejection = null,
            int? cell = null, double? marginError = null)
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
        public TableBasis? Basis { get; }

        /// <summary>Gets the recorded controls, status and iterations if the solver ran.</summary>
        public FitRecord? Record { get; }

        /// <summary>Gets the original rejection from Regression, if any. Map missing rows through the sample's active cells.</summary>
        public FitResult<PoissonFit>? Rejection { get; }

        /// <summary>Gets the original cell index for a count, missing input or fitted value failure.</summary>
        public int? Cell { get; }

        /// <summary>Gets the largest scaled margin discrepancy if the margin check failed.</summary>
        public double? MaximumScaledMarginError { get; }
    }
#pragma warning restore CA1034
}
