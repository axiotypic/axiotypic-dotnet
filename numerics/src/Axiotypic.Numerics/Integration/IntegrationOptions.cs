// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>Tolerances, breakpoints and work limits for adaptive Gauss–Kronrod integration.</summary>
public sealed record IntegrationOptions
{
    /// <summary>Absolute tolerance in integral units. Defaults to 1e-10.</summary>
    public double AbsoluteTolerance { get; init; } = 1e-10;

    /// <summary>Relative tolerance on the integral. Defaults to 1e-10.</summary>
    public double RelativeTolerance { get; init; } = 1e-10;

    /// <summary>Points where the solver splits the range before it samples, such as peaks, jumps and singularities.
    /// Empty by default.</summary>
    /// <remarks>
    /// On an infinite range, the tails start at the outermost breakpoints. The order does not matter. The solver ignores
    /// repeats and points that are not strictly between the limits. If two points, or a point and a limit, are so close
    /// that the rule does not fit between them, it leaves out a point. It never samples at a point that it uses. Each one
    /// adds a subinterval, which counts toward <see cref="MaxIntervals"/>, and 15 calls to the first estimate. The options
    /// keep a reference to the memory. The solver copies the points before it calls the integrand. NaN is not allowed.
    /// </remarks>
    public ReadOnlyMemory<double> Breakpoints { get; init; }

    /// <summary>Maximum number of active subintervals. Defaults to 1,024.</summary>
    public int MaxIntervals { get; init; } = 1024;

    /// <summary>Maximum number of integrand calls. Defaults to 100,000.</summary>
    public int MaxEvaluations { get; init; } = 100000;

    internal static void Validate(IntegrationOptions options)
    {
        if (!double.IsFinite(options.AbsoluteTolerance) || options.AbsoluteTolerance < 0 ||
            !double.IsFinite(options.RelativeTolerance) || options.RelativeTolerance < 0 ||
            (options.AbsoluteTolerance == 0 && options.RelativeTolerance == 0))
        {
            throw new ArgumentOutOfRangeException(nameof(options),
                "Use finite non-negative tolerances with at least one positive.");
        }

        foreach (var point in options.Breakpoints.Span)
        {
            if (double.IsNaN(point))
            {
                throw new ArgumentOutOfRangeException(nameof(options), "A breakpoint is NaN.");
            }
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIntervals);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxEvaluations);
    }
}
