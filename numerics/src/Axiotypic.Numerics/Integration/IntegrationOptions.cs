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
    /// On an infinite range, the tails start at the outermost breakpoints. On the whole line, these replace the usual split
    /// at zero, so include zero if the integrand is infinite there. The order does not matter. The solver ignores repeats
    /// and points that are not strictly between the limits. If two points, or a point and a limit, are so close that the
    /// rule does not fit between them, it leaves out a point. It never samples at a point that it uses.
    /// <para>The nearest first samples are about 0.004 from the start of a tail, and about 0.004 times the width of a finite
    /// interval from each end. If a peak is much narrower than that, also add a point on each side of it, far enough out to
    /// enclose it.</para>
    /// <para>Each resulting interval counts toward <see cref="MaxIntervals"/>, and takes 15 calls in the first estimate.
    /// The options keep a reference to the memory. The solver copies the points before it calls the integrand. NaN is not
    /// allowed.</para>
    /// </remarks>
    public ReadOnlyMemory<double> Breakpoints { get; init; }

    /// <summary>Maximum number of active subintervals. Defaults to 1,024.</summary>
    /// <remarks>If the integrand is infinite at a limit or a breakpoint, a value from 201 to about 1,000 makes the solver
    /// predict the rest of the integral there from further away. See
    /// <see cref="Integrate.GaussKronrod(Func{double, double}, double, double, IntegrationOptions?)"/>.</remarks>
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
