// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A table fitted by weighted least squares, or the reason why there is no fit.</summary>
/// <remarks>Match the two cases to handle a failure, or call <see cref="GetFitOrThrow"/> if one is unexpected.</remarks>
public closed class TableWlsResult
{
    private TableWlsResult() { }

    /// <summary>Returns the fit, or throws an exception that gives the reason for the failure.</summary>
    /// <exception cref="InvalidOperationException">There is no fit.</exception>
    public TableWlsFit GetFitOrThrow() => this switch
    {
        Fitted fitted => fitted.Fit,
        Failure failure => throw new InvalidOperationException(failure.Reason)
    };

#pragma warning disable CA1034 // Keep the two closed cases scoped to TableWlsResult, as in TableFitResult.
    /// <summary>A finite fit.</summary>
    public sealed class Fitted : TableWlsResult
    {
        internal Fitted(TableWlsFit fit) => Fit = fit;

        /// <summary>Gets the fit.</summary>
        public TableWlsFit Fit { get; }
    }

    /// <summary>A valid experiment that has no fit. No estimates are available.</summary>
    public sealed class Failure : TableWlsResult
    {
        internal Failure(TableFitError error, LogLinearSpec spec, LogLinearOptions options, long? bytes,
            TableBasis? basis = null, int? cell = null) =>
            (Error, Spec, Options, EstimatedWorkspaceBytes, Basis, Cell) = (error, spec, options, bytes, basis, cell);

        /// <summary>Gets the reason. It is <see cref="TableFitError.WorkspaceLimit"/>, <see cref="TableFitError.EmptySupport"/>,
        /// <see cref="TableFitError.RankDeficient"/> or <see cref="TableFitError.InvalidSolution"/>.</summary>
        public TableFitError Error { get; }

        /// <summary>Gets the experiment.</summary>
        public LogLinearSpec Spec { get; }

        /// <summary>Gets the controls and the limit.</summary>
        public LogLinearOptions Options { get; }

        /// <summary>Gets the estimated bytes, or null if a required array cannot be indexed.</summary>
        public long? EstimatedWorkspaceBytes { get; }

        /// <summary>Gets the selected columns and aliases if rank selection completed.</summary>
        public TableBasis? Basis { get; }

        /// <summary>Gets the first cell whose fitted count is outside the range of a double, or null for another reason.</summary>
        public int? Cell { get; }

        internal string Reason => "The model was not fitted. " + Error switch
        {
            TableFitError.WorkspaceLimit => string.Create(CultureInfo.InvariantCulture, $"It needs " +
                $"{(EstimatedWorkspaceBytes is long bytes ? $"about {bytes} bytes" : "more than an array can hold")}. " +
                $"{nameof(LogLinearOptions.MaxWorkspaceBytes)} is {Options.MaxWorkspaceBytes}."),
            TableFitError.EmptySupport => "The table has no active cell.",
            TableFitError.RankDeficient => "The rank tolerance or the weights leave too few independent columns.",
            _ => "A fitted count or the sum of squares is outside the range of a double."
        };
    }
#pragma warning restore CA1034
}
