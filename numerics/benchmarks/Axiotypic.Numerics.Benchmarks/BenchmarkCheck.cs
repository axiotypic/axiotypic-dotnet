// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.Benchmarks;

internal static class BenchmarkCheck
{
    // Testing whether the error exceeds the tolerance would let NaN pass.
    internal static void Near(double expected, double actual, double tolerance,
        [CallerArgumentExpression(nameof(actual))] string? expression = null)
    {
        if (!(Math.Abs(expected - actual) <= tolerance))
        {
            throw new InvalidOperationException($"{expression} gave {actual}, expected {expected} within {tolerance}.");
        }
    }
}
