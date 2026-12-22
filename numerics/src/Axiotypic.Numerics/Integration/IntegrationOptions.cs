// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>Tolerances and work limits for adaptive Gauss–Kronrod integration.</summary>
public sealed record IntegrationOptions
{
    /// <summary>Absolute tolerance in integral units. Defaults to 1e-10.</summary>
    public double AbsoluteTolerance { get; init; } = 1e-10;

    /// <summary>Relative tolerance on the integral. Defaults to 1e-10.</summary>
    public double RelativeTolerance { get; init; } = 1e-10;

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

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIntervals);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxEvaluations);
    }
}
