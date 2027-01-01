// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>Round limits for axes, so that an axis does not change with every small change of an input.</summary>
internal static class NiceNumber
{
    private static readonly double[] s_steps = [1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10];

    /// <summary>The smallest round number that is not below a positive value.</summary>
    public static double AtLeast(double value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        var scale = double.Pow(10, double.Floor(double.Log10(value)));

        // The tolerance keeps 200 at 200 if a rounding error made it a little larger.
        return scale * s_steps.First(step => step * scale >= value * (1 - 1e-9) || step == 10);
    }
}
