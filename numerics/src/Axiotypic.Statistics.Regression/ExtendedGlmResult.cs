// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The estimates of a <see cref="GlmSpec"/>, or the reason why the data gave none.</summary>
/// <remarks>
/// Every result is a <see cref="Fitted"/> or a <see cref="Failure"/>. A C# <c>switch</c> over these types needs no other arm.
/// A mistake in the arguments throws, and so does cancellation.
/// </remarks>
/// <example>
/// The second group has no events, so the best estimate of its log rate is minus infinity.
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
///
/// var design = new DesignMatrixBuilder().Intercept().Continuous("second", [0d, 1]).Build();
/// var spec = GlmSpec.Create(design, Response.Poisson([4, 0]), MeanLink.Log, VarianceLaw.Poisson,
///     weights: ObservationWeights.Frequency([5, 5]));
/// var message = Glm.Fit(spec) switch
/// {
///     ExtendedGlmResult.Fitted fitted => $"deviance {fitted.Fit.Deviance}",
///     ExtendedGlmResult.Failure failure => $"no fit: {failure.Error}", // no fit: Separated
/// };
/// </code>
/// </example>
public closed class ExtendedGlmResult
{
    // F# ignores closed, so only the constructor keeps other types from deriving.
    private ExtendedGlmResult() { }

    /// <summary>Returns the fit, or throws an exception that gives the reason for the failure.</summary>
    /// <exception cref="InvalidOperationException">There is no fit.</exception>
    public ExtendedGlmFit GetFitOrThrow() => this switch
    {
        Fitted fitted => fitted.Fit,
        Failure failure => throw new InvalidOperationException(failure.ToString()),
    };

#pragma warning disable CA1034 // Keep the two closed cases scoped to ExtendedGlmResult for C# and F# pattern matching.
    /// <summary>Finite and unique estimates.</summary>
    public sealed class Fitted : ExtendedGlmResult
    {
        internal Fitted(ExtendedGlmFit fit) => Fit = fit;

        /// <summary>Gets the estimates and what they imply.</summary>
        public ExtendedGlmFit Fit { get; }
    }

    /// <summary>A model without estimates.</summary>
    public sealed class Failure : ExtendedGlmResult
    {
        private readonly string _reason;

        private Failure(ExtendedGlmError error, GlmSpec specification, string reason)
        {
            Error = error;
            Specification = specification;
            _reason = reason;
        }

        /// <summary>Gets the reason that stopped the fit.</summary>
        public ExtendedGlmError Error { get; }

        /// <summary>Gets the model that was not fitted.</summary>
        public GlmSpec Specification { get; }

        /// <summary>Gets the missing values for <see cref="ExtendedGlmError.MissingData"/>. Other errors have none.</summary>
        public IReadOnlyList<MissingObservation> Missing { get; private init; } = [];

        /// <summary>Gets the first column that is a combination of the columns before it, if the check of the columns found one.</summary>
        /// <remarks>Only a Gaussian model has this check. See <see cref="RankDeficient.AliasedColumn"/> for what to do.</remarks>
        public DesignColumn? AliasedColumn { get; private init; }

        /// <summary>Gets the number of solver steps, or null if the solver did not start.</summary>
        public int? Iterations { get; private init; }

        /// <summary>Returns the reason in words, in the invariant culture.</summary>
        public override string ToString() => _reason;

        // The ordinary solvers and the weighted one report the same failures. The result must not hold a fit.
        internal static Failure From<TFit>(FitResult<TFit> result, GlmSpec specification) where TFit : class
        {
            // Only CountSolver.FitGeneral gives an empty result.
            if (result.Value is null)
            {
                return new(ExtendedGlmError.ImpossibleMean, specification,
                    $"The model was not fitted. No coefficients were found that give every row a mean that the {specification.Link} " +
                    $"link and the {specification.Variance} variance law allow.");
            }

            var reason = result.FailureReason!;
            return result.Value switch
            {
                MissingData missing => new(ExtendedGlmError.MissingData, specification, reason) { Missing = missing.Observations },
                RankDeficient deficient => new(ExtendedGlmError.RankDeficient, specification, reason)
                {
                    AliasedColumn = deficient.AliasedColumn,
                },
                Separated separated => new(ExtendedGlmError.Separated, specification, reason) { Iterations = separated.Iterations },
                NotConverged stopped => new(ExtendedGlmError.NotConverged, specification, reason) { Iterations = stopped.Iterations },
                _ => throw new ArgumentException("The result holds no failure.", nameof(result)),
            };
        }
    }
#pragma warning restore CA1034
}
