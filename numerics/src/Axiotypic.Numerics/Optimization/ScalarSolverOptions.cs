// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Position tolerances and work limits for a scalar minimization or root search.</summary>
/// <remarks>
/// Tolerances apply to the independent variable, in units of <c>AbsoluteTolerance +
/// RelativeTolerance * abs(x)</c>. Both must be finite and non-negative, with at least one positive.
/// The iteration and evaluation limits must both be positive.
/// </remarks>
public sealed record ScalarSolverOptions
{
    private static readonly ScalarSolverOptions s_default = new();

    /// <summary>Gets the absolute position tolerance. Defaults to 1e-12.</summary>
    public double AbsoluteTolerance { get; init; } = 1e-12;

    /// <summary>Gets the relative position tolerance. Defaults to 1e-12.</summary>
    public double RelativeTolerance { get; init; } = 1e-12;

    /// <summary>Gets the maximum number of search iterations. Defaults to 200.</summary>
    public int MaxIterations { get; init; } = 200;

    /// <summary>Gets the maximum number of function calls, including initialization. Defaults to 500.</summary>
    public int MaxEvaluations { get; init; } = 500;

    internal static ScalarSolverOptions Validate(
        Func<double, double> function, double lowerBound, double upperBound, ScalarSolverOptions? options)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (!double.IsFinite(lowerBound))
        {
            throw new ArgumentOutOfRangeException(nameof(lowerBound), "The lower bound must be finite.");
        }

        if (!double.IsFinite(upperBound) || upperBound <= lowerBound)
        {
            throw new ArgumentOutOfRangeException(nameof(upperBound), "The upper bound must be finite and greater than the lower bound.");
        }

        if (options is null)
        {
            return s_default;
        }

        if (!double.IsFinite(options.AbsoluteTolerance) || options.AbsoluteTolerance < 0 ||
            !double.IsFinite(options.RelativeTolerance) || options.RelativeTolerance < 0 ||
            (options.AbsoluteTolerance == 0 && options.RelativeTolerance == 0))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Tolerances must be finite and non-negative, with at least one positive.");
        }

        if (options.MaxIterations <= 0 || options.MaxEvaluations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Iteration and evaluation limits must be positive.");
        }

        return options;
    }
}
