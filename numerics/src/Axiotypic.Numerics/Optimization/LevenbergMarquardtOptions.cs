// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Stopping tolerances and work limits for nonlinear least squares.</summary>
/// <remarks>
/// Zero disables the function or step test. A zero gradient tolerance requires an exact zero
/// for the gradient test to pass. Keep at least one tolerance positive.
/// </remarks>
public sealed record LevenbergMarquardtOptions
{
    /// <summary>
    /// Maximum absolute cosine between the residual vector and each Jacobian column. A bounded fit
    /// excludes fixed parameters and directions where a bound prevents descent. Defaults to 1e-10.
    /// </summary>
    public double GradientTolerance { get; init; } = 1e-10;

    /// <summary>Relative tolerance on actual and predicted cost changes. Defaults to 1e-12.</summary>
    public double FunctionTolerance { get; init; } = 1e-12;

    /// <summary>Relative tolerance on a step in scaled parameter space. Defaults to 1e-12.</summary>
    public double StepTolerance { get; init; } = 1e-12;

    /// <summary>Maximum number of accepted steps. Defaults to 1000.</summary>
    public int MaxIterations { get; init; } = 1000;

    /// <summary>Maximum callback count, including rejected trials and numerical derivatives. Defaults to 10000.</summary>
    public int MaxEvaluations { get; init; } = 10000;

    /// <summary>
    /// Relative difference step for numerical Jacobians. Multiplies the absolute parameter,
    /// or one at zero. If a fit step cancels nearly all of a parameter, the size from before that
    /// step takes its place, with at most the default relative step. If a smaller nonzero parameter
    /// gives no difference in any residual, the solver retries using this step directly. Defaults to
    /// the cube root of double-precision machine epsilon.
    /// </summary>
    public double DifferenceStep { get; init; } = DefaultDifferenceStep;

    internal const double DefaultDifferenceStep = 6.055454452393343e-6;
}
