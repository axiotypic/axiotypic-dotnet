// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fitted counts from column totals, or the reason why there are none.</summary>
/// <remarks>Tables with the same totals can have different residuals, deviances and likelihoods. The result therefore
/// supplies none of these.</remarks>
public closed class MatrixFitResult
{
    private MatrixFitResult(SufficientStatistics problem, IpfOptions options, long bytes, MatrixIpfMethod method)
    {
        Problem = problem;
        Options = options;
        EstimatedWorkspaceBytes = bytes;
        Method = method;
    }

    /// <summary>Gets the original input.</summary>
    public SufficientStatistics Problem { get; }

    /// <summary>Gets the requested controls.</summary>
    public IpfOptions Options { get; }

    /// <summary>Gets the estimated buffer size used for admission, in bytes.</summary>
    public long EstimatedWorkspaceBytes { get; }

    /// <summary>Gets the method selected from the design, even if a check stopped the fit before the first sweep.</summary>
    public MatrixIpfMethod Method { get; }

#pragma warning disable CA1034 // Scope the closed cases to MatrixFitResult for C# and F# pattern matching.
    /// <summary>A finite fit with a positive count in every row.</summary>
    public sealed class Regular : MatrixFitResult
    {
        private readonly double[] _means;

        internal Regular(SufficientStatistics problem, IpfOptions options, long bytes, MatrixIpfMethod method, int rank,
            double[] means, SweepDiagnostics diagnostics) : base(problem, options, bytes, method)
        {
            Rank = rank;
            _means = means;
            Diagnostics = diagnostics;
        }

        /// <summary>Gets the numerical rank after scaling each nonzero column by its largest absolute entry.</summary>
        public int Rank { get; }

        /// <summary>Gets the number of rows less the rank.</summary>
        public int DegreesOfFreedom => Problem.Design.RowCount - Rank;

        /// <summary>Gets the fitted counts in design row order.</summary>
        public ReadOnlySpan<double> FittedCounts => _means;

        /// <summary>Gets the errors of the column totals after each sweep.</summary>
        public SweepDiagnostics Diagnostics { get; }
    }

    /// <summary>A rejected request, without fitted counts.</summary>
    public sealed class Failure : MatrixFitResult
    {
        internal Failure(SufficientStatistics problem, IpfOptions options, long bytes, MatrixIpfMethod method,
            MatrixFitError error, int? column, SweepDiagnostics? diagnostics) : base(problem, options, bytes, method)
        {
            Error = error;
            Column = column;
            Diagnostics = diagnostics;
        }

        /// <summary>Gets the reason the fit stopped.</summary>
        public MatrixFitError Error { get; }

        /// <summary>Gets the zero-based column when a single column caused the failure.</summary>
        public int? Column { get; }

        /// <summary>Gets the errors of the completed sweeps, or null if none completed.</summary>
        public SweepDiagnostics? Diagnostics { get; }
    }
#pragma warning restore CA1034
}
