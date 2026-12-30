// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A fit of class counts or a structured failure. Cancellation throws before a result is returned.</summary>
public closed class CategoryResult
{
    private CategoryResult() { }

#pragma warning disable CA1034 // Keep the two closed cases scoped to CategoryResult for C# and F# pattern matching.
    /// <summary>A finite maximum of the likelihood.</summary>
    public sealed class Regular : CategoryResult
    {
        internal Regular(CategoryFit fit) => Fit = fit;

        /// <summary>Gets the fit.</summary>
        public CategoryFit Fit { get; }
    }

    /// <summary>A rejected request. No estimates are available.</summary>
    public sealed class Failure : CategoryResult
    {
        internal Failure(CategoryFitError error, CategoricalResponseSpec spec, CategoryFitOptions options, long? bytes)
        {
            Error = error;
            Spec = spec;
            Options = options;
            EstimatedWorkspaceBytes = bytes;
        }

        /// <summary>Gets the reason that stopped the fit.</summary>
        public CategoryFitError Error { get; }

        /// <summary>Gets the original counts and predictors.</summary>
        public CategoricalResponseSpec Spec { get; }

        /// <summary>Gets the requested controls and limits.</summary>
        public CategoryFitOptions Options { get; }

        /// <summary>Gets the estimated bytes, or null if a required array cannot be indexed.</summary>
        public long? EstimatedWorkspaceBytes { get; }

        /// <summary>Gets the position of the first class that was never observed, for <see cref="CategoryFitError.MissingClass"/>.</summary>
        public int? MissingClass { get; internal init; }

        /// <summary>Gets the columns that repeat earlier ones, for <see cref="CategoryFitError.RankDeficient"/>.</summary>
        /// <remarks>Empty if only the solver, which has a stricter limit, found the columns too close to dependent.</remarks>
        public IReadOnlyList<DesignColumn> AliasedColumns { get; internal init; } = ImmutableArray<DesignColumn>.Empty;

        /// <summary>Gets the number of iterations that the solver started.</summary>
        public int Iterations { get; internal init; }

        /// <summary>Gets the largest scaled error of the score equations if that check failed.</summary>
        public double? MaximumScaledScoreError { get; internal init; }
    }
#pragma warning restore CA1034
}
